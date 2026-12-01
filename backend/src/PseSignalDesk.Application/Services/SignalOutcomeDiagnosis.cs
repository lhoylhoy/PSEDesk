using PseSignalDesk.Domain.Enums;

namespace PseSignalDesk.Application.Services;

/// <summary>
/// Everything the resolver knows about a graded pick at the moment it settles. It is a plain
/// value record on purpose: the diagnosis is a pure function of these facts, so a lost pick can be
/// re-explained from stored data alone and every rule below is unit-testable without a database.
/// <para>
/// <c>OriginalStopLoss</c> is the stop the plan was <b>published</b> with, not the ratcheted one,
/// because the "stop sat inside its own ATR floor" test is a statement about issuance. The gap
/// test is passed separately as <c>GappedThroughStop</c>, since only the resolver can compare the
/// exit with the stop that was actually resting on that bar.
/// </para>
/// </summary>
public sealed record SignalDiagnosisFacts(
    SignalOutcomeStatus Status,
    decimal EntryPrice,
    decimal OriginalStopLoss,
    decimal? ExitPrice,
    decimal AtrAtIssue,
    decimal AtrStopMultiplier,
    bool TrailedStopUsed,
    bool GappedThroughStop,
    decimal TickerReturnPct,
    decimal? SectorAverageReturnPct = null,
    bool HardTrapFiledAfterEntry = false);

/// <summary>
/// The point-in-time evidence the resolver cannot read off the plan itself: the ATR the stop was
/// supposed to respect, the dates a hard trap was filed, and a sector return lookup over the
/// holding window. Every member is optional, so a caller that has none of it (a unit fixture, an
/// old book) still gets a truthful — just less specific — diagnosis instead of a guess.
/// </summary>
public sealed record SignalDiagnosisContext(
    decimal AtrAtIssue = 0m,
    decimal AtrStopMultiplier = 0m,
    IReadOnlyCollection<DateOnly>? HardTrapFilingDates = null,
    Func<DateOnly, DateOnly, decimal?>? SectorReturnBetween = null)
{
    /// <summary>No context: the diagnosis can only describe the mechanics of the exit.</summary>
    public static SignalDiagnosisContext Empty { get; } = new();

    /// <summary>Was a hard-trap filing published after <paramref name="after"/> and no later than <paramref name="upTo"/>?</summary>
    public bool HasHardTrapBetween(DateOnly after, DateOnly upTo) =>
        HardTrapFilingDates is { Count: > 0 } dates &&
        dates.Any(date => date > after && date <= upTo);
}

/// <summary>
/// Grades <b>why</b> a pick ended the way it did. The ledger has always recorded the outcome and
/// the realized R; this names the mechanism, which is what turns a win rate into a lesson: a stop
/// that sat inside its own ATR floor is the desk's sizing defect, a gap through the stop is a tail
/// it has to survive, a filing published after entry is a screening miss, and a sector-wide drop is
/// a cluster bet rather than a broken thesis.
/// </summary>
public static class SignalOutcomeDiagnosis
{
    /// <summary>
    /// A sector must fall at least this much over the holding window before a loss is attributed to
    /// the cluster instead of the name.
    /// </summary>
    public const decimal MinimumSectorDrawdownPct = 3m;

    /// <summary>
    /// How closely the ticker's own return must track its sector for the loss to be called a
    /// sector move rather than a name-specific failure.
    /// </summary>
    public const decimal SectorConformityTolerancePct = 2m;

    /// <summary>
    /// A stop is only called <see cref="SignalOutcomeCause.STOP_TOO_TIGHT"/> when it sits at least
    /// this far <b>inside</b> the horizon's ATR floor. The floor is applied then tick-rounded at
    /// issuance, so a stop a hair below the floor is the floor, not a defect.
    /// </summary>
    public const decimal TightStopTolerance = 0.95m;

    /// <summary>
    /// Classifies one graded pick. Order matters: the mechanical facts (did it gap? was a trap
    /// filed? was the stop inside its floor?) beat the contextual ones, and a target hit or an
    /// unfilled order short-circuits entirely.
    /// </summary>
    public static SignalOutcomeCause Classify(SignalDiagnosisFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        switch (facts.Status)
        {
            case SignalOutcomeStatus.UNFILLED:
                return SignalOutcomeCause.UNFILLED;

            case SignalOutcomeStatus.WIN_TARGET:
                return SignalOutcomeCause.TARGET_HIT;

            case SignalOutcomeStatus.EXPIRED_WIN:
                // A ratcheted/trailed stop that exited above the fee-paid break-even is a managed
                // win, not the same event as a position still open at the horizon's close.
                return facts.TrailedStopUsed
                    ? SignalOutcomeCause.TRAIL_EXIT_PROFIT
                    : SignalOutcomeCause.EXPIRY_PROFIT;

            case SignalOutcomeStatus.LOSS_STOP:
                if (facts.GappedThroughStop)
                {
                    // The session opened through the resting stop, so the fill (its open) is a
                    // worse price than the plan's risk — an overnight tail, not a sizing error.
                    return SignalOutcomeCause.GAP_THROUGH_STOP;
                }

                if (facts.HardTrapFiledAfterEntry)
                {
                    // A rights offer / halt / tender pin published while the desk was already in is
                    // a screening miss: the trap was knowable, just not by the model that picked.
                    return SignalOutcomeCause.TRAP_FILED_AFTER_ENTRY;
                }

                if (StopWasInsideItsFloor(facts))
                {
                    return SignalOutcomeCause.STOP_TOO_TIGHT;
                }

                if (facts.SectorAverageReturnPct is decimal sector &&
                    sector <= -MinimumSectorDrawdownPct &&
                    Math.Abs(facts.TickerReturnPct - sector) <= SectorConformityTolerancePct)
                {
                    // Two-sided on purpose: a name that fell much harder than its sector is a broken
                    // thesis, and calling that a cluster bet would excuse exactly the failures the
                    // desk is supposed to learn from.
                    return SignalOutcomeCause.SECTOR_DRAWDOWN;
                }

                return SignalOutcomeCause.STOP_BREACH;

            case SignalOutcomeStatus.EXPIRED_LOSS:
                return SignalOutcomeCause.EXPIRY_LOSS;

            default:
                return SignalOutcomeCause.NONE;
        }
    }

    /// <summary>
    /// True when the published stop distance was clearly inside the horizon's own ATR floor, i.e.
    /// ordinary noise could take it out. Unknown inputs (a stored plan with no ATR, or a horizon
    /// with no multiplier) are never reported as a defect.
    /// </summary>
    public static bool StopWasInsideItsFloor(SignalDiagnosisFacts facts)
    {
        if (facts.AtrAtIssue <= 0m || facts.AtrStopMultiplier <= 0m)
        {
            return false;
        }

        var distance = facts.EntryPrice - facts.OriginalStopLoss;
        if (distance <= 0m)
        {
            return false;
        }

        var floor = facts.AtrAtIssue * facts.AtrStopMultiplier;

        return distance < floor * TightStopTolerance;
    }

    /// <summary>
    /// Percentage move of the pick's own price from entry to exit, in the same units as
    /// <see cref="SignalDiagnosisFacts.SectorAverageReturnPct"/> so the conformity test is a
    /// straight comparison.
    /// </summary>
    public static decimal TickerReturnPct(decimal entryPrice, decimal? exitPrice)
    {
        if (entryPrice <= 0m || exitPrice is not decimal exit || exit <= 0m)
        {
            return 0m;
        }

        return decimal.Round((exit - entryPrice) / entryPrice * 100m, 4, MidpointRounding.AwayFromZero);
    }
}

