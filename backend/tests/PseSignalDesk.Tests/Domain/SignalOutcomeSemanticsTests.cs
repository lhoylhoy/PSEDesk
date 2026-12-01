using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;

namespace PseSignalDesk.Tests.Domain;

/// <summary>
/// The one place that decides what an outcome status *means*. These tests exist because the whole
/// calibration claim depends on it: <c>WinProbability</c> is graded against "profitable after fees",
/// and a managed exit that never touched the target must count as a win there while staying a
/// non-hit in the target-hit diagnostic.
/// </summary>
public sealed class SignalOutcomeSemanticsTests
{
    [Theory]
    [InlineData(SignalOutcomeStatus.WIN_TARGET)]
    [InlineData(SignalOutcomeStatus.EXPIRED_WIN)]
    public void IsProfitable_counts_a_target_hit_and_a_managed_exit_above_break_even(SignalOutcomeStatus status) =>
        Assert.True(SignalOutcomeSemantics.IsProfitable(status));

    [Theory]
    [InlineData(SignalOutcomeStatus.LOSS_STOP)]
    [InlineData(SignalOutcomeStatus.EXPIRED_LOSS)]
    [InlineData(SignalOutcomeStatus.UNFILLED)]
    [InlineData(SignalOutcomeStatus.OPEN)]
    public void IsProfitable_is_false_for_a_loss_an_unfilled_order_or_an_open_pick(SignalOutcomeStatus status) =>
        Assert.False(SignalOutcomeSemantics.IsProfitable(status));

    [Fact]
    public void An_expired_win_is_profitable_but_is_not_a_target_hit()
    {
        Assert.True(SignalOutcomeSemantics.IsProfitable(SignalOutcomeStatus.EXPIRED_WIN));
        Assert.False(SignalOutcomeSemantics.IsTargetHit(SignalOutcomeStatus.EXPIRED_WIN));
    }

    [Fact]
    public void IsBarrierResolved_covers_only_the_target_and_the_stop()
    {
        Assert.True(SignalOutcomeSemantics.IsBarrierResolved(SignalOutcomeStatus.WIN_TARGET));
        Assert.True(SignalOutcomeSemantics.IsBarrierResolved(SignalOutcomeStatus.LOSS_STOP));

        // A managed exit is censored with respect to the target, so it cannot testify about it.
        Assert.False(SignalOutcomeSemantics.IsBarrierResolved(SignalOutcomeStatus.EXPIRED_WIN));
        Assert.False(SignalOutcomeSemantics.IsBarrierResolved(SignalOutcomeStatus.EXPIRED_LOSS));
        Assert.False(SignalOutcomeSemantics.IsBarrierResolved(SignalOutcomeStatus.UNFILLED));
    }

    [Fact]
    public void IsGraded_requires_a_settled_fill_carrying_a_realized_r()
    {
        Assert.True(SignalOutcomeSemantics.IsGraded(SignalOutcomeStatus.LOSS_STOP, -1m));
        Assert.True(SignalOutcomeSemantics.IsGraded(SignalOutcomeStatus.EXPIRED_WIN, 0.12m));

        // No position was ever held, and an open pick has not settled: neither may enter a statistic.
        Assert.False(SignalOutcomeSemantics.IsGraded(SignalOutcomeStatus.UNFILLED, null));
        Assert.False(SignalOutcomeSemantics.IsGraded(SignalOutcomeStatus.OPEN, null));

        // A status alone is not enough: a graded status without a realized R is not graded data.
        Assert.False(SignalOutcomeSemantics.IsGraded(SignalOutcomeStatus.LOSS_STOP, null));
    }
}
