using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;

namespace PseSignalDesk.Application.Signals;

/// <summary>
/// One name the screen evaluated and the disposition that decided its fate. Returned by
/// <c>QuantitativeFilterService.Screen</c> so the pipeline can persist the denominator of every
/// run — not just the names that survived.
/// </summary>
/// <param name="Disposition">
/// Where the name left the funnel. <see cref="ScreenDisposition.CANDIDATE"/> means it was handed
/// to the model; the pipeline rewrites it to the model's verdict once the answer is processed.
/// </param>
/// <param name="Reason">The deterministic, plain-words reason for the disposition.</param>
/// <param name="QuantPreScore">The deterministic screen score this name carried on the run date.</param>
/// <param name="QuantRank">1-based position in the candidate table, or null when refused before ranking.</param>
/// <param name="HorizonScore">The horizon-adjusted rank score, when the name was liquid and trap-clean.</param>
public sealed record ScreenDecision(
    string Ticker,
    ScreenDisposition Disposition,
    string Reason,
    int QuantPreScore,
    int? QuantRank,
    decimal? HorizonScore,
    IReadOnlyList<PseTrapFlag> TrapFlags,
    decimal AvgTurnover20dPhp,
    decimal MedianTurnover20dPhp,
    int ActiveTradingDays20d)
{
    /// <summary>True when this name is one of the candidates the model was shown.</summary>
    public bool IsCandidate => QuantRank is not null;
}

/// <summary>
/// The screen's full verdict: the capped, ordered candidate list the model sees plus one decision
/// per evaluated name. <see cref="Candidates"/> is byte-for-byte the list
/// <c>SelectCandidates</c> has always returned.
/// </summary>
public sealed record ScreenResult(
    IReadOnlyList<StockDailyMetric> Candidates,
    IReadOnlyList<ScreenDecision> Decisions);
