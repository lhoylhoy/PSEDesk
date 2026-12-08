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

    [Theory]
    [InlineData(" 2026-12-r1 ")]
    [InlineData("2026-12-r1")]
    public void IsCurrent_trims_a_padded_stamp_instead_of_discarding_the_row(string version) =>
        Assert.True(PricingRules.IsCurrent(version));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-11-r4")]
    [InlineData("2026-12-r2")]
    public void IsCurrent_rejects_a_missing_or_superseded_stamp(string? version) =>
        Assert.False(PricingRules.IsCurrent(version));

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
