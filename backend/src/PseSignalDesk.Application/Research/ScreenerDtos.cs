using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Application.Research;

/// <summary>
/// Per-sector valuation, profitability, yield, and relative-strength medians for Tier 2 comps.
/// Medians exclude null/non-positive P/E and P/B prints so loss-makers never distort peers.
/// </summary>
public sealed record SectorMedianCompsDto(
    string Sector,
    int StockCount,
    string? SectorQuadrant,
    decimal? MedianPeRatio,
    decimal? MedianPbRatio,
    decimal? MedianRoePct,
    decimal? MedianDividendYieldPct,
    decimal? MedianRs63dPct,
    decimal? MedianAvgTurnover20dPhp);

/// <summary>
/// Cross-sectional row for one PSE equity joining technicals, sector-relative valuation,
/// Form 13-1 insiders, DQR foreign streaks, trap flags, and Ticker Research Vault counts.
/// </summary>
public sealed record ScreenerStockRowDto(
    string Ticker,
    string CompanyName,
    string Sector,
    string? SectorQuadrant,
    decimal ClosePrice,
    decimal ChangePct,
    decimal AvgTurnover20dPhp,
    bool PassesLiquidityFloor,
    int? LatestRank,
    decimal? PeRatio,
    decimal? PbRatio,
    decimal? PeVsSectorMedianPct,
    decimal? PbVsSectorMedianPct,
    /// <summary><c>DISCOUNT</c>, <c>INLINE</c>, <c>PREMIUM</c>, or <c>UNREPORTED</c>.</summary>
    string RelativeValuationTag,
    decimal? RoePct,
    decimal? NetMarginPct,
    decimal? RevenueGrowthYoYPct,
    decimal? NetIncomeGrowthYoYPct,
    decimal? LiabilitiesToEquity,
    decimal? MarketCapPhp,
    decimal? FreeFloatPct,
    decimal? TrailingDividendYieldPct,
    string? ReportingCurrency,
    decimal? RelativeStrength63d,
    string? WeinsteinStage,
    decimal Rsi14,
    decimal? VolatilityContractionRatio,
    decimal? ChaikinMoneyFlow20d,
    decimal? UpDownVolumeRatio20d,
    decimal? Beta252d,
    decimal? MaxDrawdown252dPct,
    decimal? InsiderNetValue30dPhp,
    decimal? InsiderNetValue90dPhp,
    string InsiderSignal,
    decimal? ForeignNet5dPhp,
    decimal? ForeignNet20dPhp,
    int? ForeignConsecutiveDays,
    int ResearchNoteCount,
    string? LatestNoteConviction,
    IReadOnlyList<string> TrapFlags);

/// <summary>
/// Complete Tier 2 interactive Valuation &amp; Factor Comps Screener universe for one stored session.
/// </summary>
public sealed record ScreenerUniverseResponseDto(
    DateOnly? AsOfDate,
    string Horizon,
    string? ForeignFlowSource,
    IReadOnlyList<string> AvailableDates,
    IReadOnlyList<string> Sectors,
    IReadOnlyList<SectorMedianCompsDto> SectorMedians,
    IReadOnlyList<ScreenerStockRowDto> Rows);
