namespace PseSignalDesk.Domain.Enums;

/// <summary>
/// Deterministic actionability verdict for one ranked pick. The server (never the
/// model) decides whether a setup deserves real capital, a reduced size, or no bet
/// at all once the 0.690% round-trip friction and the calibrated win probability are
/// applied. <see cref="WATCH_ONLY"/> picks stay in the list for research context but
/// carry zero risk-sized shares.
/// </summary>
public enum EdgeVerdict
{
    /// <summary>Clears the horizon net R:R gate, the expected-value floor and the probability buffer.</summary>
    TRADE,

    /// <summary>
    /// Positive expected value after fees, but the buffer, a soft trap warning or the
    /// tape argues for a reduced position.
    /// </summary>
    SMALL_SIZE,

    /// <summary>Zero or negative expected value after fees: a NO-BET / PASS.</summary>
    WATCH_ONLY
}

/// <summary>
/// Forward-outcome ledger state for a persisted pick. The resolver grades a pick
/// against the real OHLC sessions that follow its run date, so the desk can measure
/// whether its conviction actually predicted anything.
/// </summary>
public enum SignalOutcomeStatus
{
    /// <summary>No barrier touched yet and the horizon window has not elapsed.</summary>
    OPEN,

    /// <summary>The target barrier was touched before the stop.</summary>
    WIN_TARGET,

    /// <summary>The stop barrier was touched first (same-bar ambiguity resolves here).</summary>
    LOSS_STOP,

    /// <summary>The horizon window expired with a positive net return after fees.</summary>
    EXPIRED_WIN,

    /// <summary>The horizon window expired with a zero or negative net return after fees.</summary>
    EXPIRED_LOSS,

    /// <summary>
    /// The entry price was never traded inside the horizon window, so the order never filled.
    /// The pick is neither a win nor a loss and carries no realized R: grading an unfilled limit
    /// as if it had been bought books a P&L for a position the desk never held.
    /// </summary>
    UNFILLED
}

/// <summary>
/// Why a graded pick ended the way it did. It is a deterministic diagnosis computed by the
/// resolver from the stored plan and the real forward bars — never a model's opinion — so the
/// desk can say what actually kills it instead of only how often. Wins are diagnosed too,
/// because "half the win rate is trailing exits rather than target hits" is a fact the odds
/// have to account for.
/// </summary>
public enum SignalOutcomeCause
{
    /// <summary>Not graded yet, or stored before the diagnosis existed. Never read as a cause.</summary>
    NONE,

    /// <summary>The target barrier was touched: the plan did exactly what it was bought for.</summary>
    TARGET_HIT,

    /// <summary>
    /// The ratcheted stop (fee-paid break-even at +1R, EMA20/SMA50 trail at +1.5R) exited at a
    /// profit before the target was reached. A win, but a smaller one than the plan advertised.
    /// </summary>
    TRAIL_EXIT_PROFIT,

    /// <summary>The horizon window elapsed with the position still open and above its fee-paid break-even.</summary>
    EXPIRY_PROFIT,

    /// <summary>The original stop was traded through inside the session with no gap and no other cause.</summary>
    STOP_BREACH,

    /// <summary>
    /// The session opened beyond the stop, so the fill landed below it. A gap is not a strategy
    /// failure the desk can size away; it is the tail it has to survive.
    /// </summary>
    GAP_THROUGH_STOP,

    /// <summary>
    /// The stop sat closer than the horizon's own ATR floor at issuance, so ordinary noise took it
    /// out. This is the one loss the desk can prevent, and the reason the floor exists.
    /// </summary>
    STOP_TOO_TIGHT,

    /// <summary>One of the hard trap filings (SRO, tender offer, halt) was published after the entry.</summary>
    TRAP_FILED_AFTER_ENTRY,

    /// <summary>
    /// The name fell with its own sector over the holding window, so the loss was a cluster move
    /// rather than a thesis the desk could have read off the chart.
    /// </summary>
    SECTOR_DRAWDOWN,

    /// <summary>The horizon window elapsed with the position below its fee-paid break-even.</summary>
    EXPIRY_LOSS,

    /// <summary>The limit entry never traded inside the entry-wait window, so no position was ever held.</summary>
    UNFILLED
}

/// <summary>
/// What the screen did with one name on one book's run date. The desk ranks at most ten names and
/// refuses the rest, so without this record every filter — the liquidity floor, the hard-trap screen,
/// the candidate cap and the model's own choice — is unfalsifiable: only the bets are graded, and a
/// filter can only ever be judged against the trades it let through. One row per screened name per
/// book makes the refused half of the funnel a measurable control group.
/// </summary>
public enum ScreenDisposition
{
    /// <summary>
    /// Inside the candidate cap handed to the model, and the model's answer has not been processed
    /// yet. A persisted row keeps this value only when the run failed before its answer was built.
    /// </summary>
    CANDIDATE,

    /// <summary>The model ranked it, it cleared every gate, and it is in the published book.</summary>
    PICKED,

    /// <summary>
    /// Inside the candidate cap, but the model did not rank it (or ranked it below the desk's
    /// ten-pick ceiling). The model's own rejection, which is exactly what a ranking has to beat.
    /// </summary>
    CANDIDATE_NOT_PICKED,

    /// <summary>The model ranked it without a thesis, so the desk discarded it.</summary>
    MODEL_DISCARDED_NO_THESIS,

    /// <summary>
    /// The model ranked it, but the fee-adjusted reward-to-risk failed the horizon's gate.
    /// <c>GateDetail</c> carries the ratio that failed and the gate it missed.
    /// </summary>
    MODEL_DISCARDED_NET_RR,

    /// <summary>A prior plan on the same name had already touched its stop or target.</summary>
    EXCLUDED_ALREADY_RESOLVED,

    /// <summary>Below the turnover floor (average, median or traded-session count).</summary>
    EXCLUDED_LIQUIDITY,

    /// <summary>Carries a hard trap (rights offering, tender offer, trading halt risk).</summary>
    EXCLUDED_HARD_TRAP,

    /// <summary>Liquid and trap-clean, but scored outside the candidate cap the model saw.</summary>
    EXCLUDED_RANK_CAP,

    /// <summary>
    /// The desk bought this name in the same book within the last <c>MaxEntryWaitBars</c> sessions and
    /// the plan ended at its stop. A stop-out is evidence about the setup the desk just issued, not a
    /// neutral fact about the next session: re-entering the same name before the horizon's own entry
    /// window has elapsed repeats the bet that was just proven wrong. The row keeps the stop-out date
    /// in <c>Reason</c>, so the cooldown is auditable rather than a silent veto.
    /// </summary>
    EXCLUDED_STOP_OUT_COOLDOWN
}
