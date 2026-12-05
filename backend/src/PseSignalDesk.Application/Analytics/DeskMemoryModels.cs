namespace PseSignalDesk.Application.Analytics;

/// <summary>One sector's realized record in the desk's own forward ledger.</summary>
public sealed record SectorMemoryDto(
    string Sector,
    int Samples,
    decimal WinRate,
    decimal AverageRealizedNetR);

/// <summary>One resolved stop-out, kept as a post-mortem line for the prompt.</summary>
public sealed record LossPostMortemDto(
    string Ticker,
    DateOnly RunDate,
    decimal EntryPrice,
    decimal StopLoss,
    decimal RealizedNetR,
    int BarsHeld,
    string? Thesis = null,
    string? BearCase = null,
    // The deterministic diagnosis of the loss (gap through the stop, a stop inside its ATR floor,
    // a trap filed after entry, a sector drawdown…). Null on rows graded before it existed.
    string? Cause = null);

/// <summary>One resolved winner, kept as an episodic positive-feedback anchor for the prompt.</summary>
public sealed record WinPostMortemDto(
    string Ticker,
    DateOnly RunDate,
    decimal EntryPrice,
    decimal ExitPrice,
    decimal RealizedNetR,
    int BarsHeld,
    string OutcomeStatus,
    string? Thesis = null);

/// <summary>Compact feedback contrasting picks against candidates the model skipped in the funnel.</summary>
public sealed record FunnelMemoryFeedbackDto(
    int PickedGraded,
    decimal PickedAvgR,
    int SkippedGraded,
    decimal SkippedAvgR,
    IReadOnlyList<string> TopMissedWinners,
    IReadOnlyList<string> TopAvoidedLosses);

/// <summary>
/// The desk's memory of its own results, fed back into the model prompt. It is computed from
/// the stored forward ledger only — never from the model's claims — so the prompt can say
/// "here is what actually happened" and the terminal can audit the same numbers.
/// </summary>
public sealed record DeskMemorySummary(
    string Horizon,
    int ResolvedCount,
    decimal WinRate,
    decimal ExpectancyR,
    decimal BrierScore,
    decimal CalibrationBiasPct,
    IReadOnlyList<SectorMemoryDto> BestSectors,
    IReadOnlyList<SectorMemoryDto> WorstSectors,
    IReadOnlyList<LearnedFactorWeightDto> TopFactors,
    IReadOnlyList<LossPostMortemDto> RecentStopOuts,
    IReadOnlyList<WinPostMortemDto>? RecentWinners = null,
    FunnelMemoryFeedbackDto? FunnelFeedback = null)
{
    public static DeskMemorySummary Empty(string horizon) => new(
        horizon,
        0,
        0m,
        0m,
        0m,
        0m,
        Array.Empty<SectorMemoryDto>(),
        Array.Empty<SectorMemoryDto>(),
        Array.Empty<LearnedFactorWeightDto>(),
        Array.Empty<LossPostMortemDto>(),
        Array.Empty<WinPostMortemDto>());
}
