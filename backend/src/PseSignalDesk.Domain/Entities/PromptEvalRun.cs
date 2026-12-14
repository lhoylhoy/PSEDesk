using PseSignalDesk.Domain.Enums;

namespace PseSignalDesk.Domain.Entities;

/// <summary>
/// One completed walk-forward LLM-versus-Quant benchmark, persisted so the terminal can show a real
/// history instead of only the answer of the last paid call.
/// </summary>
/// <remarks>
/// The benchmark itself is deterministic once the tape and the model answer are fixed: the LLM is
/// replayed over strictly causal session prefixes and both cohorts are graded on real forward OHLC
/// bars. Storing the scored result — and the full serialized DTO in
/// <see cref="ResultPayloadJson"/> — makes the claim auditable after the fact, because the token and
/// latency telemetry of a paid call is otherwise lost the moment the HTTP response closes.
/// <para>
/// This row is evidence, never an input to live pricing: nothing in the pipeline reads it. It ranks
/// two historical selection strategies side by side; it does not change a plan, a probability or a
/// verdict.
/// </para>
/// </remarks>
public class PromptEvalRun
{
    public int Id { get; set; }

    /// <summary>When the benchmark finished, in UTC.</summary>
    public DateTime EvaluatedAtUtc { get; set; }

    /// <summary>Which book was replayed.</summary>
    public SignalHorizon Horizon { get; set; }

    /// <summary>The engine that produced the LLM cohort, e.g. <c>Ollama Cloud</c>.</summary>
    public string Engine { get; set; } = string.Empty;

    /// <summary>The exact model name that ranked the replayed sessions.</summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>Calendar lookback requested for the tape download.</summary>
    public int LookbackDays { get; set; }

    /// <summary>Sessions the caller asked for.</summary>
    public int SessionsRequested { get; set; }

    /// <summary>Sessions that actually produced eligible liquid candidates and were graded.</summary>
    public int SessionsEvaluated { get; set; }

    // LLM cohort ----------------------------------------------------------------

    public int LlmTotalPicks { get; set; }

    public int LlmFilledPicks { get; set; }

    public int LlmUnfilledPicks { get; set; }

    public decimal LlmFillRate { get; set; }

    public decimal LlmWinRate { get; set; }

    public decimal LlmMeanRealizedNetR { get; set; }

    public decimal LlmProfitFactor { get; set; }

    public decimal LlmBrierScore { get; set; }

    public int LlmTop3Resolved { get; set; }

    public decimal LlmTop3WinRate { get; set; }

    public decimal LlmTop3MeanRealizedNetR { get; set; }

    // Deterministic Quant baseline cohort ---------------------------------------

    public int QuantTotalPicks { get; set; }

    public int QuantFilledPicks { get; set; }

    public int QuantUnfilledPicks { get; set; }

    public decimal QuantFillRate { get; set; }

    public decimal QuantWinRate { get; set; }

    public decimal QuantMeanRealizedNetR { get; set; }

    public decimal QuantProfitFactor { get; set; }

    public decimal QuantBrierScore { get; set; }

    public int QuantTop3Resolved { get; set; }

    public decimal QuantTop3WinRate { get; set; }

    public decimal QuantTop3MeanRealizedNetR { get; set; }

    // Veto arm: the screen's ranking restricted to the model's endorsements ------

    // Every veto column is nullable on purpose. A row written before the veto arm existed reads
    // null — "this run never measured it" — instead of an empty book or a zero win rate, which
    // would be indistinguishable from a real result.

    public int? VetoTotalPicks { get; set; }

    public int? VetoFilledPicks { get; set; }

    public int? VetoUnfilledPicks { get; set; }

    public decimal? VetoFillRate { get; set; }

    public decimal? VetoWinRate { get; set; }

    public decimal? VetoMeanRealizedNetR { get; set; }

    public decimal? VetoProfitFactor { get; set; }

    public decimal? VetoBrierScore { get; set; }

    public int? VetoTop3Resolved { get; set; }

    public decimal? VetoTop3WinRate { get; set; }

    public decimal? VetoTop3MeanRealizedNetR { get; set; }

    // What the model refused, graded. VetoedCount is the "was it measured at all" marker: null on
    // pre-veto rows, zero on a run where the model endorsed the whole book.
    public int? VetoedCount { get; set; }

    public int? VetoedResolvedCount { get; set; }

    public decimal? VetoedWinRate { get; set; }

    public decimal? VetoedMeanRealizedNetR { get; set; }

    public decimal? VetoPrecisionPct { get; set; }

    // Model-versus-screen read --------------------------------------------------

    /// <summary>
    /// Mean rank correlation between the model's order and the quant table it was handed. Null when
    /// fewer than three picks per session carried a quant rank, so no coefficient was measurable.
    /// </summary>
    public decimal? MeanSpearmanRho { get; set; }

    /// <summary>LLM win rate minus the Quant baseline's, in percentage points.</summary>
    public decimal DeltaWinRatePct { get; set; }

    /// <summary>LLM mean realized R minus the Quant baseline's, in R.</summary>
    public decimal DeltaMeanRealizedNetR { get; set; }

    /// <summary>LLM Brier score minus the Quant baseline's. Negative means the LLM forecast better.</summary>
    public decimal DeltaBrierScore { get; set; }

    // Cost telemetry ------------------------------------------------------------

    public int TotalPromptTokens { get; set; }

    public int TotalCompletionTokens { get; set; }

    public int TotalLatencyMs { get; set; }

    /// <summary>
    /// The full serialized <c>PromptEvalResultDto</c>, per-session breakdown included. The flat
    /// columns above are the queryable summary; this payload is the audit trail, so a run can be
    /// re-read exactly as it was scored even after the DTO gains a field.
    /// </summary>
    public string ResultPayloadJson { get; set; } = string.Empty;
}
