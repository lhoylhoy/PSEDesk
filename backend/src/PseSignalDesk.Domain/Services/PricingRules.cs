namespace PseSignalDesk.Domain.Services;

/// <summary>
/// The version stamp of the desk's deterministic pricing rules — the stop/target geometry, the
/// ATR stop floor, the net reward-to-risk gate, the expected-value noise floor and the bear-tape
/// cash gate. One string, so a stored book says which rule set priced it.
/// </summary>
/// <remarks>
/// The ledger cannot be graded as one population when the rules moved underneath it: a pick taken
/// before the bear-tape gate and the EV noise floor existed says nothing about the desk that prices
/// today's book. The scorecard, the readiness gates and the prompt's track record therefore read
/// only rows stamped with <see cref="CurrentVersion"/>; the rows that cannot be separated are
/// counted and reported as legacy instead of being silently averaged in.
/// <para>
/// <b>Bump <see cref="CurrentVersion"/> whenever a deterministic pricing rule changes</b> — the ATR
/// stop/target multiples, the static-band clamps, a new gate or a new entry geometry. Rows priced
/// under an older stamp stay in the database and keep rendering; they simply stop counting as
/// evidence for the current rule set. A stamp that never moves makes the whole column decoration.
/// </para>
/// <para>
/// The stamp is deliberately <b>not</b> a date: two desks running the same code must agree, and a
/// date would split one rule set across two versions for no reason.
/// </para>
/// </remarks>
public static class PricingRules
{
    /// <summary>
    /// The rule set the desk prices with today: the f05ee27 bear-tape gate and EV noise floor, the
    /// per-horizon ATR stop floor, the per-horizon net reward-to-risk gates, the ATR box geometry
    /// (<c>1.2/2.6</c>, <c>1.5/3.0</c>, <c>2.0/4.0</c>, <c>2.5/5.0</c>), and the two stateful screen
    /// gates — a hard trap (tender offer, rights offering, halt) stays disqualifying for the whole
    /// 120-day rolling history instead of only the horizon's news window, and a name this book stopped
    /// out on is refused until the horizon's own entry window has elapsed.
    /// </summary>
    public const string CurrentVersion = "2026-12-r2";

    /// <summary>
    /// Rows persisted before the stamp existed. Never treated as current: the desk cannot prove
    /// which ruleset produced them, so they are reported as pre-version history.
    /// </summary>
    public const string Unversioned = "";

    /// <summary>True when a stored stamp belongs to the rule set that prices today's book.</summary>
    public static bool IsCurrent(string? version) =>
        string.Equals(Normalize(version), CurrentVersion, StringComparison.Ordinal);

    /// <summary>
    /// Null/whitespace collapses to <see cref="Unversioned"/> so a legacy row is one value, not
    /// several spellings of "missing".
    /// </summary>
    public static string Normalize(string? version) =>
        string.IsNullOrWhiteSpace(version) ? Unversioned : version.Trim();
}
