using PseSignalDesk.Domain.Enums;

namespace PseSignalDesk.Domain.Entities;

/// <summary>
/// The disposition of one name the screen evaluated for one book on one run date — including the
/// names whose price was persisted for the session but which never became a pick.
/// </summary>
/// <remarks>
/// The desk grades only what it bought, so every filter is unfalsifiable without this row: a
/// liquidity floor, a trap screen or a candidate cap can only be judged against the names it
/// refused. Each entry therefore carries the deterministic reason it was refused, the liquidity
/// figures the floor was applied to, and — when the tape allowed one — a reference ATR plan, so
/// the refused cohort can be graded in R with exactly the ladder a pick is graded with.
/// <para>
/// A funnel row is <b>never</b> a bet: it must not reach the scorecard, the Brier score, the
/// calibration offset or the prompt's track record. Grading it would book a P&amp;L for a position
/// the desk never held.
/// </para>
/// </remarks>
public class SignalFunnelEntry
{
    public int Id { get; set; }

    public int SignalRunId { get; set; }

    public SignalRun? SignalRun { get; set; }

    public string Ticker { get; set; } = string.Empty;

    /// <summary>What the screen did with this name.</summary>
    public ScreenDisposition Disposition { get; set; } = ScreenDisposition.CANDIDATE;

    /// <summary>
    /// The deterministic reason, in plain words, that this name sits where it does — for example
    /// <c>average 20-day turnover is below the PHP 5,000,000 floor</c>. Written by the server, never
    /// by the model.
    /// </summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>The deterministic screen score this name carried on the run date.</summary>
    public int QuantPreScore { get; set; }

    /// <summary>
    /// 1-based position in the ordered candidate table the model saw, or null when the name was
    /// refused before ranking (liquidity, hard trap) or scored outside the cap.
    /// </summary>
    public int? QuantRank { get; set; }

    /// <summary>The horizon-adjusted rank score, when the name was liquid and trap-clean.</summary>
    public decimal? HorizonScore { get; set; }

    /// <summary>Every trap flag detected on this name, comma-separated. Null when there were none.</summary>
    public string? TrapFlagsCsv { get; set; }

    /// <summary>The gate a ranked pick failed, for example <c>net R:R 1.84 &lt; 2.00</c>.</summary>
    public string? GateDetail { get; set; }

    /// <summary>
    /// The reference ATR plan the desk would have issued for this name: entry at the tick-rounded
    /// close, stop <c>AtrStopMultiplier x ATR14</c> away, target <c>AtrTargetMultiplier x ATR14</c>
    /// away, normalised through the PSE tick grid (and the static band for <c>DAY</c>). Null when
    /// the name had no usable close or ATR, in which case it is never graded.
    /// </summary>
    public decimal? ReferenceEntryPrice { get; set; }

    public decimal? ReferenceStopLoss { get; set; }

    public decimal? ReferenceTargetPrice { get; set; }

    /// <summary>Fee-adjusted reward-to-risk of the reference plan, using the effective round-trip rate.</summary>
    public decimal? ReferenceNetRiskReward { get; set; }

    /// <summary>Kept so the floor can be re-tested at another threshold without refetching the tape.</summary>
    public decimal AvgTurnover20dPhp { get; set; }

    public decimal MedianTurnover20dPhp { get; set; }

    public int ActiveTradingDays20d { get; set; }

    /// <summary>Forward-outcome state of the reference plan. <c>OPEN</c> while it is still in flight.</summary>
    public SignalOutcomeStatus OutcomeStatus { get; set; } = SignalOutcomeStatus.OPEN;

    public DateOnly? OutcomeDate { get; set; }

    public decimal? OutcomeExitPrice { get; set; }

    public decimal? RealizedNetR { get; set; }

    /// <summary>Why the reference plan ended the way it did — the same taxonomy picks are graded with.</summary>
    public SignalOutcomeCause OutcomeCause { get; set; } = SignalOutcomeCause.NONE;

    public int? BarsHeld { get; set; }
}
