using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Services;

namespace PseSignalDesk.Tests.Domain;

/// <summary>
/// The pricing-rule stamp is what lets the ledger be graded as one population. These tests pin the
/// two things that make it useful: a legacy row is one value (the empty string) rather than several
/// spellings of "missing", and a row is only current when it matches the version that prices today's
/// book — a near-miss is history, not evidence.
/// </summary>
public sealed class PricingRulesTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Normalize_collapses_every_flavour_of_missing_stamp_to_unversioned(string? version) =>
        Assert.Equal(PricingRules.Unversioned, PricingRules.Normalize(version));

    [Fact]
    public void IsCurrent_trims_a_padded_stamp_instead_of_discarding_the_row()
    {
        // A stored stamp that picked up whitespace is the same rule set, not a legacy row.
        Assert.True(PricingRules.IsCurrent(PricingRules.CurrentVersion));
        Assert.True(PricingRules.IsCurrent($" {PricingRules.CurrentVersion} "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-11-r4")]
    [InlineData("2099-01-r99")]
    public void IsCurrent_rejects_a_missing_or_superseded_stamp(string? version) =>
        Assert.False(PricingRules.IsCurrent(version));

    [Fact]
    public void IsCurrent_rejects_the_rule_set_this_one_superseded()
    {
        // r2 added the two stateful screen gates (hard-trap memory and the stop-out cooldown), so a row
        // priced under r1 was priced by a desk that would have re-entered a name it had just stopped out
        // on. It stays in the database and keeps rendering; it is simply not evidence for today's rules.
        Assert.False(PricingRules.IsCurrent("2026-12-r1"));
        Assert.NotEqual("2026-12-r1", PricingRules.CurrentVersion);
    }

    [Fact]
    public void The_stamp_is_a_rule_set_identifier_rather_than_a_date()
    {
        // Two desks running the same code must agree on the version, so it carries no timestamp and
        // no clock: it is a literal that only moves when a deterministic pricing rule moves.
        Assert.DoesNotContain(':', PricingRules.CurrentVersion);
        Assert.Matches("^[0-9]{4}-[0-9]{2}-r[0-9]+$", PricingRules.CurrentVersion);
    }

    [Fact]
    public void A_new_run_and_a_new_pick_are_stamped_with_the_current_rules_by_default()
    {
        Assert.Equal(PricingRules.CurrentVersion, new SignalRun().PricingRuleVersion);
        Assert.Equal(PricingRules.CurrentVersion, new SignalItem().PricingRuleVersion);
    }
}
