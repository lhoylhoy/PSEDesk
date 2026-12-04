namespace PseSignalDesk.Application.Outcomes;

/// <summary>
/// The screening funnel, published: what the desk did with every name it evaluated, and how those
/// names actually resolved when graded in R with the same ladder a pick is graded with.
/// </summary>
/// <remarks>
/// This is a control group, not a track record. A funnel row is never a bet — nothing here feeds
/// the scorecard's KPIs, the Brier score, the calibration offset, the verdict counts or
/// <c>DESK_TRACK_RECORD</c>. It exists so a filter can be argued with evidence: the PHP 5M floor,
/// the hard-trap screen, the 25-name cap and the model's own ranking are only defensible if the
/// names they refused are measured too.
/// </remarks>
public sealed record SignalFunnelAuditDto(
    string Horizon,
    int RunCount,
    int TotalEvaluated,
    int TotalWithReferencePlan,
    int TotalGraded,
    int TotalOpen,
    FunnelCohortMetricsDto PickedCohort,
    FunnelCohortMetricsDto CandidateNotPickedCohort,
    FunnelCohortMetricsDto ExcludedCohort,
    IReadOnlyList<FunnelDispositionSummaryDto> ByDisposition,
    IReadOnlyList<LiquidityBucketAuditDto> LiquidityFloorSensitivity,
    IReadOnlyList<FunnelHighlightDto> BiggestAvoidedLosses,
    IReadOnlyList<FunnelHighlightDto> BiggestMissedWinners);

/// <summary>
/// One cohort of the funnel measured in R. <see cref="UnfilledCount"/> is reported separately
/// because a limit that never traded is neither a win nor a loss and carries no realized R.
/// </summary>
public sealed record FunnelCohortMetricsDto(
    int EvaluatedCount,
    int GradedCount,
    int UnfilledCount,
    decimal WinRate,
    decimal AverageRealizedNetR,
    decimal TotalRealizedNetR);

/// <summary>
/// One <c>ScreenDisposition</c> summarized: how many names it held, how many carried a gradable
/// plan, how they resolved, and the reasons that most often put a name there.
/// </summary>
public sealed record FunnelDispositionSummaryDto(
    string Disposition,
    int EvaluatedCount,
    int WithPlanCount,
    int GradedCount,
    int OpenCount,
    int UnfilledCount,
    decimal WinRate,
    decimal AverageRealizedNetR,
    decimal TotalRealizedNetR,
    decimal AvgPreScore,
    IReadOnlyList<string> TopReasons);

/// <summary>
/// The names whose turnover sat in one band of the liquidity floor. If the band just below PHP 5M
/// resolves as well as the band above it, the floor is costing the desk opportunities; if it
/// resolves worse, the floor is earning its keep.
/// </summary>
public sealed record LiquidityBucketAuditDto(
    string BucketLabel,
    int EvaluatedCount,
    int GradedCount,
    decimal WinRate,
    decimal AverageRealizedNetR);

/// <summary>One refused name, with the reference plan's own graded outcome.</summary>
public sealed record FunnelHighlightDto(
    string Ticker,
    DateOnly RunDate,
    string Disposition,
    string Reason,
    int QuantPreScore,
    int? QuantRank,
    decimal? RealizedNetR,
    string OutcomeStatus,
    string OutcomeCause);
