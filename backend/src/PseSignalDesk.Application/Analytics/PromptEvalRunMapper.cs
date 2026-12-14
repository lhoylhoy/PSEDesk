using System.Text.Json;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;

namespace PseSignalDesk.Application.Analytics;

/// <summary>
/// Translates a completed LLM-versus-Quant benchmark between the wire DTO, the stored row and the
/// history contract. Kept in one place so the flat columns the readiness gate reads and the
/// serialized payload the audit trail replays can never be written from different numbers.
/// </summary>
public static class PromptEvalRunMapper
{
    // The Web defaults match the WebApi's serializer, so a payload written today still replays
    // after a future contract change adds a property.
    private static readonly JsonSerializerOptions PayloadOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Projects a finished benchmark into the row the repository appends. The full DTO goes into the
    /// payload column; the flat columns mirror the numbers a gate or a table needs, so history can
    /// be queried without deserializing every run.
    /// </summary>
    public static PromptEvalRun ToEntity(
        PromptEvalResultDto result,
        DateTime evaluatedAtUtc,
        int lookbackDays)
    {
        ArgumentNullException.ThrowIfNull(result);

        var horizon = Enum.TryParse<SignalHorizon>(result.Horizon, ignoreCase: true, out var parsed)
            ? parsed
            : SignalHorizon.WEEK;

        var llm = result.LlmSummary;
        var quant = result.QuantBaselineSummary;

        return new PromptEvalRun
        {
            EvaluatedAtUtc = evaluatedAtUtc,
            Horizon = horizon,
            Engine = result.Engine,
            Model = result.Model,
            LookbackDays = lookbackDays,
            SessionsRequested = result.SessionsRequested,
            SessionsEvaluated = result.SessionsEvaluated,
            LlmTotalPicks = llm.TotalPicks,
            LlmFilledPicks = llm.FilledPicks,
            LlmUnfilledPicks = llm.UnfilledPicks,
            LlmFillRate = llm.FillRate,
            LlmWinRate = llm.WinRate,
            LlmMeanRealizedNetR = llm.MeanRealizedNetR,
            LlmProfitFactor = llm.ProfitFactor,
            LlmBrierScore = llm.BrierScore,
            LlmTop3Resolved = llm.Top3Resolved,
            LlmTop3WinRate = llm.Top3WinRate,
            LlmTop3MeanRealizedNetR = llm.Top3MeanRealizedNetR,
            QuantTotalPicks = quant.TotalPicks,
            QuantFilledPicks = quant.FilledPicks,
            QuantUnfilledPicks = quant.UnfilledPicks,
            QuantFillRate = quant.FillRate,
            QuantWinRate = quant.WinRate,
            QuantMeanRealizedNetR = quant.MeanRealizedNetR,
            QuantProfitFactor = quant.ProfitFactor,
            QuantBrierScore = quant.BrierScore,
            QuantTop3Resolved = quant.Top3Resolved,
            QuantTop3WinRate = quant.Top3WinRate,
            QuantTop3MeanRealizedNetR = quant.Top3MeanRealizedNetR,
            VetoTotalPicks = result.VetoSummary?.TotalPicks,
            VetoFilledPicks = result.VetoSummary?.FilledPicks,
            VetoUnfilledPicks = result.VetoSummary?.UnfilledPicks,
            VetoFillRate = result.VetoSummary?.FillRate,
            VetoWinRate = result.VetoSummary?.WinRate,
            VetoMeanRealizedNetR = result.VetoSummary?.MeanRealizedNetR,
            VetoProfitFactor = result.VetoSummary?.ProfitFactor,
            VetoBrierScore = result.VetoSummary?.BrierScore,
            VetoTop3Resolved = result.VetoSummary?.Top3Resolved,
            VetoTop3WinRate = result.VetoSummary?.Top3WinRate,
            VetoTop3MeanRealizedNetR = result.VetoSummary?.Top3MeanRealizedNetR,
            VetoedCount = result.VetoDiagnostics?.VetoedCount,
            VetoedResolvedCount = result.VetoDiagnostics?.VetoedResolvedCount,
            VetoedWinRate = result.VetoDiagnostics?.VetoedWinRate,
            VetoedMeanRealizedNetR = result.VetoDiagnostics?.VetoedMeanRealizedNetR,
            VetoPrecisionPct = result.VetoDiagnostics?.VetoPrecisionPct,
            MeanSpearmanRho = result.MeanSpearmanRho,
            DeltaWinRatePct = result.DeltaWinRatePct,
            DeltaMeanRealizedNetR = result.DeltaMeanRealizedNetR,
            DeltaBrierScore = result.DeltaBrierScore,
            TotalPromptTokens = result.TotalPromptTokens,
            TotalCompletionTokens = result.TotalCompletionTokens,
            TotalLatencyMs = result.TotalLatencyMs,
            ResultPayloadJson = JsonSerializer.Serialize(result, PayloadOptions)
        };
    }

    /// <summary>
    /// Re-reads a stored row as history. The flat columns are authoritative for every graded figure;
    /// the payload is only replayed for the per-session breakdown, and a payload that cannot be read
    /// degrades to an empty session list instead of breaking the whole report.
    /// </summary>
    public static PromptEvalHistoryItemDto ToHistoryItem(PromptEvalRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return new PromptEvalHistoryItemDto(
            run.Id,
            run.EvaluatedAtUtc,
            run.Horizon.ToString(),
            run.Engine,
            run.Model,
            run.LookbackDays,
            run.SessionsRequested,
            run.SessionsEvaluated,
            new PromptEvalCohortSummaryDto(
                run.LlmTotalPicks,
                run.LlmFilledPicks,
                run.LlmUnfilledPicks,
                run.LlmFillRate,
                run.LlmWinRate,
                run.LlmMeanRealizedNetR,
                run.LlmProfitFactor,
                run.LlmBrierScore,
                run.LlmTop3Resolved,
                run.LlmTop3WinRate,
                run.LlmTop3MeanRealizedNetR),
            new PromptEvalCohortSummaryDto(
                run.QuantTotalPicks,
                run.QuantFilledPicks,
                run.QuantUnfilledPicks,
                run.QuantFillRate,
                run.QuantWinRate,
                run.QuantMeanRealizedNetR,
                run.QuantProfitFactor,
                run.QuantBrierScore,
                run.QuantTop3Resolved,
                run.QuantTop3WinRate,
                run.QuantTop3MeanRealizedNetR),
            run.MeanSpearmanRho,
            run.DeltaWinRatePct,
            run.DeltaMeanRealizedNetR,
            run.DeltaBrierScore,
            run.TotalPromptTokens,
            run.TotalCompletionTokens,
            run.TotalLatencyMs,
            ReadSessions(run.ResultPayloadJson),
            // A pre-veto row must not read as a measured empty book: VetoTotalPicks is only set by a
            // run that actually built the arm, so null means "not measured".
            run.VetoTotalPicks is int vetoTotal
                ? new PromptEvalCohortSummaryDto(
                    vetoTotal,
                    run.VetoFilledPicks ?? 0,
                    run.VetoUnfilledPicks ?? 0,
                    run.VetoFillRate ?? 0m,
                    run.VetoWinRate ?? 0m,
                    run.VetoMeanRealizedNetR ?? 0m,
                    run.VetoProfitFactor ?? 0m,
                    run.VetoBrierScore ?? 0m,
                    run.VetoTop3Resolved ?? 0,
                    run.VetoTop3WinRate ?? 0m,
                    run.VetoTop3MeanRealizedNetR ?? 0m)
                : null,
            run.VetoedCount is int vetoedCount
                ? new PromptEvalVetoDiagnosticsDto(
                    vetoedCount,
                    run.VetoedResolvedCount ?? 0,
                    run.VetoedWinRate,
                    run.VetoedMeanRealizedNetR,
                    run.VetoPrecisionPct)
                : null);
    }

    private static IReadOnlyList<PromptEvalSessionDto> ReadSessions(string payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            return Array.Empty<PromptEvalSessionDto>();
        }

        try
        {
            var payload = JsonSerializer.Deserialize<PromptEvalResultDto>(payloadJson, PayloadOptions);
            return payload?.Sessions ?? Array.Empty<PromptEvalSessionDto>();
        }
        catch (JsonException)
        {
            // A hand-edited or truncated payload must not take the whole accuracy report down.
            return Array.Empty<PromptEvalSessionDto>();
        }
    }
}
