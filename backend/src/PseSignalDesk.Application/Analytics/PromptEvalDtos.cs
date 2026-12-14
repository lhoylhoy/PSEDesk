namespace PseSignalDesk.Application.Analytics;

/// <summary>
/// Aggregate grading summary for one selection cohort (either the LLM picks or the
/// deterministic Quant baseline) across all evaluated historical sessions.
/// </summary>
public sealed record PromptEvalCohortSummaryDto(
    int TotalPicks,
    int FilledPicks,
    int UnfilledPicks,
    decimal FillRate,
    decimal WinRate,
    decimal MeanRealizedNetR,
    decimal ProfitFactor,
    decimal BrierScore,
    int Top3Resolved,
    decimal Top3WinRate,
    decimal Top3MeanRealizedNetR);

/// <summary>
/// Per-session breakdown from a historical LLM-vs-Quant evaluation run.
/// </summary>
/// <param name="VetoPickCount">
/// How many names the veto arm held that session — the screen's ranking restricted to the names the
/// model also endorsed. It is capped at ten and empty when the model endorsed nothing.
/// </param>
/// <param name="VetoedCount">
/// How many of the screen's own top-ten names the model struck off that session. The vetoed cohort
/// is graded on the same ladder as a pick, so the question "was the model right to refuse it?" has
/// an answer instead of an opinion.
/// </param>
public sealed record PromptEvalSessionDto(
    DateOnly TradeDate,
    string Regime,
    int CandidateCount,
    int LlmPickCount,
    int QuantPickCount,
    decimal? SpearmanRho,
    decimal LlmMeanRealizedNetR,
    decimal QuantMeanRealizedNetR,
    int LatencyMs,
    int? PromptTokens,
    int? CompletionTokens,
    int VetoPickCount = 0,
    int VetoedCount = 0);

/// <summary>
/// What the model did to the screen's own top ten, graded. The veto arm holds only names both
/// filters endorse, so these figures answer the one question the two-cohort benchmark cannot:
/// when the model refused a name the screen selected, was the tape on the model's side?
/// </summary>
/// <param name="VetoedCount">Ticker-sessions the model struck off the screen's top ten.</param>
/// <param name="VetoedResolvedCount">Of those, how many the forward tape actually graded.</param>
/// <param name="VetoedWinRate">
/// Share of the graded vetoed names that made money after fees. Low is good for a veto. Null when
/// nothing resolved — unreported is not zero.
/// </param>
/// <param name="VetoedMeanRealizedNetR">Mean realized net R of the graded vetoed names.</param>
/// <param name="VetoPrecisionPct">
/// Share of the graded vetoed names that lost money after fees. This is the veto's precision: the
/// share of its refusals that were right. Null when nothing resolved.
/// </param>
public sealed record PromptEvalVetoDiagnosticsDto(
    int VetoedCount,
    int VetoedResolvedCount,
    decimal? VetoedWinRate,
    decimal? VetoedMeanRealizedNetR,
    decimal? VetoPrecisionPct);

/// <summary>
/// Walk-forward comparison of the LLM ranker against the deterministic Quant Top-10 baseline
/// over real historical sessions, using strictly causal prefixes and real forward OHLC bars.
/// </summary>
/// <remarks>
/// <see cref="VetoSummary"/> is the third arm: the screen's ranking with only the names the model
/// endorsed. It is deliberately not a re-rank — the model can remove a name or leave it, and the
/// quant order decides the rest — so it isolates the model's exclusion judgement from its ranking
/// judgement. Both new fields default to null so a payload stored before the veto arm existed still
/// deserializes as "not measured" rather than as a zero.
/// </remarks>
public sealed record PromptEvalResultDto(
    string Horizon,
    string Engine,
    string Model,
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
