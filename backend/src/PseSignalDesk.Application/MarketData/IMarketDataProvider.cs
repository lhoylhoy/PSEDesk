
using PseSignalDesk.Application.Research;

namespace PseSignalDesk.Application.MarketData;

/// <summary>
/// Supplies a complete trading day (candles, foreign flow, disclosures, PSEi
/// context). Implementations must return a self-contained batch because the
/// database is the only cache used by the pipeline.
/// </summary>
public interface IMarketDataProvider
{
    Task<MarketDataBatch> FetchAsync(DateOnly tradeDate, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetches the same session with an explicit calendar lookback so the walk-forward
    /// backtester can request ~730 days (~500 PSE sessions). Implementations that cannot
    /// widen the window fall back to the configured lookback.
    /// </summary>
    Task<MarketDataBatch> FetchAsync(
        DateOnly tradeDate,
        int? lookbackDaysOverride,
        CancellationToken cancellationToken = default) =>
        FetchAsync(tradeDate, cancellationToken);

    /// <summary>
    /// Drops any cached upstream responses so the next fetch reflects the live tape. A manual
    /// run calls this when the operator asks for fresh numbers; scheduled runs rely on the
    /// provider's short time-to-live instead. Providers that cache nothing keep this no-op.
    /// </summary>
    void InvalidateCache() { }

    /// <summary>
    /// Fetches a single <c>{SYMBOL}.PS</c> chart plus its disclosures on demand, so the
    /// research endpoint can inspect any PSE name — including tickers that are not in the
    /// tracking catalog. Returning null means the symbol has no usable series.
    /// </summary>
    Task<StockMarketData?> FetchSingleStockAsync(
        string symbol,
        DateOnly tradeDate,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"{GetType().Name} does not support single-symbol research fetches.");

    /// <summary>
    /// Whether the symbol is part of the live listed universe, as opposed to a name that is only
    /// reachable through an on-demand research fetch. Providers that discover no universe answer
    /// false, which is the honest "not confirmed" reply for the UI.
    /// </summary>
    bool IsTracked(string symbol) => false;

    /// <summary>
    /// The listed universe (ticker, company name, sector) so the research endpoint can resolve a
    /// familiar company name to its PSE symbol and the UI can offer company-name search. It is
    /// metadata — never a price, size or probability — and it is discovered from the exchange rather
    /// than compiled, so the search box and the traded universe are the same list. Providers that
    /// discover no universe return an empty list and research stays ticker-only.
    /// </summary>
    IReadOnlyList<CatalogStockDto> GetCatalog() => Array.Empty<CatalogStockDto>();

    /// <summary>
    /// The same universe, read on demand. Providers that can reach a live listing source override
    /// this; the default simply republishes <see cref="GetCatalog"/>.
    /// </summary>
    Task<IReadOnlyList<CatalogStockDto>> GetCatalogAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(GetCatalog());

    /// <summary>
    /// The PSEi session series, so single-name research can price relative strength and beta
    /// without refetching the whole market. A provider that cannot serve it returns an empty
    /// series, and the research reports those factors as unreported instead of guessing.
    /// </summary>
    Task<IReadOnlyList<OhlcvBar>> FetchIndexBarsAsync(
        DateOnly tradeDate,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OhlcvBar>>(Array.Empty<OhlcvBar>());

    /// <summary>
    /// Re-reads disclosures for specific companies through the exchange's <b>per-company</b>
    /// listing, so a filing is attributed by the exchange's own company identifier instead of by
    /// matching its headline to a company name.
    /// <para>
    /// This is a second, bounded pass rather than part of <see cref="FetchAsync"/>: the caller
    /// knows which names survived the liquidity screen, and a walk-forward replay that fetches two
    /// years of tape must not pay for a fan-out it does not use. The result is keyed by ticker and
    /// contains only names that actually have filings; a failed lookup leaves that name on the
    /// market-wide scrape. Providers that cannot resolve companies return an empty map.
    /// </para>
    /// </summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<StockDisclosure>>> FetchCompanyDisclosuresAsync(
        IReadOnlyList<string> tickers,
        DateOnly sessionDate,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<StockDisclosure>>>(
            new Dictionary<string, IReadOnlyList<StockDisclosure>>(StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// Best-effort fetch of corporate fundamentals and share structure (<c>stockData.do</c> +
    /// <c>financial_reports_view.do</c>) from PSE Edge for the screened candidates.
    /// </summary>
    Task<IReadOnlyDictionary<string, Domain.Entities.StockFundamentalSnapshot>> FetchCompanyFundamentalsAsync(
        IReadOnlyList<string> tickers,
        DateOnly sessionDate,
        decimal usdPhp,
        IReadOnlyDictionary<string, decimal> closePricesByTicker,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, Domain.Entities.StockFundamentalSnapshot>>(
            new Dictionary<string, Domain.Entities.StockFundamentalSnapshot>(StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// Best-effort fetch of Form 13-1 insider shareholdings transactions for <paramref name="ticker"/>,
    /// skipping any <c>EdgeNo</c> already present in <paramref name="knownEdgeNos"/>.
    /// </summary>
    Task<IReadOnlyList<Domain.Entities.InsiderTransaction>> FetchInsiderTransactionsAsync(
        string ticker,
        IReadOnlyList<StockDisclosure> disclosures,
        DateOnly sessionDate,
        IReadOnlySet<string> knownEdgeNos,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Domain.Entities.InsiderTransaction>>(
            Array.Empty<Domain.Entities.InsiderTransaction>());

    /// <summary>
    /// Best-effort fetch of compact plain-text excerpts from material PSE Edge filing bodies
    /// (<c>openDiscViewer.do</c> -&gt; <c>downloadHtml.do</c>) for top-screened candidates.
    /// </summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<DisclosureExcerptDto>>> FetchDisclosureExcerptsAsync(
        IReadOnlyDictionary<string, IReadOnlyList<StockDisclosure>> disclosuresByTicker,
        DateOnly sessionDate,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<DisclosureExcerptDto>>>(
            new Dictionary<string, IReadOnlyList<DisclosureExcerptDto>>(StringComparer.OrdinalIgnoreCase));
}
