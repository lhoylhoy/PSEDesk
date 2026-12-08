using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PseSignalDesk.Application.Analytics;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Research;
using PseSignalDesk.Application.Signals;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.Infrastructure.Diagnostics;
using PseSignalDesk.Infrastructure.Scheduling;
using PseSignalDesk.Infrastructure.MarketData.PseEdge;

namespace PseSignalDesk.Infrastructure.MarketData;

/// <summary>
/// The USD/PHP reading for one session: the close the snapshot stores plus the two macro
/// dials that make it interpretable (50D average and 20-session change). Both dials are
/// nullable because a short FX window cannot support them and a fabricated flat reading
/// would be worse than reporting nothing.
/// </summary>
internal sealed record UsdPhpQuote(decimal Last, decimal? Sma50, decimal? Change20dPct);

/// <summary>
/// Best-effort cross-asset macro read for one session. Every field is nullable: an unavailable
/// Yahoo series leaves that dial unreported instead of failing the PSE run or storing a zero.
/// </summary>
internal sealed record MacroBenchmarks(
    decimal? Us10YClosePct,
    decimal? Us10YChange20dBps,
    decimal? BrentUsd,
    decimal? BrentChange20dPct,
    decimal? EpheCloseUsd,
    decimal? EpheChange20dPct,
    decimal? DxyClose = null,
    decimal? DxyChange20dPct = null,
    decimal? VixClose = null,
    decimal? VixChange20dPct = null,
    decimal? Us3MYieldPct = null,
    decimal? Us10Y3MSpreadBps = null,
    decimal? EmbCloseUsd = null,
    decimal? EmbChange20dPct = null,
    decimal? GoldUsd = null,
    decimal? GoldChange20dPct = null,
    decimal? CopperUsd = null,
    decimal? CopperChange20dPct = null)
{
    public static MacroBenchmarks Empty { get; } = new(null, null, null, null, null, null);
}

/// <summary>
/// Live-only market data. Every candle comes from Yahoo Finance's v8 chart endpoint
/// (<c>PSEI.PS</c>, <c>PHP=X</c> and each tracked <c>{TICKER}.PS</c> symbol) and every
/// disclosure from PSE Edge. Any upstream failure raises
/// <see cref="MarketDataUnavailableException"/> (HTTP 503): there is no synthetic
/// series, no modelled history and no fallback batch.
/// </summary>
public sealed partial class PseMarketDataProvider : IMarketDataProvider
{

    private const string UsdPhpSymbol = "PHP=X";

    private const int MinimumIndexBars = QuantitativeFilterService.SmaLongPeriod;

    private const int MinimumStockBars = QuantitativeFilterService.SmaLongPeriod;

    private const int MinimumStockCount = 10;

    private const int MinimumProxyConstituents = 6;

    private const int MaxSessionLagDays = 7;

    private const int MacroLookbackDays = 75;

    private const string LiveQuotationSource = "pse-dqr-live";

    /// <summary>
    /// How many per-company disclosure pages are in flight at once. The fan-out is at most one
    /// request per screened name, so the cap is politeness to the exchange rather than a
    /// throughput requirement.
    /// </summary>
    private const int CompanyDisclosureConcurrency = 8;

    /// <summary>
    /// Upstream freshness bounds. A run only needs the tape to be right for as long as it lasts,
    /// and the daily run, a backtest and the research panel all request the same chart URLs, so a
    /// chart body is reused for ten minutes and an Edge page for five. <see cref="InvalidateCache"/>
    /// clears both when a caller needs the newest tape instead.
    /// </summary>
    private static readonly TimeSpan ChartCacheTimeToLive = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan DisclosureCacheTimeToLive = TimeSpan.FromMinutes(5);

    private static readonly Regex AnchorTextRegex = new(
        "<a[^>]*>(?<text>[^<]{15,240})</a>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TitleAttributeRegex = new(
        "title=\"(?<text>[^\"]{15,240})\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TableRowRegex = new(
        "<tr[^>]*>(?<row>.*?)</tr>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex TableCellRegex = new(
        "<t[dh][^>]*>(?<cell>.*?)</t[dh]>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

    /// <summary>Page furniture that is a link but never a filing subject.</summary>
    private static readonly Regex NoiseTextRegex = new(
        @"^(?:view|download|print|share|more|read|details?|back|next|previous)\b|\.(?:pdf|html?)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Entity words a headline routinely abbreviates or drops from a company name.</summary>
    private static readonly HashSet<string> LegalSuffixWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "inc", "incorporated", "corp", "corporation", "co", "company", "holdings", "holding", "group"
    };

    private static readonly Regex FilingDateRegex = new(
        @"(?<m>\d{1,2})/(?<d>\d{1,2})/(?<y>\d{4})",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// The disclosure table prints <c>Nov 26, 2026 05:20 PM</c> instead of <c>11/26/2026</c>. Both
    /// forms have to be readable: a date the parser misses is not merely unparsed, it is kept as a
    /// <em>subject line</em> and the filing is back-dated to the session.
    /// </summary>
    private static readonly Regex AnnounceDateRegex = new(
        @"(?<mon>Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\s+(?<d>\d{1,2}),\s*(?<y>\d{4})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly string[] MonthAbbreviations =
    {
        "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"
    };

    /// <summary>
    /// The short code cells of a disclosure table — <c>13-1</c>, <c>4-23</c>, <c>ETF-1</c>,
    /// <c>DD-5</c>, <c>C08413-2026</c>, <c>DN00191-2026</c>. They are the PSE form and report
    /// numbers that identify a filing, never a subject line, and the live table prints them in the
    /// same row after the subject.
    /// </summary>
    private static readonly Regex FilingIdentifierRegex = new(
        @"^(?:[A-Z]{0,4}\d{0,5}-\d{1,4}(?:-\d{4})?|\d{1,3}-[A-Z])$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly HttpClient _httpClient;

    private readonly MarketDataOptions _options;

    private readonly ILogger<PseMarketDataProvider> _logger;

    private readonly IDailyQuotationParser _quotationParser;

    private readonly MarketDataCache _cache;

    /// <summary>
    /// What each upstream actually answered during the last run. A silent degradation (Edge
    /// answering "no records found" for the disclosure feed) is invisible in the return value, so
    /// it is recorded here and surfaced by <c>GET /api/health/feeds</c>.
    /// </summary>
    private readonly IFeedHealthRegistry _feedHealth;

    /// <summary>
    /// The index symbols and proxy constituents as they are actually fetched: blank and repeated
    /// entries removed. The configuration binder appends a section onto the code defaults, so a
    /// section that repeats them would otherwise request the same symbol twice and report a
    /// doubled constituent count in the failure message.
    /// </summary>
    private readonly IReadOnlyList<string> _indexSymbols;

    private readonly IReadOnlyList<string> _proxyConstituents;

    /// <summary>
    /// The exchange's own company directory, used to discover the traded universe live. Null when
    /// <see cref="MarketDataOptions.EnablePseEdgeUniverse"/> is off, in which case the compiled
    /// catalog is the universe and the screen can only ever rank its names.
    /// </summary>
    private readonly PseEdgeCompanyDirectory? _companyDirectory;

    /// <summary>
    /// The exchange's own daily history, used when a Yahoo chart carries no series. Null when
    /// <see cref="MarketDataOptions.EnablePseEdgeHistory"/> is off.
    /// </summary>
    private readonly PseEdgeHistorySource? _edgeHistory;

    /// <summary>
    /// The per-company disclosure listing, used to attribute a filing by the exchange's own
    /// <c>cmpy_id</c>. Always constructed — the option that bounds it is read per call, so a limit
    /// of zero disables the work without changing the object graph.
    /// </summary>
    private readonly PseEdgeDisclosureSource _companyDisclosures;

    /// <summary>
    /// The exchange's own dividends table, used to give a PSE name the cash dividends Yahoo no
    /// longer publishes. Null when <see cref="MarketDataOptions.EnablePseEdgeDividends"/> is off.
    /// </summary>
    private readonly PseEdgeDividendSource? _edgeDividends;

    private readonly PseEdgeFundamentalsSource? _edgeFundamentals;

    private readonly PseEdgeInsiderSource? _edgeInsiders;

    private readonly PseEdgeDisclosureBodySource? _edgeDisclosureBodies;

    public PseMarketDataProvider(
        HttpClient httpClient,
        IOptions<MarketDataOptions> options,
        ILogger<PseMarketDataProvider> logger,
        IDailyQuotationParser? quotationParser = null,
        MarketDataCache? cache = null,
        IFeedHealthRegistry? feedHealth = null)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
        _quotationParser = quotationParser ?? new PseDailyQuotationParser();
        _cache = cache ?? new MarketDataCache();

        // A hand-built provider (every test, any DI-free caller) gets its own private ledger, so
        // recording never requires the container and never leaks between instances.
        _feedHealth = feedHealth ?? new FeedHealthRegistry();
        _indexSymbols = MarketDataOptions.DistinctNonBlank(_options.IndexYahooSymbols);
        _proxyConstituents = MarketDataOptions.DistinctNonBlank(_options.IndexProxyConstituents);
        _companyDirectory = _options.EnablePseEdgeUniverse && _options.EnablePseEdgeHistory
            ? new PseEdgeCompanyDirectory(httpClient, _options, _cache, logger, _feedHealth)
            : null;
        _edgeHistory = _options.EnablePseEdgeHistory
            ? new PseEdgeHistorySource(httpClient, _options, _cache, logger, _feedHealth)
            : null;
        _companyDisclosures = new PseEdgeDisclosureSource(httpClient, _options, _cache, logger, _feedHealth);
        _edgeDividends = _options.EnablePseEdgeHistory && _options.EnablePseEdgeDividends
            ? new PseEdgeDividendSource(httpClient, _options, _cache, logger, _feedHealth)
            : null;
        _edgeFundamentals = _options.EnablePseEdgeHistory && _options.EnablePseEdgeFundamentals
            ? new PseEdgeFundamentalsSource(httpClient, _options, _cache, logger, _feedHealth)
            : null;
        _edgeInsiders = _options.EnablePseEdgeHistory && _options.EnablePseEdgeInsiders
            ? new PseEdgeInsiderSource(httpClient, _options, _cache, logger, _feedHealth)
            : null;
        _edgeDisclosureBodies = _options.EnablePseEdgeHistory && _options.EnablePseEdgeDisclosureBodies
            ? new PseEdgeDisclosureBodySource(httpClient, _options, _cache, logger)
            : null;


    }

    /// <summary>
    /// Drops every cached upstream response so the next fetch reflects the live tape. The
    /// container registers the cache as a singleton, so this clears it for every provider
    /// instance in the process; providers built by hand own their private cache.
    /// </summary>
    public void InvalidateCache() => _cache.Clear();

    public Task<MarketDataBatch> FetchAsync(
        DateOnly tradeDate,
        CancellationToken cancellationToken = default) =>
        FetchAsync(tradeDate, lookbackDaysOverride: null, cancellationToken);

    /// <summary>
    /// Fetches the session with an explicit calendar lookback. The walk-forward backtester
    /// asks for roughly two years so its replay has real history, while the daily run keeps
    /// the configured short window and stays fast.
    /// </summary>
    public async Task<MarketDataBatch> FetchAsync(
        DateOnly tradeDate,
        int? lookbackDaysOverride,
        CancellationToken cancellationToken = default)
    {
        // Every counter below describes this run. Process-lifetime sources (embeddings) keep
        // theirs, because they are exercised at indexing time rather than per session.
        _feedHealth.BeginRun();

        var lookbackDays = NormalizeLookback(lookbackDaysOverride);
        var index = await ResolveIndexAsync(tradeDate, lookbackDays, cancellationToken);
        var indexBars = index.Bars;
        var sessionDate = indexBars[^1].Date;

        var (pseiClose, pseiSma50, pseiSma200, regime, indexVsSma50Pct, indexVsSma200Pct, indexSma50VsSma200Pct, indexReturn1dPct) =
            ComputeIndexRegime(index);
        var pseiRealizedVol20dPct = QuantitativeFilterService.ComputeRealizedVolatilityPct(
            indexBars.Select(bar => bar.Close).ToList());

        // Every remaining stage is addressed by the session date the index just decided, and none
        // of them needs another's result, so they run together instead of in a chain: the FX
        // series, the Edge pages, the DQR and the macro dials are downloaded while the ticker
        // charts are already in flight. The stock stage still reads the disclosure map — it
        // attaches each ticker's headlines — but it only awaits that map once its own chart has
        // landed, so a slow Edge page no longer holds up 24 chart downloads.
        // The universe is resolved once and awaited by everyone who needs it: the stock fan-out
        // decides who is fetched, the Edge pages decide whose filing is whose, and the DQR decides
        // which printed symbols are names it recognizes. Resolving it once keeps those three views
        // of "the market" identical within one session.
        var universeTask = ResolveUniverseAsync(cancellationToken);
        var usdPhpTask = FetchUsdPhpAsync(sessionDate, lookbackDays, cancellationToken);
        var disclosuresTask = FetchDisclosuresAsync(sessionDate, universeTask, cancellationToken);
        var quotationTask = TryFetchQuotationReportAsync(sessionDate, universeTask, cancellationToken);
        var macroTask = FetchMacroBenchmarksAsync(sessionDate, cancellationToken);
        var stocksTask = FetchStocksAsync(sessionDate, universeTask, disclosuresTask, lookbackDays, cancellationToken);

        await Task.WhenAll(usdPhpTask, disclosuresTask, quotationTask, macroTask, stocksTask);

        var usdPhp = await usdPhpTask;
        var stocks = await stocksTask;

        // The two best-effort enrichments were part of the same fan-out: the DQR and the macro
        // symbols fail soft to null, and the run keeps its live-only guarantees.
        var quotation = await quotationTask;
        var macro = await macroTask;
        var netForeignFlowPhp = quotation?.MarketNetForeignFlowPhp;
        var foreignFlowSource = netForeignFlowPhp is null ? null : LiveQuotationSource;
        stocks = ApplyQuotationReport(stocks, quotation, sessionDate);

        _logger.LogInformation(
            "Live market data for the {SessionDate} PSE session: PSEi {PseiClose}, {Regime}, USD/PHP {UsdPhp}, " +
            "{Stocks} tickers, market net foreign {NetForeign}, US10Y {Us10Y}, DQR {Dqr}.",
            sessionDate,
            pseiClose,
            regime,
            usdPhp.Last,
            stocks.Count,
            netForeignFlowPhp?.ToString("0.##") ?? "unreported",
            macro.Us10YClosePct?.ToString("0.###") ?? "unreported",
            quotation is null ? "unavailable" : "parsed");

        return new MarketDataBatch(
            // The snapshot is dated by the real session (the newest PSEI bar), never by the
            // calendar day that was requested, so a weekend/holiday run cannot create a
            // phantom trading day in the drift chain.
            TradeDate: sessionDate,
            PseiClose: pseiClose,
            PseiSma50: pseiSma50,
            PseiSma200: pseiSma200,
            NetForeignFlowPhp: netForeignFlowPhp,
            UsdPhp: usdPhp.Last,
            MarketRegime: regime,
            RegimeNote: BuildRegimeNote(
                pseiClose,
                pseiSma50,
                pseiSma200,
                usdPhp,
                pseiRealizedVol20dPct,
                netForeignFlowPhp,
                foreignFlowSource,
                index,
                macro,
                indexReturn1dPct),
            Stocks: stocks,
            Source: quotation is null ? "yahoo-finance+pse-edge" : "yahoo-finance+pse-edge+pse-dqr",
            IndexBars: indexBars,
            UsdPhpSma50: usdPhp.Sma50,
            UsdPhpChange20dPct: usdPhp.Change20dPct,
            PseiRealizedVol20dPct: pseiRealizedVol20dPct,
            Us10YClosePct: macro.Us10YClosePct,
            Us10YChange20dBps: macro.Us10YChange20dBps,
            BrentUsd: macro.BrentUsd,
            BrentChange20dPct: macro.BrentChange20dPct,
            EpheCloseUsd: macro.EpheCloseUsd,
            EpheChange20dPct: macro.EpheChange20dPct,
            ForeignFlowSource: foreignFlowSource,
            IndexVsSma50Pct: indexVsSma50Pct,
            IndexVsSma200Pct: indexVsSma200Pct,
            IndexSma50VsSma200Pct: indexSma50VsSma200Pct,
            IndexReturn1dPct: indexReturn1dPct,
            DxyClose: macro.DxyClose,
            DxyChange20dPct: macro.DxyChange20dPct,
            VixClose: macro.VixClose,
            VixChange20dPct: macro.VixChange20dPct,
            Us3MYieldPct: macro.Us3MYieldPct,
            Us10Y3MSpreadBps: macro.Us10Y3MSpreadBps,
            EmbCloseUsd: macro.EmbCloseUsd,
            EmbChange20dPct: macro.EmbChange20dPct,
            GoldUsd: macro.GoldUsd,
            GoldChange20dPct: macro.GoldChange20dPct,
            CopperUsd: macro.CopperUsd,
            CopperChange20dPct: macro.CopperChange20dPct);
    }

    /// <summary>
    /// Whether the symbol is part of the live listed universe. The research endpoint uses it to
    /// label a name as "ranked" instead of "researched on demand". The answer comes from the
    /// exchange directory read for this process, never from a compiled list: a name the exchange
    /// lists is ranked whether or not any curated metadata exists for it.
    /// </summary>
    public bool IsTracked(string symbol)
    {
        var ticker = (symbol ?? string.Empty).Trim();

        return ticker.Length > 0 &&
               ListedUniverse().Any(info => string.Equals(info.Ticker, ticker, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The listed universe as plain metadata, so the terminal can search by company name and the
    /// research endpoint can resolve "Jollibee" to JFC without ever asking the model. It reads the
    /// directory copy this process has already fetched; a caller that must not serve a stale list
    /// uses <see cref="GetCatalogAsync"/>.
    /// </summary>
    public IReadOnlyList<CatalogStockDto> GetCatalog() => ToCatalog(ListedUniverse());

    /// <summary>
    /// The listed universe as plain metadata, discovered from the exchange on demand. This is the
    /// catalogue the terminal searches: 283 listed equities on 2026-12-01, not a compiled
    /// sixty-four. A directory that cannot be read falls back to the curated rows — search must
    /// still answer — while a <em>run</em> refuses to rank at all (see
    /// <see cref="ResolveUniverseAsync"/>), because a narrowed screen is a preselected one.
    /// </summary>
    public async Task<IReadOnlyList<CatalogStockDto>> GetCatalogAsync(
        CancellationToken cancellationToken = default)
    {
        if (_companyDirectory is null)
        {
            return ToCatalog(PseTickerCatalog.All);
        }

        var listings = await _companyDirectory.FetchAsync(cancellationToken);

        return listings.Count == 0 ? ToCatalog(PseTickerCatalog.All) : ToCatalog(MapListings(listings));
    }

    /// <summary>
    /// The live universe this process knows about without another request: the last directory read
    /// when there is one, the curated rows otherwise. Sync callers (the research name resolver)
    /// use it; anything that decides who gets ranked resolves the universe properly.
    /// </summary>
    private IReadOnlyList<PseTickerInfo> ListedUniverse()
    {
        var listings = _companyDirectory?.LastKnown;

        return listings is { Count: > 0 } ? MapListings(listings) : PseTickerCatalog.All;
    }

    private static IReadOnlyList<CatalogStockDto> ToCatalog(IReadOnlyList<PseTickerInfo> universe) =>
        universe
            .Select(item => new CatalogStockDto(item.Ticker, item.CompanyName, item.Sector))
            .ToList();

    /// <summary>One name of the live universe, or null when the exchange does not list it.</summary>
    private PseTickerInfo? FindInUniverse(string ticker) =>
        ListedUniverse().FirstOrDefault(
            info => string.Equals(info.Ticker, ticker, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// One directory row as the desk sees a name. A row the curated catalog already knows keeps
    /// its aliases, disclosure phrases and curated sector — that metadata is what makes filing
    /// attribution and name search exact — while a row it has never seen is built from the
    /// exchange's own name, symbol and sector.
    /// </summary>
    private static IReadOnlyList<PseTickerInfo> MapListings(IReadOnlyList<ExchangeListing> listings)
    {
        var universe = new List<PseTickerInfo>(listings.Count);
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var listing in listings)
        {
            if (!known.Add(listing.Symbol))
            {
                continue;
            }

            universe.Add(PseTickerCatalog.Find(listing.Symbol) ??
                         new PseTickerInfo(
                             listing.Symbol,
                             $"{listing.Symbol}.PS",
                             listing.CompanyName,
                             PseEdgeCompanyDirectory.NormalizeSector(listing.Sector, listing.Subsector)));
        }

        return universe;
    }

    /// <summary>
    /// On-demand research for one symbol. It accepts any <c>{TICKER}.PS</c>, not only the names the
    /// curated catalog knows: a symbol the exchange lists is named, sectored and priced exactly like
    /// a curated one, and a symbol nobody lists is still researched (labelled with its own ticker).
    /// Returns null when there is no usable 200-session series. PSE Edge headlines are best-effort
    /// here: a scrape failure never blocks the research.
    /// </summary>
    public async Task<StockMarketData?> FetchSingleStockAsync(
        string symbol,
        DateOnly tradeDate,
        CancellationToken cancellationToken = default)
    {
        var ticker = (symbol ?? string.Empty).Trim().ToUpperInvariant();
        if (ticker.Length == 0)
        {
            return null;
        }

        // The name and sector come from the live universe too: a directory-only symbol must not be
        // displayed as a bare ticker in a "PSE" sector, which is what a catalog-only lookup did.
        var known = FindInUniverse(ticker);
        var yahooSymbol = known?.YahooSymbol ?? $"{ticker}.PS";
        var chart = await FetchChartAsync(
            yahooSymbol,
            tradeDate,
            _options.LookbackCalendarDays,
            cancellationToken,
            dropZeroVolume: true);

        chart = await WithEdgeHistoryAsync(
            chart,
            ticker,
            tradeDate,
            _options.LookbackCalendarDays,
            MinimumStockBars,
            cancellationToken);

        chart = await WithEdgeDividendsAsync(chart, ticker, tradeDate, cancellationToken);

        if (chart.SymbolUnavailable || chart.Bars.Count < MinimumStockBars)
        {
            _logger.LogInformation(
                "No usable research series for {Ticker} ({Symbol}): {Reason}.",
                ticker,
                yahooSymbol,
                (chart.SymbolUnavailable ? chart.UnavailableReason ?? "no chart" : $"{chart.Bars.Count} bars")
                    .TrimEnd('.'));

            return null;
        }

        var sessionDate = chart.Bars[^1].Date;
        var companyName = known?.CompanyName ?? ticker;
        var sector = known?.Sector ?? "PSE";
        IReadOnlyList<StockDisclosure> disclosures = Array.Empty<StockDisclosure>();

        if (_options.EnablePseEdgeHistory && _options.DisclosureCompanyFanoutLimit > 0)
        {
            disclosures = await _companyDisclosures.FetchAsync(ticker, sessionDate, cancellationToken);
        }

        if (disclosures.Count == 0)
        {
            try
            {
                var html = await FetchDisclosureHtmlAsync(cancellationToken);
                var filings = ExtractFilings(html, sessionDate);
                var universe = await ResolveAttributionUniverseAsync(cancellationToken);

                // The headline is matched against the whole listed universe, so a name the curated
                // catalog never knew is attributed by its own legal name. A bare ticker token is
                // the last resort, and it never overrides a phrase match.
                disclosures = AttributeFilings(filings, universe).TryGetValue(ticker, out var attributed)
                    ? attributed
                        .OrderByDescending(filing => filing.Date)
                        .Take(3)
                        .Select(filing => new StockDisclosure(filing.Date, filing.Headline, "Disclosure"))
                        .ToList()
                    : filings
                        .Where(filing => ContainsToken(filing.Headline, ticker))
                        .OrderByDescending(filing => filing.Date)
                        .Take(3)
                        .Select(filing => new StockDisclosure(filing.Date, filing.Headline, "Disclosure"))
                        .ToList();
            }
            catch (MarketDataUnavailableException ex)
            {
                _logger.LogWarning(ex, "PSE Edge disclosures unavailable for the {Ticker} research fetch.", ticker);
                disclosures = Array.Empty<StockDisclosure>();
            }
        }

        return new StockMarketData(
            ticker,
            companyName,
            sector,
            chart.Bars,
            NetForeignTodayPhp: null,
            disclosures,
            chart.Dividends);
    }

    /// <summary>
    /// Fetches every chart in the resolved universe — the exchange's own directory, with the curated
    /// catalog as metadata — with bounded concurrency. Symbols
    /// without a chart, without 200 bars or without a bar on the PSE session date are
    /// skipped with a warning; transport failures are fatal. Fewer than ten surviving
    /// names means the universe is not tradeable, so the run fails.
    /// </summary>
    /// <remarks>
    /// The disclosure map arrives as a task rather than a dictionary so the Edge pages can be
    /// scraped while these charts are downloading: each ticker awaits it only after its own
    /// chart has landed, which is the same point at which it used to read a finished map.
    /// </remarks>
    private async Task<IReadOnlyList<StockMarketData>> FetchStocksAsync(
        DateOnly sessionDate,
        Task<IReadOnlyList<PseTickerInfo>> universeTask,
        Task<IReadOnlyDictionary<string, IReadOnlyList<StockDisclosure>>> disclosuresTask,
        int lookbackDays,
        CancellationToken cancellationToken)
    {
        using var throttle = new SemaphoreSlim(Math.Max(1, _options.MaxConcurrency));

        var universe = await universeTask;

        var tasks = universe
            .Select(info => FetchStockAsync(
                info,
                sessionDate,
                disclosuresTask,
                lookbackDays,
                throttle,
                // A name the curated catalog does not know was discovered from the exchange's own
                // directory, and Yahoo no longer serves any PSE equity: probing it first would be a
                // guaranteed 404 and, across two hundred new names, a rate-limit risk. It is read
                // from the exchange's daily history directly.
                preferEdgeHistory: PseTickerCatalog.Find(info.Ticker) is null,
                cancellationToken))
            .ToList();

        var results = await Task.WhenAll(tasks);
        var stocks = results.Where(stock => stock is not null).Select(stock => stock!).ToList();

        if (stocks.Count < MinimumStockCount)
        {
            throw new MarketDataUnavailableException(
                $"Only {stocks.Count} listed PSE tickers had {MinimumStockBars}+ live daily bars on the " +
                $"{sessionDate:yyyy-MM-dd} session; at least {MinimumStockCount} are required to rank a Top 10.");
        }

        return stocks;
    }

    /// <summary>
    /// The traded universe for one session: every equity the exchange's own directory lists, with
    /// the curated catalog used as metadata rather than as the list.
    /// <para>
    /// A discovered symbol that the catalog also knows keeps the catalog's record, because that
    /// record carries the disclosure-attribution phrases and search aliases a filing's headline is
    /// matched against, and its sector is already in the desk's vocabulary. A discovered symbol the
    /// catalog has never seen is built from the exchange's own row: its symbol, its company name
    /// and its sector mapped into the desk's buckets. Nothing about a name's rank, price or odds
    /// comes from either list.
    /// </para>
    /// <para>
    /// The universe is the directory and only the directory. A curated name the exchange does not
    /// list is <b>not</b> appended, and a directory that cannot be read is a <b>run failure</b>
    /// rather than a fallback: appending a literal, or ranking a subset of it, is precisely the
    /// preselection this method exists to remove. Operators who want the old catalog-only screen
    /// turn <c>MarketData:EnablePseEdgeUniverse</c> off, which is an explicit choice and logged.
    /// </para>
    /// </summary>
    private async Task<IReadOnlyList<PseTickerInfo>> ResolveUniverseAsync(CancellationToken cancellationToken)
    {
        if (_companyDirectory is null)
        {
            // The explicit operator rollback (MarketData:EnablePseEdgeUniverse=false). It is the
            // only path left that can rank a compiled list, and it says so out loud.
            _logger.LogWarning(
                "Universe discovery is disabled, so this session ranks the curated {Count}-name catalog only. " +
                "The Top 10 is then bounded by a source file rather than by the tape.",
                PseTickerCatalog.All.Count);

            return PseTickerCatalog.All;
        }

        var listings = await _companyDirectory.FetchAsync(cancellationToken);

        if (listings.Count == 0)
        {
            // No silent narrowing. Ranking sixty-four curated names and calling it "the Top 10" is
            // exactly the preselection this endpoint exists to remove: the run fails honestly and
            // the operator retries when the exchange answers.
            throw new MarketDataUnavailableException(
                "The PSE company directory could not be read, so there is no live universe to rank. " +
                "The desk does not substitute a curated list: a Top 10 must be drawn from the market itself.");
        }

        var universe = MapListings(listings);

        _logger.LogInformation(
            "Universe for this session: {Count} listed symbol(s), discovered live from the exchange directory.",
            universe.Count);

        return universe;
    }

    /// <summary>
    /// The universe a single-name research request attributes filings with. Research must keep
    /// working while the directory is down — the reader asked about one company, not about the
    /// whole market — so a directory failure falls back to the curated rows instead of a 503. The
    /// fallback only narrows <em>attribution</em>; the price, plan and verdict still come from the
    /// live single-name feed.
    /// </summary>
    private async Task<IReadOnlyList<PseTickerInfo>> ResolveAttributionUniverseAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            return await ResolveUniverseAsync(cancellationToken);
        }
        catch (MarketDataUnavailableException ex)
        {
            _logger.LogWarning(
                "Filings for this research request were attributed against the curated catalog only ({Reason}).",
                ex.Message);

            return PseTickerCatalog.All;
        }
    }
}
