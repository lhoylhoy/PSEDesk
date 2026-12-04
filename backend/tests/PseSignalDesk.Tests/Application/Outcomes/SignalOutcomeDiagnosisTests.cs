using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Application.Outcomes;

namespace PseSignalDesk.Tests.Application.Outcomes;

/// <summary>
/// The loss/gain taxonomy is a pure function so every rule can be pinned here without a database.
/// The order of the rules is part of the contract: a gap beats a trap, a trap beats a tight stop,
/// and a tight stop beats a sector move.
/// </summary>
public sealed class SignalOutcomeDiagnosisTests
{
    private static readonly DateOnly EntryDate = new(2026, 11, 23);

    private static SignalDiagnosisFacts Facts(
        SignalOutcomeStatus status = SignalOutcomeStatus.LOSS_STOP,
        decimal entry = 100m,
        decimal stop = 95m,
        decimal? exit = 95m,
        decimal atr = 2.5m,
        decimal multiplier = 2m,
        bool trailed = false,
        bool gapped = false,
        decimal tickerReturnPct = -5m,
        decimal? sectorReturnPct = null,
        bool trapAfterEntry = false) =>
        new(
            status,
            entry,
            stop,
            exit,
            atr,
            multiplier,
            trailed,
            gapped,
            tickerReturnPct,
            sectorReturnPct,
            trapAfterEntry);

    [Fact]
    public void Target_hits_and_unfilled_orders_short_circuit_without_any_lookahead()
    {
        Assert.Equal(
            SignalOutcomeCause.TARGET_HIT,
            SignalOutcomeDiagnosis.Classify(Facts(status: SignalOutcomeStatus.WIN_TARGET)));

        var unfilled = new SignalDiagnosisFacts(
            SignalOutcomeStatus.UNFILLED,
            EntryPrice: 100m,
            OriginalStopLoss: 95m,
            ExitPrice: null,
            AtrAtIssue: 0m,
            AtrStopMultiplier: 0m,
            TrailedStopUsed: false,
            GappedThroughStop: false,
            TickerReturnPct: 0m);

        Assert.Equal(SignalOutcomeCause.UNFILLED, SignalOutcomeDiagnosis.Classify(unfilled));
    }

    [Fact]
    public void A_ratcheted_stop_that_paid_is_a_trail_exit_and_an_untouched_horizon_close_is_an_expiry_win()
    {
        Assert.Equal(
            SignalOutcomeCause.TRAIL_EXIT_PROFIT,
            SignalOutcomeDiagnosis.Classify(Facts(status: SignalOutcomeStatus.EXPIRED_WIN, trailed: true)));

        Assert.Equal(
            SignalOutcomeCause.EXPIRY_PROFIT,
            SignalOutcomeDiagnosis.Classify(Facts(status: SignalOutcomeStatus.EXPIRED_WIN, trailed: false)));

        Assert.Equal(
            SignalOutcomeCause.EXPIRY_LOSS,
            SignalOutcomeDiagnosis.Classify(Facts(status: SignalOutcomeStatus.EXPIRED_LOSS)));
    }

    [Fact]
    public void A_fill_below_the_resting_stop_is_a_gap_and_outranks_every_other_loss_rule()
    {
        var cause = SignalOutcomeDiagnosis.Classify(Facts(
            gapped: true,
            trapAfterEntry: true,
            atr: 10m, // a stop that would otherwise read "too tight"
            sectorReturnPct: -8m));

        Assert.Equal(SignalOutcomeCause.GAP_THROUGH_STOP, cause);
    }

    [Fact]
    public void A_hard_trap_filed_after_entry_is_a_screening_miss()
    {
        var cause = SignalOutcomeDiagnosis.Classify(Facts(
            stop: 93.4m,
            atr: 2.5m,
            multiplier: 2m, // a 5.00 floor: 93.4 sits 6.60 below entry, so not "too tight"
            trapAfterEntry: true,
            sectorReturnPct: -8m));

        Assert.Equal(SignalOutcomeCause.TRAP_FILED_AFTER_ENTRY, cause);
    }

    [Fact]
    public void A_stop_inside_the_horizons_atr_floor_is_the_desks_sizing_defect()
    {
        // Entry 100, stop 98.00 = 2.00 of risk against a 2.5 × 2.0 = 5.00 floor.
        var cause = SignalOutcomeDiagnosis.Classify(Facts(stop: 98m, exit: 98m, atr: 2.5m, multiplier: 2m));

        Assert.Equal(SignalOutcomeCause.STOP_TOO_TIGHT, cause);
    }

    [Fact]
    public void A_stop_at_the_floor_is_not_called_too_tight()
    {
        // 5.00 of risk against exactly 5.00 of floor.
        var cause = SignalOutcomeDiagnosis.Classify(Facts(stop: 95m, exit: 95m, atr: 2.5m, multiplier: 2m));

        Assert.Equal(SignalOutcomeCause.STOP_BREACH, cause);
    }

    [Fact]
    public void A_stop_that_sits_just_inside_the_floor_still_reads_as_the_floor_not_a_defect()
    {
        // 4.90 of risk vs a 5.00 floor is the floor after tick rounding, so it is not a defect.
        var cause = SignalOutcomeDiagnosis.Classify(Facts(stop: 95.1m, exit: 95.1m, atr: 2.5m, multiplier: 2m));

        Assert.Equal(SignalOutcomeCause.STOP_BREACH, cause);
    }

    [Fact]
    public void A_loss_is_a_sector_move_only_when_the_sector_fell_and_the_name_tracked_it()
    {
        Assert.Equal(
            SignalOutcomeCause.SECTOR_DRAWDOWN,
            SignalOutcomeDiagnosis.Classify(Facts(tickerReturnPct: -4m, sectorReturnPct: -4.5m)));

        // The name fell far harder than its sector: that is the thesis, not the cluster.
        Assert.Equal(
            SignalOutcomeCause.STOP_BREACH,
            SignalOutcomeDiagnosis.Classify(Facts(tickerReturnPct: -12m, sectorReturnPct: -4m)));

        // A flat sector cannot excuse a loss.
        Assert.Equal(
            SignalOutcomeCause.STOP_BREACH,
            SignalOutcomeDiagnosis.Classify(Facts(tickerReturnPct: -1m, sectorReturnPct: 0.5m)));
    }

    [Fact]
    public void An_ordinary_stop_out_is_the_default_when_nothing_else_explains_it()
    {
        Assert.Equal(
            SignalOutcomeCause.STOP_BREACH,
            SignalOutcomeDiagnosis.Classify(Facts(tickerReturnPct: -5m, sectorReturnPct: -1m)));
    }

    [Fact]
    public void Missing_evidence_never_invents_a_defect()
    {
        // No ATR and no sector lookup — the diagnosis still names the mechanic, not a guess.
        var cause = SignalOutcomeDiagnosis.Classify(Facts(atr: 0m, multiplier: 0m, sectorReturnPct: null));

        Assert.Equal(SignalOutcomeCause.STOP_BREACH, cause);
    }

    [Fact]
    public void TickerReturnPct_is_the_move_from_entry_to_exit()
    {
        Assert.Equal(-5m, SignalOutcomeDiagnosis.TickerReturnPct(100m, 95m));
        Assert.Equal(10m, SignalOutcomeDiagnosis.TickerReturnPct(100m, 110m));
        Assert.Equal(0m, SignalOutcomeDiagnosis.TickerReturnPct(100m, null));
        Assert.Equal(0m, SignalOutcomeDiagnosis.TickerReturnPct(0m, 95m));
    }

    [Fact]
    public void HasHardTrapBetween_ignores_the_entry_session_and_honours_the_window()
    {
        var context = new SignalDiagnosisContext(
            HardTrapFilingDates: new[] { EntryDate, EntryDate.AddDays(2), EntryDate.AddDays(9) });

        // A trap filed on the run date itself was already visible to the picker.
        Assert.False(context.HasHardTrapBetween(EntryDate, EntryDate));
        Assert.True(context.HasHardTrapBetween(EntryDate, EntryDate.AddDays(2)));
        Assert.False(context.HasHardTrapBetween(EntryDate, EntryDate.AddDays(1)));

        Assert.False(SignalDiagnosisContext.Empty.HasHardTrapBetween(EntryDate, EntryDate.AddDays(30)));
    }
}
