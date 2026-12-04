namespace PseSignalDesk.Application.Research;

/// <summary>
/// Optional institutional context (PSE Edge fundamentals, sector peer valuation,
/// Form 13-1 insider activity and DQR foreign-flow streaks) passed into candidate selection
/// and probabilistic edge pricing without altering <c>StockDailyMetric</c>.
/// </summary>
public sealed record FundamentalEdgeContext(
    StockFundamentalsDto? Fundamentals = null,
    PeerValuationContextDto? PeerValuation = null,
    InsiderActivitySummaryDto? Insiders = null,
    ForeignFlowStreakDto? ForeignFlowStreak = null);
