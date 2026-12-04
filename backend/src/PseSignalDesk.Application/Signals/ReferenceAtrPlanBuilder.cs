using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Services;
using PseSignalDesk.Application.MarketData;

namespace PseSignalDesk.Application.Signals;

/// <summary>The price ladder the desk would issue for a name at its run-date close.</summary>
public sealed record ReferenceAtrPlan(
    decimal Entry,
    decimal StopLoss,
    decimal Target,
    decimal NetRiskReward);

/// <summary>
/// Builds the reference ATR plan every graded row shares. A pick and a refused candidate are handed
/// the <b>same</b> ladder, because a funnel that graded its control group with a different rule would
/// only be comparing strategies, not the filter that produced them.
/// </summary>
/// <remarks>
/// Extracted from <c>MarketDataMapper.ToCandidate</c> so the prompt's "ref plan" column and the
/// funnel's gradable plan cannot drift: there is one implementation and two callers. The output must
/// stay identical to the block it replaced, which the prompt parity test pins.
/// </remarks>
public static class ReferenceAtrPlanBuilder
{
    /// <summary>
    /// Returns the normalised reference plan, or <c>null</c> when the close or the ATR cannot support
    /// one. A null plan is never graded: the desk does not invent an entry it could not have taken.
    /// </summary>
    public static ReferenceAtrPlan? Build(
        StockDailyMetric metric,
        HorizonProfile profile,
        decimal positionBudgetPhp = SignalPipelineService.DefaultPositionBudgetPhp)
    {
        if (metric.ClosePrice <= 0m || metric.Atr14 <= 0m)
        {
            return null;
        }

        var rawEntry = PseBoardLotService.RoundToValidTick(metric.ClosePrice);
        var rawStop = rawEntry - (profile.AtrStopMultiplier * metric.Atr14);
        var rawTarget = rawEntry + (profile.AtrTargetMultiplier * metric.Atr14);

        var plan = profile.Horizon == Domain.Enums.SignalHorizon.DAY
            ? PseBoardLotService.NormalizeTradePlanWithinStaticLimits(rawEntry, rawEntry, rawStop, rawTarget)
            : PseBoardLotService.NormalizeTradePlan(rawEntry, rawStop, rawTarget);

        if (plan.Entry <= 0m || plan.StopLoss <= 0m || plan.Target <= plan.Entry)
        {
            return null;
        }

        var effectiveFeeRate = PseBoardLotService.ComputeEffectiveRoundTripFeeRate(
            plan.Entry,
            positionBudgetPhp,
            metric.AvgTurnover20dPhp,
            metric.AtrPct);

        var netRiskReward = PseBoardLotService.ComputeNetRiskReward(
            plan.Entry,
            plan.StopLoss,
            plan.Target,
            effectiveFeeRate);

        return new ReferenceAtrPlan(plan.Entry, plan.StopLoss, plan.Target, netRiskReward);
    }
}
