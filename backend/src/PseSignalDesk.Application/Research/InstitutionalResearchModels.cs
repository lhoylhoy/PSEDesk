using PseSignalDesk.Domain.Enums;

namespace PseSignalDesk.Application.Research;

/// <summary>
/// Raw parsed corporate profile and share-structure fields from PSE Edge
/// <c>companyPage/stockData.do</c>.
/// </summary>
public sealed record RawEdgeStockData(
    decimal? MarketCapPhp,
    long? OutstandingShares,
    decimal? FreeFloatPct,
    decimal? ForeignOwnershipLimitPct);

/// <summary>
/// Raw parsed financial-statement figures from PSE Edge
/// <c>companyPage/financial_reports_view.do</c>. Values remain in their stated
/// <see cref="ReportingCurrency"/> and <see cref="ReportingUnitScale"/> until normalized by
/// <see cref="Services.FundamentalValuationCalculator"/>.
/// </summary>
public sealed record RawEdgeFinancialReport(
    string ReportingCurrency,
    decimal ReportingUnitScale,
    DateOnly? AnnualPeriodEnd,
    DateOnly? QuarterlyPeriodEnd,
    decimal? AnnualRevenue,
    decimal? PriorAnnualRevenue,
    decimal? AnnualNetIncomeParent,
    decimal? PriorAnnualNetIncomeParent,
    decimal? AnnualEpsBasic,
    decimal? AnnualEpsDiluted,
    decimal? QuarterlyRevenue3m,
    decimal? PriorQuarterlyRevenue3m,
    decimal? YtdRevenue,
    decimal? PriorYtdRevenue,
    decimal? QuarterlyNetIncomeParent3m,
    decimal? PriorQuarterlyNetIncomeParent3m,
    decimal? YtdNetIncomeParent,
    decimal? PriorYtdNetIncomeParent,
    decimal? YtdEpsBasic,
    decimal? PriorYtdEpsBasic,
    decimal? YtdEpsDiluted,
    decimal? PriorYtdEpsDiluted,
    decimal? TotalAssets,
    decimal? TotalLiabilities,
    decimal? StockholdersEquityParent,
    decimal? BookValuePerShare);

/// <summary>
/// Exchange-reported corporate fundamentals, share structure and point-in-time valuation
/// multiples surfaced in the prompt, signal items and on-demand research.
/// </summary>
public sealed record StockFundamentalsDto(
    DateOnly AsOfDate,
    decimal? MarketCapPhp,
    long? OutstandingShares,
    decimal? FreeFloatPct,
    decimal? ForeignOwnershipLimitPct,
    string ReportingCurrency,
    DateOnly? AnnualPeriodEnd,
    DateOnly? QuarterlyPeriodEnd,
    decimal? TtmEpsPhp,
    decimal? BookValuePerSharePhp,
    decimal? PeRatio,
    decimal? PbRatio,
    decimal? RoePct,
    decimal? NetMarginPct,
    decimal? LiabilitiesToEquity,
    decimal? RevenueGrowthYoYPct,
    decimal? NetIncomeGrowthYoYPct);

/// <summary>
/// One parsed PSE Edge Form 13-1 insider transaction (common shares only).
/// </summary>
public sealed record InsiderTransactionDto(
    DateOnly AnnouncedDate,
    DateOnly? TransactionDate,
    string InsiderName,
    string InsiderRole,
    string Direction,
    long Shares,
    decimal? PricePerSharePhp,
    decimal? TotalValuePhp,
    string OwnershipForm);

/// <summary>
/// 30-day and 90-day point-in-time summary of Form 13-1 director/officer shareholdings changes.
/// </summary>
public sealed record InsiderActivitySummaryDto(
    decimal NetBuyPhp30d,
    decimal NetBuyPhp90d,
    int BuyCount30d,
    int SellCount30d,
    int DistinctBuyers30d,
    int DistinctSellers30d,
    /// <summary><c>NET_BUYING</c>, <c>NET_SELLING</c>, <c>MIXED</c> or <c>NONE</c>.</summary>
    string Signal,
    IReadOnlyList<InsiderTransactionDto> RecentTransactions);

/// <summary>
/// Multi-session foreign-flow accumulation/distribution read derived from stored DQR prints.
/// Null when no session in the trailing 20-day window carried an official DQR print.
/// </summary>
public sealed record ForeignFlowStreakDto(
    decimal? TodayPhp,
    decimal Cumulative5dPhp,
    decimal Cumulative20dPhp,
    /// <summary>Positive for consecutive net-buy sessions, negative for consecutive net-sell sessions.</summary>
    int ConsecutiveDays,
    int SessionsReported20d,
    decimal? FlowPctOfTurnover20d);

/// <summary>
/// Scheduled PH or global macro/rebalance catalyst tracked for event-risk visibility.
/// </summary>
public sealed record MacroCalendarEventDto(
    int Id,
    DateOnly EventDate,
    string Category,
    string Title,
    string Impact,
    int DaysUntil,
    string Notes,
    string Source);

/// <summary>
/// Operator request to add a custom macro or corporate-calendar event.
/// </summary>
public sealed record CreateMacroCalendarEventRequest(
    DateOnly EventDate,
    MacroEventCategory Category,
    string Title,
    string Impact = "HIGH",
    string? Notes = null);

/// <summary>
/// Outcome of deleting a macro calendar event.
/// </summary>
public enum MacroEventDeleteResult
{
    Deleted,
    NotFound,
    BuiltinProtected
}

/// <summary>
/// Point-in-time Ticker Research Vault entry attached to a PSE stock.
/// </summary>
public sealed record TickerResearchNoteDto(
    int Id,
    string Ticker,
    DateOnly AsOfDate,
    string Category,
    string Conviction,
    string Title,
    string Body,
    string? KpiSummary,
    string? SourceAttribution,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

/// <summary>
/// Operator request to record a point-in-time primary research / channel-check note.
/// </summary>
public sealed record CreateTickerResearchNoteRequest(
    string Ticker,
    DateOnly AsOfDate,
    ResearchNoteCategory Category,
    ResearchNoteConviction Conviction,
    string Title,
    string Body,
    string? KpiSummary = null,
    string? SourceAttribution = null,
    bool ConfirmNoMnpi = false);

/// <summary>
/// Operator request to update an existing Ticker Research Vault note.
/// </summary>
public sealed record UpdateTickerResearchNoteRequest(
    DateOnly AsOfDate,
    ResearchNoteCategory Category,
    ResearchNoteConviction Conviction,
    string Title,
    string Body,
    string? KpiSummary = null,
    string? SourceAttribution = null);

/// <summary>
/// Point-in-time roll-up of vault research notes surfaced in prompts, signals and research sheets.
/// </summary>
public sealed record TickerResearchNoteSummaryDto(
    int TotalNotes,
    int BullishCount,
    int BearishCount,
    int NeutralCount,
    IReadOnlyList<TickerResearchNoteDto> RecentNotes);

/// <summary>
/// Peer-relative valuation comparison of a candidate against its own PSE sector medians
/// (positive P/E and P/B only), surfaced in the ranking prompt.
/// </summary>
public sealed record PeerValuationContextDto(
    decimal? SectorMedianPeRatio,
    decimal? SectorMedianPbRatio,
    decimal? SectorMedianRoePct,
    decimal? PeVsSectorMedianPct,
    decimal? PbVsSectorMedianPct,
    string RelativeValuationTag);

/// <summary>
/// Compact plain-text excerpt parsed from a material PSE Edge filing body
/// (<c>openDiscViewer.do</c> -> <c>downloadHtml.do</c>) for top-screened candidates.
/// </summary>
public sealed record DisclosureExcerptDto(
    DateOnly Date,
    string Category,
    string Headline,
    string Excerpt);

/// <summary>
/// Open paper-portfolio holding summary surfaced to the ranking LLM so sector saturation
/// and existing exposure are respected when ranking today's candidates.
/// </summary>
public sealed record PromptOpenPositionDto(
    string Ticker,
    string Sector,
    decimal WeightPct,
    decimal UnrealizedR,
    int PyramidCount);

/// <summary>
/// Per-sector exposure and cap utilization across open paper-portfolio holdings.
/// </summary>
public sealed record PromptSectorExposureDto(
    string Sector,
    decimal ExposurePct,
    decimal MaxSectorExposurePct,
    int PositionCount,
    int MaxPositionsPerSector);

/// <summary>
/// Per-conglomerate corporate-group exposure and cap utilization across open paper-portfolio holdings.
/// </summary>
public sealed record PromptGroupExposureDto(
    string Group,
    decimal ExposurePct,
    decimal MaxGroupExposurePct,
    int PositionCount,
    int MaxPositionsPerGroup);

/// <summary>
/// Point-in-time live paper-book exposure, portfolio heat, and drawdown posture shown to
/// the ranking LLM.
/// </summary>
public sealed record PromptBookContextDto(
    decimal EquityPhp,
    decimal CashPct,
    decimal OpenHeatPct,
    decimal MaxPortfolioHeatPct,
    decimal DrawdownPct,
    string DrawdownPosture,
    string LiveDriftStatus,
    IReadOnlyList<PromptOpenPositionDto> OpenPositions,
    IReadOnlyList<PromptSectorExposureDto> SectorExposures,
    IReadOnlyList<PromptGroupExposureDto>? GroupExposures = null,
    decimal EventRiskMultiplier = 1m,
    string? EventRiskSummary = null,
    /// <summary>
    /// Highest measured return correlation between two open holdings, when the book has enough
    /// stored history to know it. A high figure means the book is already one bet, so the ranker
    /// must not answer it with another name that moves the same way.
    /// </summary>
    decimal? BookMaxPairCorrelation = null,
    string? BookCorrelationPair = null);
