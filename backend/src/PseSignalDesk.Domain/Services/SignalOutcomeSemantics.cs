using PseSignalDesk.Domain.Enums;

namespace PseSignalDesk.Domain.Services;

/// <summary>
/// The one place that answers "what does this outcome status mean?". The forward ledger, the
/// scorecard, the desk memory and the prompt all ask these questions, and they have to agree:
/// <c>WinProbability</c> is the probability that a filled pick ends <b>profitable after fees</b>
/// under the desk's own exit ladder, which is exactly what the empirical barrier base rate
/// measures. Reading it as "probability the target is touched" is a different, smaller number —
/// and mixing the two silently mis-scores every calibration claim the desk makes.
/// </summary>
public static class SignalOutcomeSemantics
{
    /// <summary>
    /// A filled pick that made money after the 0.690% round trip: a target hit, or a managed
    /// (break-even/trail/expiry) exit above the fee-paid break-even. This is the label the
    /// published win probability is graded against.
    /// </summary>
    public static bool IsProfitable(SignalOutcomeStatus status) =>
        status is SignalOutcomeStatus.WIN_TARGET or SignalOutcomeStatus.EXPIRED_WIN;

    /// <summary>
    /// A strict barrier hit: the target was touched first. A narrower event than
    /// <see cref="IsProfitable"/>, used only for the diagnostic target-hit calibration.
    /// </summary>
    public static bool IsTargetHit(SignalOutcomeStatus status) =>
        status == SignalOutcomeStatus.WIN_TARGET;

    /// <summary>
    /// Resolved at one of the two planned barriers (target or stop). The target-hit calibration
    /// is measured on this subset alone, because a managed exit is censored rather than a miss.
    /// </summary>
    public static bool IsBarrierResolved(SignalOutcomeStatus status) =>
        status is SignalOutcomeStatus.WIN_TARGET or SignalOutcomeStatus.LOSS_STOP;

    /// <summary>
    /// A graded pick: filled and settled, so it carries a realized R. An <c>OPEN</c> pick is not
    /// graded yet and an <c>UNFILLED</c> one never held a position, so neither may enter a
    /// performance statistic.
    /// </summary>
    public static bool IsGraded(SignalOutcomeStatus status, decimal? realizedNetR) =>
        status is not (SignalOutcomeStatus.OPEN or SignalOutcomeStatus.UNFILLED) &&
        realizedNetR is decimal;
}
