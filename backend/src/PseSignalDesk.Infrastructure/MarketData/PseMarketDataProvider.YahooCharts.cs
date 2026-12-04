using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text;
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
using PseSignalDesk.Infrastructure.MarketData.PseEdge;
using PseSignalDesk.Infrastructure.Scheduling;

namespace PseSignalDesk.Infrastructure.MarketData;

/// <summary>
/// Yahoo Finance chart downloads (equities, the USD/PHP pair and the nine macro dials),
/// the mirror-host failover and the v8 chart JSON parser.
/// </summary>
public sealed partial class PseMarketDataProvider
{
    /// <summary>
    /// Reads the three cross-asset series concurrently. Each is best-effort: a missing series
    /// leaves that dial null and the PSE run continues, because a macro outage must not hide the
    /// live tape.
    /// </summary>
    private async Task<MacroBenchmarks> FetchMacroBenchmarksAsync(
        DateOnly sessionDate,
        CancellationToken cancellationToken)
    {
        var us10YTask = TryFetchMacroSeriesAsync(_options.Us10YahooSymbol, sessionDate, cancellationToken);
        var brentTask = TryFetchMacroSeriesAsync(_options.BrentYahooSymbol, sessionDate, cancellationToken);
        var epheTask = TryFetchMacroSeriesAsync(_options.EpheYahooSymbol, sessionDate, cancellationToken);
        var dxyTask = TryFetchMacroSeriesAsync(_options.DxyYahooSymbol, sessionDate, cancellationToken);
        var vixTask = TryFetchMacroSeriesAsync(_options.VixYahooSymbol, sessionDate, cancellationToken);
        var us3MTask = TryFetchMacroSeriesAsync(_options.Us3MYahooSymbol, sessionDate, cancellationToken);
        var embTask = TryFetchMacroSeriesAsync(_options.EmbYahooSymbol, sessionDate, cancellationToken);
        var goldTask = TryFetchMacroSeriesAsync(_options.GoldYahooSymbol, sessionDate, cancellationToken);
        var copperTask = TryFetchMacroSeriesAsync(_options.CopperYahooSymbol, sessionDate, cancellationToken);

        await Task.WhenAll(
            us10YTask,
            brentTask,
            epheTask,
            dxyTask,
            vixTask,
            us3MTask,
            embTask,
            goldTask,
            copperTask);

        var us10Y = ReadMacroValue(await us10YTask, sessionDate, decimals: 3, changeInBasisPoints: true);
        var brent = ReadMacroValue(await brentTask, sessionDate, decimals: 2);
        var ephe = ReadMacroValue(await epheTask, sessionDate, decimals: 2);
        var dxy = ReadMacroValue(await dxyTask, sessionDate, decimals: 2);
        var vix = ReadMacroValue(await vixTask, sessionDate, decimals: 2);
        var us3M = ReadMacroValue(await us3MTask, sessionDate, decimals: 3, changeInBasisPoints: true);
        var emb = ReadMacroValue(await embTask, sessionDate, decimals: 2);
        var gold = ReadMacroValue(await goldTask, sessionDate, decimals: 2);
        var copper = ReadMacroValue(await copperTask, sessionDate, decimals: 3);

        decimal? curveSpreadBps = us10Y.Close.HasValue && us3M.Close.HasValue
            ? decimal.Round((us10Y.Close.Value - us3M.Close.Value) * 100m, 1, MidpointRounding.AwayFromZero)
            : null;

        // The dials are context, not signals: a missing one is reported, never fabricated.
        var closes = new[]
        {
            us10Y.Close, brent.Close, ephe.Close,
            dxy.Close, vix.Close, us3M.Close, emb.Close, gold.Close, copper.Close
        };
        var reported = closes.Count(close => close is not null);

        if (reported == 0)
        {
            _feedHealth.RecordFailure(
                FeedSource.MacroDials,
                "none of the 9 cross-asset macro dials reported.");
        }
        else if (reported < closes.Length)
        {
            _feedHealth.RecordDegraded(
                FeedSource.MacroDials,
                $"{reported} of {closes.Length} cross-asset dials reported; the rest stay unreported.",
                reported);
        }
        else
        {
            _feedHealth.RecordSuccess(FeedSource.MacroDials, $"{closes.Length} of {closes.Length} cross-asset dials reported.", reported);
        }

        return new MacroBenchmarks(
            us10Y.Close,
            us10Y.Change,
            brent.Close,
            brent.Change,
            ephe.Close,
            ephe.Change,
            dxy.Close,
            dxy.Change,
            vix.Close,
            vix.Change,
            us3M.Close,
            curveSpreadBps,
            emb.Close,
            emb.Change,
            gold.Close,
            gold.Change,
            copper.Close,
            copper.Change);
    }

    private async Task<IReadOnlyList<OhlcvBar>?> TryFetchMacroSeriesAsync(
        string symbol,
        DateOnly sessionDate,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(symbol))
        {
            return null;
        }

        try
        {
            var chart = await FetchChartAsync(
                symbol,
                sessionDate,
                MacroLookbackDays,
                cancellationToken,
                roundToTick: false);

            if (chart.SymbolUnavailable || chart.Bars.Count == 0)
            {
                _logger.LogWarning(
                    "Macro feed {Symbol} returned no usable bars ({Reason}); the dial stays unreported.",
                    symbol,
                    chart.UnavailableReason ?? "empty series");
                return null;
            }

            return chart.Bars;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Macro feed {Symbol} unavailable; the dial stays unreported.", symbol);
            return null;
        }
    }

    /// <summary>
    /// Latest close plus its 20-session change for a macro series. The close must be within a week
    /// of the PSE session; a stale or short series reports null instead of a fabricated level.
    /// Yield changes are expressed in basis points, everything else in percent.
    /// </summary>
    private static (decimal? Close, decimal? Change) ReadMacroValue(
        IReadOnlyList<OhlcvBar>? bars,
        DateOnly sessionDate,
        int decimals,
        bool changeInBasisPoints = false)
    {
        if (bars is null || bars.Count == 0)
        {
            return (null, null);
        }

        var last = bars[^1];

        if (last.Close <= 0m ||
            last.Date > sessionDate ||
            last.Date < sessionDate.AddDays(-MaxSessionLagDays))
        {
            return (null, null);
        }

        var window = bars.Where(bar => bar.Date <= last.Date).ToList();
        decimal? change = null;
        var period = QuantitativeFilterService.MoneyFlowPeriod;

        if (window.Count > period)
        {
            var reference = window[^(period + 1)].Close;

            if (reference > 0m)
            {
                change = changeInBasisPoints
                    ? decimal.Round((last.Close - reference) * 100m, 1, MidpointRounding.AwayFromZero)
                    : decimal.Round((last.Close - reference) / reference * 100m, 2, MidpointRounding.AwayFromZero);
            }
        }

        return (decimal.Round(last.Close, decimals, MidpointRounding.AwayFromZero), change);
    }

    private int NormalizeLookback(int? lookbackDaysOverride) =>
        Math.Max(MinimumIndexBars + 60, lookbackDaysOverride ?? _options.LookbackCalendarDays);

    /// <summary>
    /// Gives a symbol the history it needs from the exchange itself when the Yahoo chart could
    /// not supply it. Yahoo stopped publishing PSE-listed equities (every <c>{TICKER}.PS</c>
    /// answers 404), so a chart with too few bars is retried against PSE Edge before the ticker is
    /// skipped. The Yahoo reason is kept in the diagnostic either way, which is what makes a
    /// failed run name both feeds instead of only the dead one.
    /// </summary>
    private async Task<ChartFetch> WithEdgeHistoryAsync(
        ChartFetch chart,
        string ticker,
        DateOnly tradeDate,
        int lookbackDays,
        int requiredBars,
        CancellationToken cancellationToken)
    {
        if (_edgeHistory is null || chart.Bars.Count >= requiredBars)
        {
            return chart;
        }

        var edge = await _edgeHistory.FetchDailyBarsAsync(ticker, tradeDate, lookbackDays, cancellationToken);

        if (edge.Bars.Count >= requiredBars)
        {
            _logger.LogInformation(
                "Reading {Ticker} from PSE Edge ({Bars} daily bars) because {Source} ({Reason}).",
                ticker,
                edge.Bars.Count,
                chart.SymbolUnavailable ? "Yahoo Finance has no chart" : "Yahoo Finance has too little history",
                chart.UnavailableReason ?? $"{chart.Bars.Count} bar(s)");

            return chart with
            {
                Bars = edge.Bars,
                SymbolUnavailable = false,
                UnavailableReason = null
            };
        }

        // Edge can answer with real bars that still fall short of the window the caller needs — a
        // newly listed security, or a symbol Edge stopped printing — so the bar count and the
        // newest session belong in the diagnostic rather than leaving it blank.
        var edgeOutcome = edge.Failure ??
            $"{edge.Bars.Count} bar(s), newest {edge.Bars[^1].Date:yyyy-MM-dd}";

        var reason = chart.SymbolUnavailable
            ? $"{chart.UnavailableReason} PSE Edge: {edgeOutcome}."
            : $"{chart.Bars.Count} bar(s). PSE Edge: {edgeOutcome}.";

        return chart.SymbolUnavailable
            ? ChartFetch.Missing(reason)
            : chart with { UnavailableReason = reason };
    }

    /// <summary>
    /// Gives a PSE name the cash dividends the exchange attributes to it. Yahoo's
    /// <c>events.dividends</c> block no longer serves PSE-listed equities, so a chart arrives with
    /// an empty list and every trailing yield is reported as unreported; the exchange's own
    /// dividends table is the only public replacement.
    /// <para>
    /// A chart that already carries dividends is left untouched — that is a feed which answered,
    /// and replacing it with a second source would make the yield depend on which fetch ran. A
    /// failed lookup leaves the list empty, exactly the state it was in before, and is reported
    /// through the feed ledger rather than thrown into the run.
    /// </para>
    /// </summary>
    private async Task<ChartFetch> WithEdgeDividendsAsync(
        ChartFetch chart,
        string ticker,
        DateOnly sessionDate,
        CancellationToken cancellationToken)
    {
        if (_edgeDividends is null || chart.Dividends.Count > 0)
        {
            return chart;
        }

        var dividends = await _edgeDividends.FetchCashDividendsAsync(ticker, sessionDate, cancellationToken);

        return dividends.Count == 0 ? chart : chart with { Dividends = dividends };
    }

    /// <summary>
    /// One name of the universe, read with bounded concurrency. A name discovered from the
    /// exchange directory is read from the exchange's history directly: Yahoo publishes no PSE
    /// equity, so probing it first would be a guaranteed 404 per name.
    /// </summary>
    private async Task<StockMarketData?> FetchStockAsync(
        PseTickerInfo info,
        DateOnly sessionDate,
        Task<IReadOnlyDictionary<string, IReadOnlyList<StockDisclosure>>> disclosuresTask,
        int lookbackDays,
        SemaphoreSlim throttle,
        bool preferEdgeHistory,
        CancellationToken cancellationToken)
    {
        await throttle.WaitAsync(cancellationToken);

        try
        {
            var chart = preferEdgeHistory
                ? ChartFetch.Missing(
                    "Yahoo Finance is not probed for a name discovered from the exchange directory")
                : await FetchChartAsync(
                    info.YahooSymbol,
                    sessionDate,
                    lookbackDays,
                    cancellationToken,
                    dropZeroVolume: true);

            chart = await WithEdgeHistoryAsync(
                chart,
                info.Ticker,
                sessionDate,
                lookbackDays,
                MinimumStockBars,
                cancellationToken);

            chart = await WithEdgeDividendsAsync(chart, info.Ticker, sessionDate, cancellationToken);

            if (chart.SymbolUnavailable)
            {
                _logger.LogWarning(
                    "Skipping {Ticker}: no live daily series for {Symbol} ({Reason}).",
                    info.Ticker,
                    info.YahooSymbol,
                    (chart.UnavailableReason ?? "no chart").TrimEnd('.'));
                return null;
            }

            if (chart.Bars.Count < MinimumStockBars)
            {
                _logger.LogWarning(
                    "Skipping {Ticker}: only {Bars} live bars on or before {Date} ({Required} required).",
                    info.Ticker,
                    chart.Bars.Count,
                    sessionDate,
                    MinimumStockBars);
                return null;
            }

            var latest = chart.Bars[^1];
            if (latest.Date != sessionDate)
            {
                _logger.LogWarning(
                    "Skipping {Ticker}: latest live bar is {BarDate} but the PSE session is {SessionDate}.",
                    info.Ticker,
                    latest.Date,
                    sessionDate);
                return null;
            }

            var disclosures = await disclosuresTask;

            var tickerDisclosures = disclosures.TryGetValue(info.Ticker, out var headlines)
                ? headlines
                : Array.Empty<StockDisclosure>();

            return new StockMarketData(
                info.Ticker,
                info.CompanyName,
                info.Sector,
                chart.Bars,
                NetForeignTodayPhp: null,
                tickerDisclosures,
                chart.Dividends);
        }
        finally
        {
            throttle.Release();
        }
    }

    /// <summary>
    /// Calls the Yahoo Finance v8 chart endpoint for one symbol. A non-2xx status,
    /// timeout or transport error is a feed failure (503); a 404 is reported as an
    /// unavailable symbol so callers can skip delisted names.
    /// </summary>
    /// <remarks>
    /// The raw JSON body is cached per chart URL for <see cref="ChartCacheTimeToLive"/>, so the
    /// index, the FX series, every stock and the two-year backtest window reuse one download
    /// instead of repeating it per call site. Parsing stays per call because two callers can ask
    /// for the same body with different tick rounding and volume filters. A failure is never
    /// cached, so the mirror host is tried immediately.
    /// </remarks>
    private async Task<ChartFetch> FetchChartAsync(
        string symbol,
        DateOnly tradeDate,
        int lookbackDays,
        CancellationToken cancellationToken,
        bool roundToTick = true,
        bool dropZeroVolume = false)
    {
        var hosts = YahooHosts();

        for (var hostIndex = 0; hostIndex < hosts.Count; hostIndex++)
        {
            var uri = BuildChartUri(hosts[hostIndex], symbol, tradeDate, lookbackDays);

            try
            {
                // The shared download is not tied to this caller's token: abandoning one request
                // must not cancel a response another request is waiting for. GetChartBodyAsync
                // still applies the configured per-request timeout on its own.
                var body = await _cache.GetOrAddAsync(
                    $"chart:{uri.AbsoluteUri}",
                    ChartCacheTimeToLive,
                    () => GetChartBodyAsync(uri, symbol, CancellationToken.None),
                    cancellationToken);

                if (body is null)
                {
                    return ChartFetch.Missing($"HTTP 404 for {symbol}.");
                }

                var fetch = ParseChart(symbol, body, tradeDate, roundToTick, dropZeroVolume);

                // One observation per answered chart. A body with no series is a skip: the host
                // answered correctly, it simply does not publish this symbol (every {TICKER}.PS
                // is in that state today).
                if (fetch.SymbolUnavailable)
                {
                    _feedHealth.RecordSkipped(
                        FeedSource.YahooCharts,
                        $"{symbol}: {(fetch.UnavailableReason ?? "no series").TrimEnd('.')}");
                }
                else
                {
                    _feedHealth.RecordSuccess(
                        FeedSource.YahooCharts,
                        $"{symbol}: {fetch.Bars.Count} bar(s).",
                        fetch.Bars.Count);
                }

                return fetch;
            }
            catch (MarketDataUnavailableException ex) when (hostIndex < hosts.Count - 1)
            {
                // A transport error or 5xx on the primary host is retried on the mirror host: the
                // two serve the same payload, so a single host outage must not take the desk down.
                // A 404 is host-independent and returns above instead of being retried.
                _logger.LogWarning(
                    ex,
                    "Yahoo host {Host} failed for {Symbol}; retrying on {FallbackHost}.",
                    hosts[hostIndex],
                    symbol,
                    hosts[hostIndex + 1]);
            }
        }

        throw new MarketDataUnavailableException($"Yahoo Finance is unreachable for {symbol}.");
    }

    /// <summary>The hosts tried for a chart request, primary first.</summary>
    private IReadOnlyList<string> YahooHosts()
    {
        var primary = (_options.YahooFinanceBaseUrl ?? string.Empty).Trim();
        var fallback = (_options.YahooFinanceFallbackBaseUrl ?? string.Empty).Trim();
        var hosts = new List<string>(2);

        if (primary.Length > 0)
        {
            hosts.Add(primary);
        }

        if (fallback.Length > 0 && !string.Equals(fallback, primary, StringComparison.OrdinalIgnoreCase))
        {
            hosts.Add(fallback);
        }

        return hosts.Count > 0 ? hosts : new List<string> { "https://query1.finance.yahoo.com" };
    }

    /// <summary>
    /// One chart GET. Returns null for a 404 (the symbol is not published), which callers turn
    /// into a skipped ticker, and raises <see cref="MarketDataUnavailableException"/> for every
    /// other failure so the caller can decide whether to retry the mirror host.
    /// </summary>
    private async Task<string?> GetChartBodyAsync(Uri uri, string symbol, CancellationToken cancellationToken)
    {
        using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        requestTimeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.RequestTimeoutSeconds)));

        try
        {
            using var response = await _httpClient.GetAsync(uri, requestTimeout.Token);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _feedHealth.RecordSkipped(
                    FeedSource.YahooCharts,
                    $"{symbol}: HTTP 404 (Yahoo does not publish this symbol).");
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                _feedHealth.RecordFailure(
                    FeedSource.YahooCharts,
                    $"{symbol}: HTTP {(int)response.StatusCode}.");

                throw new MarketDataUnavailableException(
                    $"Yahoo Finance returned HTTP {(int)response.StatusCode} for {symbol}. " +
                    "The live feed is unavailable, so no signal can be produced.");
            }

            return await response.Content.ReadAsStringAsync(requestTimeout.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A caller abort (tab closed, request replaced) is never a feed failure.
            throw;
        }
        catch (OperationCanceledException ex)
        {
            _feedHealth.RecordFailure(
                FeedSource.YahooCharts,
                $"{symbol}: no answer within {_options.RequestTimeoutSeconds}s.");

            throw new MarketDataUnavailableException(
                $"Yahoo Finance did not answer for {symbol} within {_options.RequestTimeoutSeconds}s.",
                ex);
        }
        catch (HttpRequestException ex)
        {
            _feedHealth.RecordFailure(
                FeedSource.YahooCharts,
                $"{symbol}: transport error ({ex.GetType().Name}).");

            throw new MarketDataUnavailableException($"Could not reach Yahoo Finance for {symbol}.", ex);
        }
    }

    private Uri BuildChartUri(string baseUrl, string symbol, DateOnly tradeDate, int lookbackDays)
    {
        var origin = baseUrl.TrimEnd('/');
        var lookback = Math.Max(1, lookbackDays);
        var period1 = StartOfManilaDay(tradeDate.AddDays(-lookback));
        var period2 = EndOfManilaDay(tradeDate);

        return new Uri(
            $"{origin}/v8/finance/chart/{Uri.EscapeDataString(symbol)}" +
            $"?interval=1d&includePrePost=false&events=div&period1={period1}&period2={period2}");
    }

    private static long StartOfManilaDay(DateOnly date)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, ManilaTimeZone.Instance.GetUtcOffset(local)).ToUnixTimeSeconds();
    }

    private static long EndOfManilaDay(DateOnly date)
    {
        var local = date.ToDateTime(new TimeOnly(23, 59, 59), DateTimeKind.Unspecified);
        return new DateTimeOffset(local, ManilaTimeZone.Instance.GetUtcOffset(local)).ToUnixTimeSeconds();
    }

    /// <summary>
    /// Parses <c>chart.result[0].timestamp</c> plus
    /// <c>chart.result[0].indicators.quote[0]</c> into daily bars, keeping only sessions on or
    /// before the requested trade date. PSE candles are rounded onto the exchange tick grid;
    /// macro series (yields, Brent, EPHE) pass <paramref name="roundToTick"/> as false because a
    /// 4.352% yield or a USD 71.83 barrel is not orderable on the PSE.
    /// </summary>
    private static ChartFetch ParseChart(
        string symbol,
        string body,
        DateOnly tradeDate,
        bool roundToTick = true,
        bool dropZeroVolume = false)
    {
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new MarketDataUnavailableException($"Yahoo Finance returned malformed JSON for {symbol}.", ex);
        }

        using (document)
        {
            if (!document.RootElement.TryGetProperty("chart", out var chart) ||
                chart.ValueKind != JsonValueKind.Object)
            {
                throw new MarketDataUnavailableException(
                    $"Yahoo Finance returned a payload without a chart section for {symbol}.");
            }

            if (chart.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
            {
                return ChartFetch.Missing($"Yahoo Finance error for {symbol}: {DescribeError(error)}");
            }

            if (!chart.TryGetProperty("result", out var result) ||
                result.ValueKind != JsonValueKind.Array ||
                result.GetArrayLength() == 0)
            {
                return ChartFetch.Missing($"Yahoo Finance returned no chart result for {symbol}.");
            }

            var node = result[0];
            var dividends = ReadDividends(node, tradeDate);

            // The quote block carries the live index reading and whether the regular session that
            // produced it has already closed. Both are read before the bars so a partial candle can
            // be recognised instead of being stored as a finished session.
            var meta = node.TryGetProperty("meta", out var metaElement) && metaElement.ValueKind == JsonValueKind.Object
                ? metaElement
                : (JsonElement?)null;
            var livePrice = ReadMetaPrice(meta);
            var (liveDate, sessionInProgress) = ReadSessionProgress(meta);

            if (!node.TryGetProperty("timestamp", out var timestamps) ||
                timestamps.ValueKind != JsonValueKind.Array)
            {
                return ChartFetch.Empty($"Yahoo Finance returned no timestamps for {symbol}.");
            }

            if (!node.TryGetProperty("indicators", out var indicators) ||
                !indicators.TryGetProperty("quote", out var quotes) ||
                quotes.ValueKind != JsonValueKind.Array ||
                quotes.GetArrayLength() == 0)
            {
                return ChartFetch.Empty($"Yahoo Finance returned no quote block for {symbol}.");
            }

            var quote = quotes[0];
            var opens = ReadNumericArray(quote, "open");
            var highs = ReadNumericArray(quote, "high");
            var lows = ReadNumericArray(quote, "low");
            var closes = ReadNumericArray(quote, "close");
            var volumes = ReadNumericArray(quote, "volume");

            var count = Math.Min(
                timestamps.GetArrayLength(),
                Math.Min(opens.Length, Math.Min(highs.Length, Math.Min(lows.Length, closes.Length))));

            var bars = new List<OhlcvBar>(count);

            for (var i = 0; i < count; i++)
            {
                if (!TryReadSessionDate(timestamps[i], out var date) || date > tradeDate)
                {
                    continue;
                }

                if (opens[i] is not decimal open ||
                    highs[i] is not decimal high ||
                    lows[i] is not decimal low ||
                    closes[i] is not decimal close ||
                    close <= 0m)
                {
                    continue;
                }

                var volume = volumes.Length > i && volumes[i] is decimal rawVolume && rawVolume > 0m
                    ? (long)decimal.Round(rawVolume, 0, MidpointRounding.AwayFromZero)
                    : 0L;

                bars.Add(roundToTick
                    ? MakeBar(date, open, high, low, close, volume)
                    : new OhlcvBar(date, open, high, low, close, volume));
            }

            // A session that is still trading has an unfinished candle: its high/low/close are a
            // snapshot, not a settled bar. Storing it would let an intraday print decide the 50D
            // trend, so it is dropped and the run uses the last completed session.
            if (sessionInProgress &&
                liveDate is DateOnly runningDate &&
                bars.Count > 0 &&
                bars[^1].Date == runningDate)
            {
                bars.RemoveAt(bars.Count - 1);
            }

            if (dropZeroVolume)
            {
                bars = DropZeroVolumeEchoes(bars);
            }

            return bars.Count == 0
                ? ChartFetch.Empty(
                    $"Yahoo Finance returned no usable daily bars for {symbol} through {tradeDate:yyyy-MM-dd}.")
                : new ChartFetch(bars, SymbolUnavailable: false, UnavailableReason: null, dividends, livePrice, liveDate);
        }
    }

    /// <summary>
    /// Drops placeholder candles: a bar the feed prints with no volume that only repeats the
    /// previous close is a fill-in row for a session with no trades, not an observed price. Such
    /// rows would otherwise enter the moving averages as flat, traded sessions.
    /// </summary>
    private static List<OhlcvBar> DropZeroVolumeEchoes(List<OhlcvBar> bars)
    {
        var kept = new List<OhlcvBar>(bars.Count);

        foreach (var bar in bars)
        {
            var echoesPrevious = kept.Count > 0 &&
                                 bar.Volume == 0L &&
                                 bar.Open == kept[^1].Close &&
                                 bar.High == kept[^1].Close &&
                                 bar.Low == kept[^1].Close &&
                                 bar.Close == kept[^1].Close;

            if (!echoesPrevious)
            {
                kept.Add(bar);
            }
        }

        return kept;
    }

    private static decimal? ReadMetaPrice(JsonElement? meta)
    {
        if (meta is not JsonElement element ||
            !element.TryGetProperty("regularMarketPrice", out var price) ||
            price.ValueKind != JsonValueKind.Number ||
            !price.TryGetDecimal(out var value) ||
            value <= 0m)
        {
            return null;
        }

        return value;
    }

    /// <summary>
    /// The Manila date of the live quote and whether its regular session is still running. A
    /// payload without <c>meta</c> (a test fixture, a trimmed response) reports neither, and the
    /// caller keeps every finished bar.
    /// </summary>
    private static (DateOnly? LiveDate, bool SessionInProgress) ReadSessionProgress(JsonElement? meta)
    {
        if (meta is not JsonElement element ||
            !element.TryGetProperty("regularMarketTime", out var timeElement) ||
            timeElement.ValueKind != JsonValueKind.Number ||
            !timeElement.TryGetInt64(out var marketTime) ||
            !TryReadManilaDate(marketTime, out var liveDate))
        {
            return (null, false);
        }

        var inProgress = false;

        if (element.TryGetProperty("currentTradingPeriod", out var period) &&
            period.ValueKind == JsonValueKind.Object &&
            period.TryGetProperty("regular", out var regular) &&
            regular.ValueKind == JsonValueKind.Object &&
            regular.TryGetProperty("end", out var endElement) &&
            endElement.ValueKind == JsonValueKind.Number &&
            endElement.TryGetInt64(out var endSeconds) &&
            endSeconds > 0)
        {
            inProgress = marketTime < endSeconds;
        }

        return (liveDate, inProgress);
    }

    private static decimal?[] ReadNumericArray(JsonElement container, string propertyName)
    {
        if (!container.TryGetProperty(propertyName, out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<decimal?>();
        }

        var values = new decimal?[array.GetArrayLength()];

        for (var i = 0; i < values.Length; i++)
        {
            var element = array[i];
            if (element.ValueKind == JsonValueKind.Number && element.TryGetDecimal(out var value))
            {
                values[i] = value;
            }
        }

        return values;
    }

    /// <summary>
    /// Reads <c>chart.result[0].events.dividends</c> (Yahoo's <c>events=div</c> payload) into
    /// ticker-history dividend events. Announced future ex-dates are dropped: a dividend that
    /// has not gone ex yet is not part of a trailing-twelve-month yield.
    /// </summary>
    private static IReadOnlyList<StockDividendEvent> ReadDividends(JsonElement node, DateOnly tradeDate)
    {
        if (!node.TryGetProperty("events", out var events) ||
            events.ValueKind != JsonValueKind.Object ||
            !events.TryGetProperty("dividends", out var dividends) ||
            dividends.ValueKind != JsonValueKind.Object)
        {
            return Array.Empty<StockDividendEvent>();
        }

        var result = new List<StockDividendEvent>();

        foreach (var property in dividends.EnumerateObject())
        {
            var entry = property.Value;
            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (!entry.TryGetProperty("amount", out var amountElement) ||
                amountElement.ValueKind != JsonValueKind.Number ||
                !amountElement.TryGetDecimal(out var amount) ||
                amount <= 0m)
            {
                continue;
            }

            if (!entry.TryGetProperty("date", out var dateElement) ||
                dateElement.ValueKind != JsonValueKind.Number ||
                !dateElement.TryGetInt64(out var seconds) ||
                !TryReadManilaDate(seconds, out var exDate))
            {
                continue;
            }

            if (exDate > tradeDate)
            {
                continue;
            }

            result.Add(new StockDividendEvent(
                exDate,
                decimal.Round(amount, 4, MidpointRounding.AwayFromZero)));
        }

        return result
            .GroupBy(dividend => dividend.ExDate)
            .Select(group => group.OrderByDescending(dividend => dividend.AmountPerShare).First())
            .OrderBy(dividend => dividend.ExDate)
            .ToList();
    }

    private static bool TryReadSessionDate(JsonElement element, out DateOnly date)
    {
        date = default;

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt64(out var seconds))
        {
            return false;
        }

        return TryReadManilaDate(seconds, out date);
    }

    private static bool TryReadManilaDate(long seconds, out DateOnly date)
    {
        var manila = TimeZoneInfo.ConvertTime(
            DateTimeOffset.FromUnixTimeSeconds(seconds),
            ManilaTimeZone.Instance);

        date = DateOnly.FromDateTime(manila.DateTime);
        return true;
    }

    /// <summary>
    /// Rounds OHLC onto the PSE tick grid and re-establishes high/low containment so a
    /// persisted candle can never print an unorderable price.
    /// </summary>
    private static OhlcvBar MakeBar(DateOnly date, decimal open, decimal high, decimal low, decimal close, long volume)
    {
        var roundedClose = PseBoardLotService.RoundToValidTick(close);
        var roundedOpen = PseBoardLotService.RoundToValidTick(open);

        if (roundedOpen <= 0m)
        {
            roundedOpen = roundedClose;
        }

        var roundedHigh = PseBoardLotService.RoundToValidTick(Math.Max(high, Math.Max(open, close)));
        var roundedLow = PseBoardLotService.RoundToValidTick(Math.Min(low, Math.Min(open, close)));

        roundedHigh = Math.Max(roundedHigh, Math.Max(roundedOpen, roundedClose));
        roundedLow = Math.Min(roundedLow, Math.Min(roundedOpen, roundedClose));

        if (roundedLow <= 0m)
        {
            roundedLow = Math.Min(roundedOpen, roundedClose);
        }

        return new OhlcvBar(date, roundedOpen, roundedHigh, roundedLow, roundedClose, volume);
    }

    private static string DescribeError(JsonElement error)
    {
        var code = error.TryGetProperty("code", out var codeElement) ? codeElement.GetString() : null;
        var description = error.TryGetProperty("description", out var descriptionElement)
            ? descriptionElement.GetString()
            : null;

        return string.Join(": ", new[] { code, description }.Where(part => !string.IsNullOrWhiteSpace(part)));
    }

    /// <summary>
    /// Snapshot of one chart request: either usable bars, or the reason the symbol has
    /// no usable series (so equities can be skipped while macro failures stay fatal).
    /// <para>
    /// <see cref="LivePrice"/> and <see cref="LiveDate"/> come from the payload's <c>meta</c>
    /// block and describe the latest quote, which can exist even when the series carries no
    /// history at all (Yahoo currently answers <c>PSEI.PS</c> that way).
    /// </para>
    /// </summary>
    private sealed record ChartFetch(
        IReadOnlyList<OhlcvBar> Bars,
        bool SymbolUnavailable,
        string? UnavailableReason,
        IReadOnlyList<StockDividendEvent> Dividends,
        decimal? LivePrice = null,
        DateOnly? LiveDate = null)
    {
        public static ChartFetch Missing(string reason) =>
            new(Array.Empty<OhlcvBar>(), true, reason, Array.Empty<StockDividendEvent>());

        public static ChartFetch Empty(string reason) =>
            new(Array.Empty<OhlcvBar>(), false, reason, Array.Empty<StockDividendEvent>());
    }
}
