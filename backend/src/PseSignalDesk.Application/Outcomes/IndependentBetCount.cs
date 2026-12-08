namespace PseSignalDesk.Application.Outcomes;

/// <summary>
/// How many independent bets a slice of the ledger represents, as opposed to how many rows it holds.
/// </summary>
/// <remarks>
/// The desk republishes one tape into four books and on consecutive sessions, so a "30-pick sample"
/// can be three companies over six days. The sample-size gate reads
/// <see cref="ResolvedTickerSessions"/> — distinct <c>ticker + run date</c> pairs — because that is
/// the closest thing to an independent observation the ledger can produce, and it publishes the row
/// count and the name count beside it so the repetition is visible rather than merely corrected for.
/// </remarks>
/// <param name="TickerSessions">Distinct ticker-session pairs among endorsed picks, resolved or not.</param>
/// <param name="ResolvedTickerSessions">Distinct ticker-session pairs among graded endorsed picks.</param>
/// <param name="Picks">Endorsed rows in total (the numerator the scorecard also publishes).</param>
/// <param name="ResolvedPicks">Graded endorsed rows.</param>
/// <param name="DistinctTickers">Distinct companies among endorsed picks.</param>
public sealed record IndependentBetCount(
    int TickerSessions,
    int ResolvedTickerSessions,
    int Picks,
    int ResolvedPicks,
    int DistinctTickers);
