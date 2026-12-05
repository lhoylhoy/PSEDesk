using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;
using PseSignalDesk.Application.Analytics;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Research;

namespace PseSignalDesk.Application.Signals;

/// <summary>
/// Everything the edge calculator needs about one planned trade plus the tape and
/// structure context that should move the probability estimate.
/// </summary>
public sealed record SetupEdgeRequest(
    decimal EntryPrice,
    decimal StopLoss,
    decimal TargetPrice,
    decimal ConvictionScore,
    MarketRegime MarketRegime,
    HorizonProfile Profile,
    decimal? EmpiricalWinRate = null,
    decimal? RelativeStrength63d = null,
    decimal? VolatilityContractionRatio = null,
    string? WeinsteinStage = null,
    decimal? BreadthAboveSma50Pct = null,
    IReadOnlyList<PseTrapFlag>? TrapFlags = null,
    decimal? AtrPct = null,
    decimal? TrailingDividendYieldPct = null,
    // Money-manager context: the sector rotation read, the round-trip tick spread the tape
    // charges, the accumulation footprint, a walk-forward calibration offset and the all-in
    // fee rate once slippage is priced. All optional so older callers keep their numbers.
    string? SectorQuadrant = null,
    decimal? TickSpreadPct = null,
    decimal? UpDownVolumeRatio20d = null,
    decimal? CalibrationOffsetPct = null,
    decimal? SlippageInclusiveFeeRate = null,
    // Official PSE Daily Quotation Report flow plus the global rate dial. All optional:
    // a session without the DQR or the macro feed prices exactly as it did before.
    decimal? NetForeignTurnoverRatio = null,
    decimal? Us10YClosePct = null,
    string? Sector = null,
    // The promoted per-horizon money-manager model plus the twelve live factors it was
    // trained on. Both null keeps the deterministic prior in charge, exactly as before.
    LearnedEdgeModel? LearnedModel = null,
    decimal?[]? LearnedFeatures = null,
    // The empirical payoff distribution behind the hit rate. Null keeps the textbook
    // "a win pays the full net reward, a loss costs a full R" assumption; a supplied sample
    // prices expected value at the payoffs this ticker actually delivered.
    BarrierStatistics? BarrierStats = null,
    // Optional institutional fundamentals, peer valuation, insiders and DQR foreign-flow streak.
    // Null preserves historical/replay pricing identically.
    FundamentalEdgeContext? InstitutionalContext = null);

/// <summary>
/// Server-owned probability view of one setup: fee-adjusted odds, calibrated win
/// probability, expected value in R, the Quarter-Kelly stake and the verdict.
/// </summary>
public sealed record EdgeAssessment(
    decimal NetRiskReward,
    decimal WinProbability,
    decimal BreakEvenWinRate,
    decimal ExpectedValueR,
    decimal QuarterKellyFraction,
    EdgeVerdict Verdict)
{
    /// <summary>
    /// Probability points contributed by the promoted money-manager model. Zero whenever no
    /// learned model was supplied or the model's gate has not been earned yet.
    /// </summary>
    public decimal LearnedEdgeTilt { get; init; }

    /// <summary>
    /// Average R lost on a non-winning trial, when the caller supplied an empirical payoff
    /// sample. Exactly <c>1</c> (a full stop) when it did not: that is the conservative default.
    /// </summary>
    public decimal ExpectedLossR { get; init; } = 1m;

    /// <summary>Share of the sample's windows that expired without touching either barrier.</summary>
    public decimal ExpiryRate { get; init; }

    /// <summary>Deterministic server-side reason when a setup is capped at <c>WATCH_ONLY</c>.</summary>
    public string? VerdictReason { get; init; }
}

/// <summary>
/// The payoff distribution behind a base rate. A hit rate alone cannot price a bet: a window
/// that expires <c>+0.01R</c> in profit is not the same event as a target hit at <c>+1.5R</c>, and
/// charging the full net reward for it inflates expected value by the gap between the two.
/// These are the conditional payoffs the desk actually realized on the same ticker, in R units
/// of each trial's own fee-paid risk.
/// </summary>
public sealed record BarrierStatistics(
    int Trials,
    int Wins,
    int TargetHits,
    int StopOuts,
    int Expiries,
    decimal WinRate,
    decimal AverageWinR,
    decimal AverageLossR,
    // Exits through a break-even or EMA20/SMA50 trail that still booked a profit. They are wins,
    // not time expiries, and are counted here so Expiries only ever describes a window that
    // ended without touching a barrier. Defaults to zero so rows persisted before the split
    // still deserialize.
    int TrailingExits = 0,
    // The number of non-overlapping bets the trial sweep actually represents
    // (Trials / forward-window). Adjacent windows share almost all of their outcome bars, so
    // this — not Trials — is the sample the shrinkage is weighted by. A legacy row that
    // predates the column carries 0, which callers must read as "unknown", never as
    // "independent trials".
    decimal EffectiveTrials = 0m)
{
    /// <summary>An empty sample. Callers must treat it as "unreported", never as zero odds.</summary>
    public static BarrierStatistics None { get; } = new(0, 0, 0, 0, 0, 0m, 0m, 0m);

    /// <summary>
    /// Share of resolved trials that never reached a target, the original stop, or a trailed
    /// stop. A profitable trail exit is a <see cref="TrailingExits"/>, not an expiry.
    /// </summary>
    public decimal ExpiryRate => Trials <= 0 ? 0m : decimal.Round((decimal)Expiries / Trials, 4, MidpointRounding.AwayFromZero);
}

/// <summary>
/// Deterministic "most educated guess" engine. It never calls a model or a network:
/// the empirical base rate comes from the ticker's own OHLCV history, the probability
/// combines barrier geometry with that base rate, and the verdict is a pure function of
/// the resulting expected value. A target the market cannot realistically reach lowers
/// the probability instead of being rewarded for a big gross number.
/// </summary>
public sealed class ProbabilisticEdgeService
{
    /// <summary>Neutral prior win rate used to shrink small empirical samples (legacy WEEK-era default).</summary>
    public const decimal NeutralPriorWinRate = 0.42m;

    /// <summary>
    /// Horizon-specific empirical prior win rates calibrated on multi-year PSE barrier studies.
    /// Shorter horizons suffer higher friction/noise and hit targets less frequently than a
    /// textbook 0.42 coin flip.
    /// </summary>
    public static decimal NeutralPriorWinRateFor(SignalHorizon horizon) => horizon switch
    {
        SignalHorizon.DAY => 0.34m,
        SignalHorizon.WEEK => 0.37m,
        SignalHorizon.MONTH => 0.39m,
        _ => 0.38m
    };

    /// <summary>Pseudo-observations of the prior, so five lucky trades cannot claim an 80% edge.</summary>
    public const int PriorSampleSize = 12;

    public const decimal StopAtrMultiple = 1.5m;
    public const decimal TargetAtrMultiple = 3.0m;
    public const int BarrierWindowBars = 10;
    public const int MinimumHistoryBars = 60;

    /// <summary>
    /// Market-wide net foreign selling at or below this level (PHP -500M) is treated as a
    /// distribution day that deserves extra cash, not as a buying opportunity.
    /// </summary>
    public const decimal MarketOutflowCashThresholdPhp = -500_000_000m;

    /// <summary>
    /// Rolling historical hit rate for trend-aligned, ATR-barrier setups on one ticker,
    /// using the WEEK profile's barrier geometry. Kept for backward compatibility; prefer
    /// the <see cref="HorizonProfile"/> overload so each book is graded against the same
    /// stop/target multiples and forward window it actually trades.
    /// </summary>
    public static decimal? ComputeEmpiricalBaseRate(IReadOnlyList<OhlcvBar> bars) =>
        ComputeEmpiricalBaseRate(bars, HorizonProfile.For(SignalHorizon.WEEK));

    /// <summary>
    /// Rolling historical hit rate for trend-aligned, ATR-barrier setups on one ticker,
    /// shaped by <paramref name="profile"/>: the stop/target multiples and the forward
    /// window are the horizon's own, so a DAY base rate describes a 1.2x/2.6x/3-bar bet
    /// rather than a WEEK swing. Ambiguous same-session bars count as a stop-out
    /// (conservative), time-expired exits are netted for the per-leg round trip (0.690%), and the
    /// result is shrunk toward <see cref="NeutralPriorWinRate"/>. Returns null when there
    /// are no qualifying trials.
    /// </summary>
    public static decimal? ComputeEmpiricalBaseRate(IReadOnlyList<OhlcvBar> bars, HorizonProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (bars is null || bars.Count < MinimumHistoryBars)
        {
            return null;
        }

        var stats = ComputeBarrierStatistics(bars, ComputeSeries(bars), profile);

        return stats.Trials == 0 ? null : stats.WinRate;
    }

    /// <summary>
    /// The full payoff distribution behind one horizon's base rate, priced with the friction that
    /// applied on each trial's own entry date and with gap-through-stop fills taken at the open.
    /// </summary>
    public static BarrierStatistics ComputeBarrierStatistics(IReadOnlyList<OhlcvBar> bars, HorizonProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (bars is null || bars.Count < MinimumHistoryBars)
        {
            return BarrierStatistics.None;
        }

        return ComputeBarrierStatistics(bars, ComputeSeries(bars), profile);
    }

    /// <summary>Every horizon the desk prices, in the order the sleeves are reported.</summary>
    public static IReadOnlyList<SignalHorizon> AllHorizons { get; } = new[]
    {
        SignalHorizon.DAY,
        SignalHorizon.WEEK,
        SignalHorizon.MONTH,
        SignalHorizon.YEAR
    };

    /// <summary>
    /// All four horizon base rates in <b>one</b> pass.
    /// </summary>
    public static IReadOnlyDictionary<SignalHorizon, decimal?> ComputeHorizonBaseRates(IReadOnlyList<OhlcvBar> bars)
    {
        var statsByHorizon = ComputeHorizonBarrierStatistics(bars);
        var rates = new Dictionary<SignalHorizon, decimal?>(AllHorizons.Count);

        foreach (var horizon in AllHorizons)
        {
            var stats = statsByHorizon[horizon];
            rates[horizon] = stats.Trials == 0 ? null : stats.WinRate;
        }

        return rates;
    }

    /// <summary>
    /// All four horizon barrier payoff distributions in <b>one</b> O(n) indicator pass.
    /// </summary>
    public static IReadOnlyDictionary<SignalHorizon, BarrierStatistics> ComputeHorizonBarrierStatistics(
        IReadOnlyList<OhlcvBar> bars)
    {
        var stats = new Dictionary<SignalHorizon, BarrierStatistics>(AllHorizons.Count);

        if (bars is null || bars.Count < MinimumHistoryBars)
        {
            foreach (var horizon in AllHorizons)
            {
                stats[horizon] = BarrierStatistics.None;
            }

            return stats;
        }

        var series = ComputeSeries(bars);

        foreach (var horizon in AllHorizons)
        {
            stats[horizon] = ComputeBarrierStatistics(bars, series, HorizonProfile.For(horizon));
        }

        return stats;
    }

    private sealed record IndicatorSeries(decimal?[] Atr, decimal?[] Sma50, decimal?[] Sma200, decimal?[] Ema20);

    /// <summary>
    /// Prefix indicators for the trial sweep. <c>atr[i]</c>, <c>sma50[i]</c>, <c>sma200[i]</c>
    /// and <c>ema20[i]</c> equal what <see cref="QuantitativeFilterService"/> returns for the
    /// history ending at bar <c>i</c>, extended incrementally instead of recomputed per trial.
    /// </summary>
    private static IndicatorSeries ComputeSeries(IReadOnlyList<OhlcvBar> bars)
    {
        var atr = new decimal?[bars.Count];
        var sma50 = new decimal?[bars.Count];
        var sma200 = new decimal?[bars.Count];
        var closes = new decimal[bars.Count];
        var trueRange = new decimal[bars.Count];

        for (var index = 0; index < bars.Count; index++)
        {
            closes[index] = bars[index].Close;
        }

        for (var index = 1; index < bars.Count; index++)
        {
            var high = bars[index].High;
            var low = bars[index].Low;
            var previousClose = bars[index - 1].Close;

            trueRange[index] = Math.Max(
                high - low,
                Math.Max(Math.Abs(high - previousClose), Math.Abs(low - previousClose)));
        }

        var atrPeriod = QuantitativeFilterService.AtrPeriod;

        if (bars.Count > atrPeriod)
        {
            var running = 0m;

            for (var index = 1; index <= atrPeriod; index++)
            {
                running += trueRange[index];
            }

            running /= atrPeriod;
            atr[atrPeriod] = running;

            for (var index = atrPeriod + 1; index < bars.Count; index++)
            {
                running = ((running * (atrPeriod - 1)) + trueRange[index]) / atrPeriod;
                atr[index] = running;
            }
        }

        var smaPeriod = QuantitativeFilterService.SmaShortPeriod;

        if (bars.Count >= smaPeriod)
        {
            var running = 0m;

            for (var index = 0; index < smaPeriod; index++)
            {
                running += bars[index].Close;
            }

            sma50[smaPeriod - 1] = running / smaPeriod;

            for (var index = smaPeriod; index < bars.Count; index++)
            {
                running += bars[index].Close - bars[index - smaPeriod].Close;
                sma50[index] = running / smaPeriod;
            }
        }

        var smaLongPeriod = QuantitativeFilterService.SmaLongPeriod;

        if (bars.Count >= smaLongPeriod)
        {
            var running = 0m;

            for (var index = 0; index < smaLongPeriod; index++)
            {
                running += bars[index].Close;
            }

            sma200[smaLongPeriod - 1] = running / smaLongPeriod;

            for (var index = smaLongPeriod; index < bars.Count; index++)
            {
                running += bars[index].Close - bars[index - smaLongPeriod].Close;
                sma200[index] = running / smaLongPeriod;
            }
        }

        var ema20 = QuantitativeFilterService.ComputeEmaSeries(closes);

        return new IndicatorSeries(atr, sma50, sma200, ema20);
    }

    private static BarrierStatistics ComputeBarrierStatistics(
        IReadOnlyList<OhlcvBar> bars,
        IndicatorSeries series,
        HorizonProfile profile)
    {
        var stopMultiple = profile.AtrStopMultiplier > 0m ? profile.AtrStopMultiplier : StopAtrMultiple;
        var targetMultiple = profile.AtrTargetMultiplier > 0m ? profile.AtrTargetMultiplier : TargetAtrMultiple;
        var barrierWindow = Math.Max(1, profile.ForwardWindowBars);
        var priorBase = NeutralPriorWinRateFor(profile.Horizon);

        var trials = 0;
        var wins = 0;
        var targetHits = 0;
        var stopOuts = 0;
        var expiries = 0;
        var trailingExits = 0;
        var winSum = 0m;
        var lossSum = 0m;
        var losses = 0;

        for (var index = 50; index + barrierWindow < bars.Count; index++)
        {
            if (series.Atr[index] is not decimal atrValue || atrValue <= 0m)
            {
                continue;
            }

            var entry = bars[index].Close;
            if (entry <= 0m ||
                series.Sma50[index] is not decimal average ||
                entry <= average ||
                (series.Sma200[index] is decimal longAverage && entry <= longAverage) ||
                atrValue / entry < 0.01m)
            {
                // Only trend-aligned setups with enough range to survive friction belong in the base rate.
                continue;
            }

            var rawStop = entry - (stopMultiple * atrValue);
            var rawTarget = entry + (targetMultiple * atrValue);
            if (rawStop <= 0m || !PseBoardLotService.IsTradablePrice(entry))
            {
                continue;
            }

            var tradeDate = bars[index].Date;
            var avgTurnover20d = ComputeTrailingAvgTurnover(bars, index, 20);
            var atrPct = atrValue / entry * 100m;
            var feeRate = avgTurnover20d > 0m
                ? PseBoardLotService.ComputeEffectiveRoundTripFeeRate(
                    entry,
                    MoneyManagerTrainingService.DefaultPositionBudgetPhp,
                    avgTurnover20d,
                    atrPct,
                    tradeDate)
                : PseBoardLotService.RoundTripFeeRateOn(tradeDate);
            var netRisk = PseBoardLotService.ComputeNetRiskPerShare(entry, rawStop, feeRate);
            if (netRisk <= 0m)
            {
                continue;
            }

            var (buyRate, sellRate) = PseBoardLotService.SplitRoundTripFee(feeRate, tradeDate);
            var breakEvenStop = PseBoardLotService.ComputeBreakEvenStopPrice(entry);
            var stop = rawStop;
            decimal? realizedR = null;

            for (var forward = index + 1; forward <= index + barrierWindow; forward++)
            {
                var bar = bars[forward];

                // A session that gaps through the stop fills at its open; the same-session
                // target/stop ambiguity still resolves as a stop (conservative).
                if (PseBoardLotService.ResolveStopFillPrice(stop, bar.Open, bar.Low) is decimal stopFill)
                {
                    realizedR = RealizedR(entry, stopFill, buyRate, sellRate, netRisk);
                    if (realizedR > 0m)
                    {
                        // The stop had been trailed above the entry (break-even or the EMA20/
                        // SMA50 anchor): this is a profitable exit, not a window that expired
                        // without touching a barrier. Counting it as an expiry both inflated
                        // ExpiryRate and double-classified the same trade as a win.
                        trailingExits++;
                    }
                    else
                    {
                        stopOuts++;
                    }
                    break;
                }

                if (bar.High >= rawTarget)
                {
                    targetHits++;
                    realizedR = RealizedR(entry, rawTarget, buyRate, sellRate, netRisk);
                    break;
                }

                if (forward < index + barrierWindow)
                {
                    var unrealizedR = RealizedR(entry, bar.Close, buyRate, sellRate, netRisk);
                    if (unrealizedR >= 1.0m && stop < breakEvenStop && breakEvenStop < rawTarget)
                    {
                        stop = breakEvenStop;
                    }

                    var trailAnchor = profile.UsesSma50Trail ? series.Sma50[forward] : series.Ema20[forward];
                    if (unrealizedR >= 1.5m && trailAnchor is decimal anchor && anchor > 0m)
                    {
                        var trailed = PseBoardLotService.RoundToValidTick(anchor);
                        if (trailed > stop && trailed < rawTarget)
                        {
                            stop = trailed;
                        }
                    }
                }
            }

            if (realizedR is null)
            {
                expiries++;
                realizedR = RealizedR(entry, bars[index + barrierWindow].Close, buyRate, sellRate, netRisk);
            }

            trials++;

            if (realizedR > 0m)
            {
                wins++;
                winSum += realizedR.Value;
            }
            else
            {
                losses++;
                lossSum += Math.Abs(realizedR.Value);
            }
        }

        if (trials == 0)
        {
            return BarrierStatistics.None;
        }

        // The sweep walks every bar, so its trials overlap by (barrierWindow - 1) sessions: a
        // window opening at bar 100 and one opening at bar 101 share nine of their ten outcome
        // bars. Treating them as independent observations is what let a few dozen bars claim a
        // confident hit rate. The effective sample is the number of non-overlapping bets the
        // tape could actually have made — trials / window — and the prior is weighted against
        // that, not the raw count. For YEAR (a 126-bar window) this leaves the prior in charge,
        // which is the honest read of how little independent evidence a year-long barrier leaves.
        var effectiveTrials = (decimal)trials / barrierWindow;
        var empiricalRate = (decimal)wins / trials;
        var shrunk = ((empiricalRate * effectiveTrials) + (priorBase * PriorSampleSize)) /
                     (effectiveTrials + PriorSampleSize);

        return new BarrierStatistics(
            trials,
            wins,
            targetHits,
            stopOuts,
            expiries,
            decimal.Round(shrunk, 4, MidpointRounding.AwayFromZero),
            wins == 0 ? 0m : decimal.Round(winSum / wins, 4, MidpointRounding.AwayFromZero),
            losses == 0 ? 0m : decimal.Round(lossSum / losses, 4, MidpointRounding.AwayFromZero),
            trailingExits,
            decimal.Round(effectiveTrials, 4, MidpointRounding.AwayFromZero));
    }

    private static decimal ComputeTrailingAvgTurnover(IReadOnlyList<OhlcvBar> bars, int endIndex, int window)
    {
        var start = Math.Max(0, endIndex - window + 1);
        var count = endIndex - start + 1;
        if (count <= 0)
        {
            return 0m;
        }

        var sum = 0m;
        for (var i = start; i <= endIndex; i++)
        {
            sum += bars[i].Close * bars[i].Volume;
        }

        return sum / count;
    }

    /// <summary>Net R of one simulated exit, using each leg's own date-correct rate.</summary>
    private static decimal RealizedR(
        decimal entry,
        decimal exit,
        decimal buyRate,
        decimal sellRate,
        decimal netRiskPerShare)
    {
        if (exit <= 0m || netRiskPerShare <= 0m)
        {
            return 0m;
        }

        var netPerShare = (exit * (1m - sellRate)) - (entry * (1m + buyRate));

        return netPerShare / netRiskPerShare;
    }

    /// <summary>
    /// Scores one plan: net R:R, break-even win rate, calibrated win probability,
    /// expected value in R, Quarter-Kelly stake and the TRADE / SMALL_SIZE / WATCH_ONLY
    /// verdict. Pure and deterministic, so the same inputs always produce the same bet.
    /// </summary>
    public EdgeAssessment EvaluateSetup(SetupEdgeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Slippage-aware friction: when the caller has priced the tick spread and market impact
        // for this size, charge the same all-in rate the order ticket charges; otherwise fall
        // back to the statutory 0.690% round trip. Either way each leg pays its own rate inside
        // PseBoardLotService, so a fee-only plan at PHP 100/PHP 95/PHP 115 prints 2.51:1.
        var feeRate = request.SlippageInclusiveFeeRate is decimal suppliedRate &&
                      suppliedRate >= PseBoardLotService.RoundTripFeeRate
            ? suppliedRate
            : PseBoardLotService.RoundTripFeeRate;

        var netReward = PseBoardLotService.ComputeNetRewardPerShare(
            request.EntryPrice,
            request.TargetPrice,
            feeRate);
        var netRisk = PseBoardLotService.ComputeNetRiskPerShare(
            request.EntryPrice,
            request.StopLoss,
            feeRate);
        var breakEven = PseBoardLotService.ComputeBreakEvenWinRate(
            request.EntryPrice,
            request.StopLoss,
            request.TargetPrice,
            feeRate);

        if (netReward <= 0m || netRisk <= 0m)
        {
            return new EdgeAssessment(0m, 0m, breakEven, 0m, 0m, EdgeVerdict.WATCH_ONLY)
            {
                VerdictReason = "Reward or risk after fees is non-positive."
            };
        }

        var netRiskReward = decimal.Round(netReward / netRisk, 2, MidpointRounding.AwayFromZero);

        // Barrier geometry: a target three times further away than the stop is hit first
        // far less often than a tight one. This is what makes an unreachable target
        // lower P(win) instead of inflating the gross ratio.
        var geometry = netRisk / (netReward + netRisk);
        var priorBase = NeutralPriorWinRateFor(request.Profile.Horizon);
        var empirical = request.EmpiricalWinRate ?? priorBase;
        var probability = (empirical + geometry) / 2m;
        var structuralTilt = 0m;

        structuralTilt += request.WeinsteinStage switch
        {
            "STAGE_2" => 0.015m,
            "STAGE_4" => -0.035m,
            _ => 0m
        };

        if (request.RelativeStrength63d is decimal relativeStrength)
        {
            if (request.Profile.Horizon is SignalHorizon.DAY or SignalHorizon.WEEK)
            {
                // On short horizons, chasing names already +15pp ahead of the index gives back gains.
                structuralTilt += relativeStrength switch
                {
                    >= 15m => -0.015m,
                    > 0m => 0.01m,
                    <= -2m => -0.02m,
                    _ => 0m
                };
            }
            else
            {
                structuralTilt += relativeStrength switch
                {
                    >= 2m => 0.02m,
                    > 0m => 0.01m,
                    <= -2m => -0.025m,
                    _ => -0.01m
                };
            }
        }

        if (request.VolatilityContractionRatio is decimal contraction)
        {
            structuralTilt += contraction switch
            {
                < 0.85m => 0.01m,
                > 1.15m => -0.015m,
                _ => 0m
            };
        }

        if (request.BreadthAboveSma50Pct is decimal breadth)
        {
            structuralTilt += breadth switch
            {
                >= 60m => 0.01m,
                <= 35m => -0.02m,
                _ => 0m
            };
        }

        structuralTilt += request.MarketRegime switch
        {
            MarketRegime.BULLISH => 0.01m,
            MarketRegime.BEARISH => -0.05m,
            _ => 0m
        };

        // Fee-drag reality check: when the round trip is at least half the session's ATR, a
        // short-horizon stop has to survive noise that costs more than the move can pay. Conversely,
        // names with healthy daily range (2.2%-5.5% ATR) clear round-trip friction more reliably.
        if (request.AtrPct is decimal atrPct && atrPct > 0m)
        {
            if (request.Profile.Horizon is SignalHorizon.DAY or SignalHorizon.WEEK &&
                (feeRate * 100m) >= atrPct * 0.5m)
            {
                structuralTilt -= 0.025m;
            }
            else if (atrPct >= 2.2m && atrPct <= 5.5m)
            {
                structuralTilt += 0.01m;
            }
        }

        // Income tilt: a MONTH/YEAR position in a Stage 1/2 base that pays at least 4% cash
        // yield has a total-return tailwind the pure price geometry cannot see.
        if (request.TrailingDividendYieldPct is decimal dividendYield &&
            dividendYield >= 4.0m &&
            request.Profile.Horizon is SignalHorizon.MONTH or SignalHorizon.YEAR &&
            request.WeinsteinStage is "STAGE_2" or "STAGE_1")
        {
            structuralTilt += 0.015m;
        }

        // Sector rotation: money flowing into the name's own cluster is a tailwind that a
        // single-stock chart cannot show. Lagging sectors cost more than a weak one.
        structuralTilt += request.SectorQuadrant switch
        {
            SectorQuadrant.Leading => 0.02m,
            SectorQuadrant.Improving => 0.01m,
            SectorQuadrant.Weakening => -0.01m,
            SectorQuadrant.Lagging => -0.025m,
            _ => 0m
        };

        // Accumulation footprint: volume concentrating on advancing sessions is the closest
        // public read on what a net-foreign-flow column would have shown.
        if (request.UpDownVolumeRatio20d is decimal upDownVolume)
        {
            structuralTilt += upDownVolume switch
            {
                >= 1.25m => 0.015m,
                < 0.70m => -0.015m,
                _ => 0m
            };
        }

        // Wide-tick friction: a round trip that crosses half a percent of spread costs real
        // probability on top of the modelled fees, so it is charged instead of absorbed.
        if (request.TickSpreadPct is decimal tickSpreadPct && tickSpreadPct >= 0.50m)
        {
            structuralTilt -= 0.01m;
        }

        // Confirmed foreign demand from the official PSE Daily Quotation Report.
        if (request.NetForeignTurnoverRatio is decimal foreignRatio)
        {
            structuralTilt += foreignRatio switch
            {
                >= QuantitativeFilterService.ForeignFlowStrongRatio => 0.02m,
                > 0m => 0.005m,
                <= -QuantitativeFilterService.ForeignFlowStrongRatio => -0.03m,
                < 0m => -0.01m,
                _ => 0m
            };
        }

        // Rate gravity: a cash yield that no longer clears the US 10-year is duration risk.
        if (request.TrailingDividendYieldPct is decimal cashYield &&
            request.Us10YClosePct is decimal us10Y &&
            us10Y > 0m)
        {
            var yieldSpread = cashYield - us10Y;
            var horizonWeight = request.Profile.Horizon is SignalHorizon.MONTH or SignalHorizon.YEAR
                ? 1m
                : 0.5m;
            var sectorWeight = IsBondProxySector(request.Sector) ? 1.5m : 1m;

            if (yieldSpread < 0m)
            {
                structuralTilt -= 0.02m * horizonWeight * sectorWeight;
            }
            else if (yieldSpread >= 2m)
            {
                structuralTilt += 0.01m * horizonWeight * sectorWeight;
            }
        }

        structuralTilt += ComputeInstitutionalTilt(request);

        // Cap cumulative additive structural tilts so correlated bullish dials cannot stack into
        // unrealistic probabilities before the learned residual / calibration layer runs.
        var minTilt = request.InstitutionalContext is not null ? -0.16m : -0.14m;
        var maxTilt = request.InstitutionalContext is not null ? 0.12m : 0.10m;
        probability += Math.Clamp(structuralTilt, minTilt, maxTilt);

        // Walk-forward calibration: the realized outcome of this desk's own past verdicts
        // versus the probability it claimed.
        if (request.CalibrationOffsetPct is decimal calibrationOffset)
        {
            probability += Math.Clamp(calibrationOffset / 100m, -0.05m, 0.05m);
        }

        // The self-trained money-manager model: only a promoted model is ever present here.
        // Intercept recalibration corrects systemic prior bias while feature weights stay bounded.
        var learnedTilt = 0m;
        var applyLearnedModel = request.LearnedModel is not null &&
                                request.LearnedFeatures is not null &&
                                request.MarketRegime != MarketRegime.BEARISH;
        if (applyLearnedModel)
        {
            learnedTilt = request.LearnedModel!.ResidualTilt(probability, request.LearnedFeatures!);
            probability += learnedTilt;
        }

        var softWarnings = (request.TrapFlags ?? Array.Empty<PseTrapFlag>())
            .Where(flag => flag != PseTrapFlag.NONE)
            .Distinct()
            .Count();

        probability -= Math.Min(0.045m, softWarnings * 0.015m);

        // Evaluate the pre-conviction baseline before applying LLM conviction tilt so model
        // optimism can adjust nuance within actionable setups without flipping a WATCH_ONLY
        // noise-floor setup into SMALL_SIZE.
        var preConvictionProbability = decimal.Round(Math.Clamp(probability, 0.05m, 0.95m), 4, MidpointRounding.AwayFromZero);
        var preConvictionPayoff = EvaluatePayoffAndKelly(preConvictionProbability, netRiskReward, request, applyLearnedModel);
        var preConvictionBlocked = preConvictionPayoff.ExpectedValueR <= 0m ||
                                   preConvictionPayoff.ExpectedValueR < request.Profile.SmallSizeMinimumExpectedValueR ||
                                   preConvictionProbability < breakEven + request.Profile.SmallSizeProbabilityBuffer;

        // Conviction may tilt the odds by at most +/-2.5 points: it is a weak signal, not
        // the odds themselves.
        var convictionTilt = Math.Clamp((request.ConvictionScore - 50m) / 50m, -1m, 1m) * 0.025m;
        probability = decimal.Round(Math.Clamp(probability + convictionTilt, 0.05m, 0.95m), 4, MidpointRounding.AwayFromZero);

        var (expectedValue, kelly, expectedLossR, expiryRate) = EvaluatePayoffAndKelly(
            probability,
            netRiskReward,
            request,
            applyLearnedModel);

        // A promoted model also owns how much of full Kelly the desk should stake. The
        // Quarter-Kelly figure is the neutral reference, so 0.25x leaves it unchanged.
        if (applyLearnedModel && request.LearnedModel is { } learnedModel && learnedModel.KellyScale > 0m)
        {
            kelly = decimal.Round(kelly * learnedModel.KellyScale, 6, MidpointRounding.AwayFromZero);
        }

        EdgeVerdict verdict;
        string? verdictReason = null;

        if (request.MarketRegime == MarketRegime.BEARISH &&
            request.BreadthAboveSma50Pct is decimal breadthPct &&
            breadthPct < 20m)
        {
            verdict = EdgeVerdict.WATCH_ONLY;
            verdictReason = "Bearish tape cash-preservation gate (<20% breadth above 50D).";
        }
        else if (expectedValue <= 0m)
        {
            verdict = EdgeVerdict.WATCH_ONLY;
            verdictReason = "Expected value after fees is non-positive.";
        }
        else if (expectedValue < request.Profile.SmallSizeMinimumExpectedValueR ||
                 probability < breakEven + request.Profile.SmallSizeProbabilityBuffer)
        {
            verdict = EdgeVerdict.WATCH_ONLY;
            verdictReason = "Expected value or win probability sits inside the noise floor.";
        }
        else if (preConvictionBlocked)
        {
            verdict = EdgeVerdict.WATCH_ONLY;
            verdictReason = "Setup did not clear the edge noise floor before LLM conviction tilt.";
        }
        else if (netRiskReward >= request.Profile.TargetNetRiskReward &&
                 expectedValue >= request.Profile.MinimumExpectedValueR &&
                 probability >= breakEven + 0.05m &&
                 request.MarketRegime != MarketRegime.BEARISH &&
                 softWarnings == 0)
        {
            verdict = EdgeVerdict.TRADE;
        }
        else
        {
            verdict = EdgeVerdict.SMALL_SIZE;
        }

        return new EdgeAssessment(netRiskReward, probability, breakEven, expectedValue, kelly, verdict)
        {
            LearnedEdgeTilt = learnedTilt,
            ExpectedLossR = expectedLossR,
            ExpiryRate = expiryRate,
            VerdictReason = verdictReason
        };
    }

    private static (decimal ExpectedValueR, decimal QuarterKellyFraction, decimal ExpectedLossR, decimal ExpiryRate) EvaluatePayoffAndKelly(
        decimal probability,
        decimal netRiskReward,
        SetupEdgeRequest request,
        bool applyLearnedModel)
    {
        var expectedValue = PseBoardLotService.ComputeExpectedValueR(probability, netRiskReward);
        var kelly = PseBoardLotService.ComputeQuarterKellyFraction(probability, netRiskReward);
        var expectedLossR = 1m;
        var expiryRate = 0m;

        // Payoff separation: price expected value using the conditional payoffs delivered on
        // this ticker's own history (or the promoted horizon model's training payoff ratio when
        // per-ticker barrier stats are absent).
        if (request.BarrierStats is { Trials: > 0 } barrier)
        {
            var winPayoff = barrier.AverageWinR > 0m
                ? Math.Min(netRiskReward, barrier.AverageWinR)
                : netRiskReward;

            expectedLossR = barrier.AverageLossR > 0m ? barrier.AverageLossR : 1m;
            expiryRate = barrier.ExpiryRate;

            expectedValue = PseBoardLotService.ComputeExpectedValueR(probability, winPayoff, expectedLossR);
            kelly = PseBoardLotService.ComputeQuarterKellyFraction(
                probability,
                expectedLossR > 0m ? winPayoff / expectedLossR : winPayoff);
        }
        else if (applyLearnedModel &&
                 request.LearnedModel is { ConditionalAvgWinR: > 0m, ConditionalAvgLossR: > 0m } lmPayoff)
        {
            var winPayoff = Math.Min(netRiskReward, lmPayoff.ConditionalAvgWinR.Value);
            expectedLossR = lmPayoff.ConditionalAvgLossR.Value;
            expectedValue = PseBoardLotService.ComputeExpectedValueR(probability, winPayoff, expectedLossR);
            kelly = PseBoardLotService.ComputeQuarterKellyFraction(
                probability,
                expectedLossR > 0m ? winPayoff / expectedLossR : winPayoff);
        }

        if (applyLearnedModel &&
            request.LearnedModel is { HasExpectedRModel: true } lmWithR &&
            request.LearnedFeatures is not null)
        {
            var directExpectedR = lmWithR.PredictExpectedR(request.LearnedFeatures);
            expectedValue = decimal.Round((expectedValue + directExpectedR) / 2m, 4, MidpointRounding.AwayFromZero);
            if (expectedValue <= 0m)
            {
                kelly = 0m;
            }
        }

        return (expectedValue, kelly, expectedLossR, expiryRate);
    }

    /// <summary>
    /// Sectors whose valuation is a spread trade against government yields. A rate move hits
    /// them through the discount rate as well as through the dividend comparison.
    /// </summary>
    public static bool IsBondProxySector(string? sector) =>
        !string.IsNullOrWhiteSpace(sector) &&
        (sector.Contains("REIT", StringComparison.OrdinalIgnoreCase) ||
         sector.Contains("Utilities", StringComparison.OrdinalIgnoreCase) ||
         sector.Contains("Telecom", StringComparison.OrdinalIgnoreCase) ||
         sector.Contains("Property", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Recommended portfolio cash reserve for a run. Weak breadth, a bearish tape and a
    /// short list of positive-EV setups all argue for holding more cash instead of
    /// forcing ten bets; the result is a whole percentage in <c>[0, 100]</c>.
    /// <paramref name="netForeignFlowPhp"/> is the official session market flow when the PSE
    /// Daily Quotation Report is available. A heavy foreign distribution day (at or below
    /// -PHP 500M) adds 5 points of cash; an unreported flow changes nothing.
    /// </summary>
    public static decimal ComputeRecommendedCashPct(
        MarketRegime regime,
        decimal? breadthAboveSma50Pct,
        int tradeCount,
        int smallSizeCount,
        decimal? netForeignFlowPhp = null)
    {
        decimal cash = regime switch
        {
            MarketRegime.BEARISH => 70m,
            MarketRegime.NEUTRAL => 40m,
            _ => 20m
        };

        if (breadthAboveSma50Pct is decimal breadth)
        {
            if (breadth < 30m)
            {
                cash += 20m;
            }
            else if (breadth < 45m)
            {
                cash += 10m;
            }
            else if (breadth > 65m)
            {
                cash -= 10m;
            }
        }

        // Each unsold slot (TRADE counts double a half-sized SMALL_SIZE) rolls into cash.
        var actionable = Math.Max(0, tradeCount) + (Math.Max(0, smallSizeCount) * 0.5m);
        if (actionable < 10m)
        {
            cash += (10m - actionable) * 4m;
        }

        // Official foreign distribution: when the market is a net seller of PHP 500M or more,
        // the desk holds one extra slice of cash instead of buying into the supply.
        if (netForeignFlowPhp is decimal marketFlow && marketFlow <= MarketOutflowCashThresholdPhp)
        {
            cash += 5m;
        }

        return decimal.Round(Math.Clamp(cash, 0m, 100m), 0, MidpointRounding.AwayFromZero);
    }

    private static decimal ComputeInstitutionalTilt(SetupEdgeRequest request)
    {
        var ctx = request.InstitutionalContext;
        if (ctx is null)
        {
            return 0m;
        }

        var tilt = 0m;
        var fundamentals = ctx.Fundamentals;
        var peer = ctx.PeerValuation;
        var insiders = ctx.Insiders;
        var streak = ctx.ForeignFlowStreak;

        if (request.Profile.Horizon is SignalHorizon.MONTH or SignalHorizon.YEAR)
        {
            if (peer is not null)
            {
                if (string.Equals(peer.RelativeValuationTag, "DISCOUNT", StringComparison.OrdinalIgnoreCase))
                {
                    tilt += fundamentals?.RoePct is decimal roe && roe >= 10m ? 0.020m : 0.010m;
                }
                else if (string.Equals(peer.RelativeValuationTag, "PREMIUM", StringComparison.OrdinalIgnoreCase) &&
                         fundamentals?.NetIncomeGrowthYoYPct is decimal niG && niG < 0m)
                {
                    tilt -= 0.015m;
                }
            }

            if (fundamentals?.NetIncomeGrowthYoYPct is decimal niGrowth)
            {
                if (niGrowth >= 10m)
                {
                    tilt += 0.015m;
                }
                else if (niGrowth <= -15m)
                {
                    tilt -= 0.025m;
                }
            }

            if (insiders is not null)
            {
                if (string.Equals(insiders.Signal, "NET_BUYING", StringComparison.OrdinalIgnoreCase))
                {
                    tilt += 0.015m;
                }
                else if (string.Equals(insiders.Signal, "NET_SELLING", StringComparison.OrdinalIgnoreCase))
                {
                    tilt -= 0.020m;
                }
            }

            if (streak is not null)
            {
                if (streak.ConsecutiveDays >= 3 && streak.Cumulative5dPhp > 0m)
                {
                    tilt += 0.005m;
                }
                else if (streak.ConsecutiveDays <= -3 && streak.Cumulative5dPhp < 0m)
                {
                    tilt -= 0.005m;
                }
            }
        }
        else
        {
            if (streak is not null)
            {
                if (streak.ConsecutiveDays >= 3 && streak.Cumulative5dPhp > 0m)
                {
                    tilt += 0.015m;
                }
                else if (streak.ConsecutiveDays <= -3 && streak.Cumulative5dPhp < 0m)
                {
                    tilt -= 0.020m;
                }
            }

            if (insiders is not null)
            {
                if (string.Equals(insiders.Signal, "NET_BUYING", StringComparison.OrdinalIgnoreCase))
                {
                    tilt += 0.010m;
                }
                else if (string.Equals(insiders.Signal, "NET_SELLING", StringComparison.OrdinalIgnoreCase))
                {
                    tilt -= 0.015m;
                }
            }
        }

        return tilt;
    }
}
