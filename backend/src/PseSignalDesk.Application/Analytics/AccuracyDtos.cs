using PseSignalDesk.Application.Outcomes;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Application.Analytics;

/// <summary>
/// Contract for <c>GET /api/signals/accuracy</c>: one cross-horizon accuracy report that answers
/// "is this desk actually any good?" from the stored ledger only.
/// </summary>
/// <remarks>
/// Three evidence streams are kept apart on purpose. The live scorecard grades what the desk
/// bought; the screening funnel grades what it refused; the persisted LLM-versus-Quant benchmark
/// grades the model against the deterministic screen on historical sessions. A readiness gate may
/// only pass on evidence that exists — a missing measurement is <c>PENDING</c>, never a silent pass
/// and never a fabricated zero.
/// </remarks>
/// <param name="OverallVerdict">PROVEN, UNPROVEN or FAILING across all four books.</param>
public sealed record AccuracyReportDto(
    DateOnly AsOfDate,
    DateTime GeneratedAtUtc,
    string OverallVerdict,
    IReadOnlyList<HorizonAccuracyRowDto> Horizons,
    IReadOnlyList<ReadinessGateDto> OverallGates,
    MarketDirectionAccuracyDto MarketDirection);

/// <summary>
/// One book's half of the report: the live ledger, the endorsed-only record, the funnel lift, the
/// five-year holdout and the latest persisted LLM-versus-Quant benchmark, plus its five readiness
/// gates and the verdict they add up to.
/// </summary>
/// <param name="ForecastedCount">Resolved picks that carried a stored probability forecast.</param>
/// <param name="ExpectedCalibrationErrorPct">
/// Sample-weighted calibration error over the book's graded forecasts, in points.
/// </param>
/// <param name="Endorsed">TRADE + SMALL_SIZE only. Null until at least one endorsed pick resolves.</param>
/// <param name="Verdict">PROVEN when every gate passes, FAILING when any gate fails, else UNPROVEN.</param>
public sealed record HorizonAccuracyRowDto(
    string Horizon,
    int TotalPicks,
    int ResolvedCount,
    int OpenCount,
    decimal WinRate,
    decimal ExpectancyR,
    decimal ProfitFactor,
    int ForecastedCount,
    decimal BrierScore,
    decimal ExpectedCalibrationErrorPct,
    ActionableRecordDto? Endorsed,
    FunnelLiftDto FunnelLift,
    HoldoutAccuracyDto Holdout,
    PromptEvalHistoryItemDto? LatestLlmEval,
    IReadOnlyList<ReadinessGateDto> Gates,
    string Verdict);


/// <summary>
/// What the screen's own filter bought versus what it refused: picked minus the names the model
/// passed on, and picked minus the names the screen excluded. A positive lift is the argument that
/// the funnel adds value; a negative one is the argument that it is costing the desk money.
/// </summary>
public sealed record FunnelLiftDto(
    FunnelCohortMetricsDto Picked,
    FunnelCohortMetricsDto ModelSkipped,
    FunnelCohortMetricsDto ScreenExcluded,
    decimal WinRateLiftVsModelSkippedPct,
    decimal AverageRealizedRLiftVsModelSkipped,
    decimal WinRateLiftVsScreenExcludedPct,
    decimal AverageRealizedRLiftVsScreenExcluded);

/// <summary>
/// The promoted (or rejected) five-year holdout model for one book. An inactive row is not an
/// error — it is a decision the prior is still in charge — but it cannot satisfy the holdout gate.
/// </summary>
/// <param name="Status">UNTRAINED, LEARNED or PRIOR_FALLBACK.</param>
public sealed record HoldoutAccuracyDto(
    bool HasModel,
    bool IsActive,
    string Status,
    DateTime? TrainedAtUtc,
    DateOnly? TrainEndDate,
    int TrainSampleCount,
    int ValidationSampleCount,
    decimal? BaselineBrierScore,
    decimal? TrainedBrierScore,
    decimal? ValidationExpectancyR);

/// <summary>
/// One readiness gate. <see cref="Status"/> is PASS, FAIL or PENDING; <see cref="Detail"/> names the
/// figures that decided it, so a reader can argue with the number instead of trusting the badge.
/// </summary>
/// <param name="Gate">SAMPLE_SIZE, POSITIVE_EXPECTANCY, CALIBRATION_HONEST, LLM_BEATS_QUANT or HOLDOUT_EDGE.</param>
/// <param name="Status">PASS, FAIL or PENDING.</param>
public sealed record ReadinessGateDto(
    string Gate,
    string Status,
    string Detail);

/// <summary>
/// Did the market-direction call actually call the market? Every stored session's call is
/// re-evaluated deterministically and graded against the benchmark return a fixed number of stored
/// sessions later. A session whose benchmark return is unreported stays unresolved rather than being
/// graded against a fabricated level.
/// </summary>
/// <param name="ForwardWindowSessions">How many stored sessions ahead the forward return is measured.</param>
/// <param name="ResolvedCalls">Calls that had a forward return to be graded against.</param>
/// <param name="CorrectCalls">Correct calls among the directional (non-neutral) calls.</param>
/// <param name="MeasurementStatus">
/// MEASURED when at least one directional call has been graded, UNMEASURABLE when none can be — the
/// tape is too short or the benchmark feed is dark. <c>AccuracyPct</c> is 0 in both cases, so the
/// status is what stops an unmeasured desk from reading as a score of zero.
/// </param>
/// <param name="MeasurementNote">
/// The plain reason behind <see cref="MeasurementStatus"/>, e.g. how many stored sessions carry a
/// benchmark return and how many are still inside the forward window.
/// </param>
public sealed record MarketDirectionAccuracyDto(
    int ForwardWindowSessions,
    int TotalSnapshots,
    int ResolvedCalls,
    int CorrectCalls,
    decimal AccuracyPct,
    IReadOnlyList<MarketDirectionCallBucketDto> Calls,
    string MeasurementStatus = MarketDirectionMeasurementStatus.Unmeasurable,
    string MeasurementNote = "",
    int SessionsWithBenchmarkReturn = 0);

/// <summary>
/// One market-call bucket. <c>BE_SELECTIVE</c> is deliberately neutral: it is a "do less" call, not
/// a directional bet, so it reports what the tape did instead of pretending to be right or wrong.
/// </summary>
public sealed record MarketDirectionCallBucketDto(
    string Call,
    int Calls,
    int ResolvedCalls,
    int CorrectCalls,
    decimal AccuracyPct,
    decimal AverageForwardReturnPct,
    decimal PositiveForwardReturnPct,
    bool IsNeutral);

/// <summary>
/// One persisted LLM-versus-Quant benchmark, re-read from history. The flat cohort summaries are
/// the queryable answer; <see cref="Sessions"/> is the per-session breakdown that was stored with
/// them, so a run can be audited session by session after the fact.
/// </summary>
/// <param name="VetoSummary">
/// The third arm — the screen's ranking restricted to the names the model also endorsed — or null
/// when the run predates the veto arm. A missing measurement stays null; it never reads as an empty
/// book.
/// </param>
/// <param name="VetoDiagnostics">
/// How the model's refusals graded, or null when the run predates the veto arm. A run that struck
/// off nothing reports zero vetoes with null outcome rates rather than a zero that reads like a
/// failure.
/// </param>
public sealed record PromptEvalHistoryItemDto(
    int Id,
    DateTime EvaluatedAtUtc,
    string Horizon,
    string Engine,
    string Model,
    int LookbackDays,
    int SessionsRequested,
    int SessionsEvaluated,
    PromptEvalCohortSummaryDto LlmSummary,
    PromptEvalCohortSummaryDto QuantBaselineSummary,
    decimal? MeanSpearmanRho,
    decimal DeltaWinRatePct,
    decimal DeltaMeanRealizedNetR,
    decimal DeltaBrierScore,
    int TotalPromptTokens,
    int TotalCompletionTokens,
    int TotalLatencyMs,
    IReadOnlyList<PromptEvalSessionDto> Sessions,
    PromptEvalCohortSummaryDto? VetoSummary = null,
    PromptEvalVetoDiagnosticsDto? VetoDiagnostics = null);

/// <summary>The gate names, spelled once so the API and the terminal cannot drift.</summary>
public static class AccuracyGateNames
{
    public const string SampleSize = "SAMPLE_SIZE";
    public const string PositiveExpectancy = "POSITIVE_EXPECTANCY";
    public const string CalibrationHonest = "CALIBRATION_HONEST";
    public const string LlmBeatsQuant = "LLM_BEATS_QUANT";
    public const string HoldoutEdge = "HOLDOUT_EDGE";
}

/// <summary>Gate outcomes. PENDING means the evidence does not exist yet, not that the desk passed.</summary>
public static class AccuracyGateStatuses
{
    public const string Pass = "PASS";
    public const string Fail = "FAIL";
    public const string Pending = "PENDING";
}

/// <summary>The report's verdicts, taken from the strictest reading of the gates.</summary>
public static class AccuracyVerdicts
{
    public const string Proven = "PROVEN";
    public const string Unproven = "UNPROVEN";
    public const string Failing = "FAILING";
}

/// <summary>
/// Whether the market-direction call can be graded at all. Distinct from a score of zero: an
/// unmeasurable tape is missing its benchmark, not wrong about it.
/// </summary>
public static class MarketDirectionMeasurementStatus
{
    public const string Measured = "MEASURED";
    public const string Unmeasurable = "UNMEASURABLE";
}

