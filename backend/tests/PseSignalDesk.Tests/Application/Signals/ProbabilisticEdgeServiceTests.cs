using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Application.Analytics;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Research;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Tests.Application.Signals;

public sealed class ProbabilisticEdgeServiceTests
{
    private readonly ProbabilisticEdgeService _service = new();

    [Fact]
    public void EvaluateSetup_prices_a_fee_adjusted_edge_and_grades_it_trade()
    {
        var assessment = _service.EvaluateSetup(new SetupEdgeRequest(
            EntryPrice: 100m,
            StopLoss: 95m,
            TargetPrice: 115m,
            ConvictionScore: 80m,
            MarketRegime: MarketRegime.BULLISH,
            Profile: HorizonProfile.For(SignalHorizon.WEEK),
            EmpiricalWinRate: 0.50m,
            RelativeStrength63d: 3.4m,
            VolatilityContractionRatio: 0.78m,
            WeinsteinStage: "STAGE_2",
            BreadthAboveSma50Pct: 66m));

        // PHP 15.00 gross on a PHP 5.00 stop is 3:1 gross but only 2.51:1 after the 0.690% round trip.
        Assert.Equal(2.51m, assessment.NetRiskReward);
        Assert.True(assessment.BreakEvenWinRate > 0.28m && assessment.BreakEvenWinRate < 0.29m);
        Assert.InRange(assessment.WinProbability, 0.44m, 0.50m);
        Assert.True(assessment.ExpectedValueR > 0.40m);
        Assert.True(assessment.QuarterKellyFraction > 0m);
        Assert.Equal(EdgeVerdict.TRADE, assessment.Verdict);
    }

    [Fact]
    public void EvaluateSetup_refuses_a_target_that_cannot_pay_the_round_trip_fees()
    {
        var assessment = _service.EvaluateSetup(new SetupEdgeRequest(
            EntryPrice: 100m,
            StopLoss: 99m,
            TargetPrice: 100.5m,
            ConvictionScore: 90m,
            MarketRegime: MarketRegime.BULLISH,
            Profile: HorizonProfile.For(SignalHorizon.DAY)));

        Assert.Equal(0m, assessment.NetRiskReward);
        Assert.Equal(0m, assessment.WinProbability);
        Assert.Equal(0m, assessment.ExpectedValueR);
        Assert.Equal(0m, assessment.QuarterKellyFraction);
        Assert.Equal(EdgeVerdict.WATCH_ONLY, assessment.Verdict);
    }

    [Fact]
    public void EvaluateSetup_goes_watch_only_when_the_geometry_leaves_negative_expected_value()
    {
        // A 1.5:0.1 barrier against a bearish tape, weak breadth, lagging strength and a trap
        // is exactly the shape the desk must refuse even though the stop is "close".
        var assessment = _service.EvaluateSetup(new SetupEdgeRequest(
            EntryPrice: 100m,
            StopLoss: 70m,
            TargetPrice: 105m,
            ConvictionScore: 50m,
            MarketRegime: MarketRegime.BEARISH,
            Profile: HorizonProfile.For(SignalHorizon.WEEK),
            EmpiricalWinRate: 0.30m,
            RelativeStrength63d: -4m,
            VolatilityContractionRatio: 1.3m,
            WeinsteinStage: "STAGE_4",
            BreadthAboveSma50Pct: 28m,
            TrapFlags: new[] { PseTrapFlag.SRO_DILUTION }));

        Assert.True(assessment.NetRiskReward < 0.2m);
        Assert.True(assessment.ExpectedValueR <= 0m);
        Assert.Equal(0m, assessment.QuarterKellyFraction);
        Assert.Equal(EdgeVerdict.WATCH_ONLY, assessment.Verdict);
    }

    [Fact]
    public void EvaluateSetup_downgrades_a_positive_edge_with_a_soft_trap_to_small_size()
    {
        var clean = _service.EvaluateSetup(BuildStrongRequest(traps: null));
        var warned = _service.EvaluateSetup(BuildStrongRequest(traps: new[] { PseTrapFlag.EX_DIVIDEND_DROP }));

        Assert.Equal(EdgeVerdict.TRADE, clean.Verdict);
        Assert.True(warned.WinProbability < clean.WinProbability);
        Assert.Equal(EdgeVerdict.SMALL_SIZE, warned.Verdict);
    }

    [Fact]
    public void EvaluateSetup_downgrades_a_positive_edge_in_a_bearish_tape_to_small_size()
    {
        var request = BuildStrongRequest(traps: null) with { MarketRegime = MarketRegime.BEARISH };

        var assessment = _service.EvaluateSetup(request);

        Assert.True(assessment.ExpectedValueR > 0m);
        Assert.Equal(EdgeVerdict.SMALL_SIZE, assessment.Verdict);
    }

    [Fact]
    public void ComputeEmpiricalBaseRate_shrinks_a_perfect_sample_toward_the_prior()
    {
        // 80 sessions of a +1.00/day drift: every trend-aligned trial reaches its 3-ATR target
        // inside the ten-bar window. The sweep finds 20 overlapping trials, but a ten-bar window
        // means only 20 / 10 = 2 non-overlapping bets, so the prior (0.37, twelve pseudo-
        // observations) still owns most of the estimate: (2 + 0.37*12) / (2 + 12) = 0.46.
        var rate = ProbabilisticEdgeService.ComputeEmpiricalBaseRate(BuildTrendingBars(80));

        Assert.Equal(0.4600m, rate);
    }

    [Fact]
    public void ComputeBarrierStatistics_reports_the_non_overlapping_effective_sample()
    {
        var bars = BuildTrendingBars(120);
        var profile = HorizonProfile.For(SignalHorizon.WEEK);

        var stats = ProbabilisticEdgeService.ComputeBarrierStatistics(bars, profile);

        Assert.True(stats.Trials > 0);
        Assert.Equal(
            decimal.Round((decimal)stats.Trials / profile.ForwardWindowBars, 4, MidpointRounding.AwayFromZero),
            stats.EffectiveTrials);
        Assert.True(stats.EffectiveTrials < stats.Trials, "overlapping windows must not claim independent trials");
    }

    [Fact]
    public void EvaluateSetup_enforces_watch_only_on_bearish_tape_with_collapsed_breadth()
    {
        var request = BuildStrongRequest(traps: null) with
        {
            MarketRegime = MarketRegime.BEARISH,
            BreadthAboveSma50Pct = 10m
        };

        var assessment = _service.EvaluateSetup(request);

        Assert.Equal(EdgeVerdict.WATCH_ONLY, assessment.Verdict);
        Assert.Contains("cash-preservation", assessment.VerdictReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EvaluateSetup_downgrades_noise_floor_expected_value_to_watch_only()
    {
        // Just above 0 EV but inside WEEK's 0.06R small-size noise floor.
        var request = new SetupEdgeRequest(
            EntryPrice: 100m,
            StopLoss: 94m,
            TargetPrice: 110.5m,
            ConvictionScore: 50m,
            MarketRegime: MarketRegime.NEUTRAL,
            Profile: HorizonProfile.For(SignalHorizon.WEEK),
            EmpiricalWinRate: 0.42m,
            BreadthAboveSma50Pct: 50m);

        var assessment = _service.EvaluateSetup(request);

        Assert.True(assessment.ExpectedValueR > 0m && assessment.ExpectedValueR < 0.06m);
        Assert.Equal(EdgeVerdict.WATCH_ONLY, assessment.Verdict);
        Assert.Contains("noise floor", assessment.VerdictReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EvaluateSetup_forbids_conviction_tilt_from_promoting_watch_only_to_small_size()
    {
        var neutralRequest = new SetupEdgeRequest(
            EntryPrice: 100m,
            StopLoss: 94m,
            TargetPrice: 110.5m,
            ConvictionScore: 50m,
            MarketRegime: MarketRegime.NEUTRAL,
            Profile: HorizonProfile.For(SignalHorizon.WEEK),
            EmpiricalWinRate: 0.42m,
            BreadthAboveSma50Pct: 50m);

        var neutral = _service.EvaluateSetup(neutralRequest);
        Assert.Equal(EdgeVerdict.WATCH_ONLY, neutral.Verdict);

        // Even with maximum LLM conviction (100 -> +2.5pp), pre-conviction WATCH_ONLY stays WATCH_ONLY.
        var highConviction = _service.EvaluateSetup(neutralRequest with { ConvictionScore = 100m });

        Assert.True(highConviction.ExpectedValueR >= 0.06m);
        Assert.Equal(EdgeVerdict.WATCH_ONLY, highConviction.Verdict);
        Assert.Contains("before LLM conviction", highConviction.VerdictReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ComputeBarrierStatistics_classifies_a_profitable_trailed_stop_as_an_exit_not_an_expiry()
    {
        var stats = ProbabilisticEdgeService.ComputeBarrierStatistics(
            BuildTrailThenReversalBars(),
            HorizonProfile.For(SignalHorizon.WEEK));

        Assert.True(stats.Trials > 0);
        Assert.True(stats.TrailingExits > 0, $"expected a profitable trailed exit, got {stats}");
        Assert.Equal(
            stats.Trials,
            stats.TargetHits + stats.StopOuts + stats.TrailingExits + stats.Expiries);

        // Every non-expiry bucket is a barrier that was actually touched, so the count of
        // expiries can no longer include a trade that exited on its trail.
        Assert.True(stats.Expiries <= stats.Trials);
    }

    [Fact]
    public void ComputeEmpiricalBaseRate_returns_null_without_enough_history()
    {
        Assert.Null(ProbabilisticEdgeService.ComputeEmpiricalBaseRate(BuildTrendingBars(59)));
        Assert.Null(ProbabilisticEdgeService.ComputeEmpiricalBaseRate(Array.Empty<OhlcvBar>()));
    }

    [Fact]
    public void ComputeRecommendedCashPct_holds_more_cash_in_a_thin_bearish_tape()
    {
        Assert.Equal(100m, ProbabilisticEdgeService.ComputeRecommendedCashPct(
            MarketRegime.BEARISH,
            breadthAboveSma50Pct: 24m,
            tradeCount: 0,
            smallSizeCount: 0));

        Assert.Equal(60m, ProbabilisticEdgeService.ComputeRecommendedCashPct(
            MarketRegime.NEUTRAL,
            breadthAboveSma50Pct: 50m,
            tradeCount: 4,
            smallSizeCount: 2));

        Assert.Equal(22m, ProbabilisticEdgeService.ComputeRecommendedCashPct(
            MarketRegime.BULLISH,
            breadthAboveSma50Pct: 70m,
            tradeCount: 6,
            smallSizeCount: 2));
    }

    [Fact]
    public void EvaluateSetup_adds_the_income_tilt_to_a_high_yield_month_position()
    {
        var withoutDividend = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            Profile = HorizonProfile.For(SignalHorizon.MONTH),
            WeinsteinStage = "STAGE_2"
        });

        var withDividend = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            Profile = HorizonProfile.For(SignalHorizon.MONTH),
            WeinsteinStage = "STAGE_2",
            TrailingDividendYieldPct = 5.2m
        });

        Assert.Equal(0.015m, withDividend.WinProbability - withoutDividend.WinProbability);
    }

    [Fact]
    public void EvaluateSetup_ignores_the_income_tilt_on_a_short_horizon()
    {
        var withoutDividend = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            Profile = HorizonProfile.For(SignalHorizon.WEEK)
        });

        var withDividend = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            Profile = HorizonProfile.For(SignalHorizon.WEEK),
            TrailingDividendYieldPct = 5.2m
        });

        Assert.Equal(withoutDividend.WinProbability, withDividend.WinProbability);
    }

    [Fact]
    public void EvaluateSetup_penalises_a_day_tape_whose_atr_is_barely_a_round_trip()
    {
        var withoutAtr = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            Profile = HorizonProfile.For(SignalHorizon.DAY)
        });

        var withAtr = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            Profile = HorizonProfile.For(SignalHorizon.DAY),
            AtrPct = 1.2m
        });

        Assert.Equal(0.025m, withoutAtr.WinProbability - withAtr.WinProbability);
    }

    [Fact]
    public void ComputeEmpiricalBaseRate_grades_each_horizon_against_its_own_barriers()
    {
        var bars = BuildTrendingBars(80);

        var week = ProbabilisticEdgeService.ComputeEmpiricalBaseRate(bars, HorizonProfile.For(SignalHorizon.WEEK));
        var day = ProbabilisticEdgeService.ComputeEmpiricalBaseRate(bars, HorizonProfile.For(SignalHorizon.DAY));

        Assert.NotNull(week);
        Assert.NotNull(day);
        Assert.NotEqual(week, day);
    }

    [Fact]
    public void ComputeHorizonBaseRates_prices_all_four_books_in_one_pass()
    {
        var bars = BuildTrendingBars(120);

        var rates = ProbabilisticEdgeService.ComputeHorizonBaseRates(bars);

        Assert.Equal(4, rates.Count);

        foreach (var horizon in ProbabilisticEdgeService.AllHorizons)
        {
            Assert.Equal(
                ProbabilisticEdgeService.ComputeEmpiricalBaseRate(bars, HorizonProfile.For(horizon)),
                rates[horizon]);
        }
    }

    [Fact]
    public void ComputeHorizonBaseRates_reports_null_instead_of_a_made_up_number()
    {
        var rates = ProbabilisticEdgeService.ComputeHorizonBaseRates(BuildTrendingBars(20));

        Assert.Equal(4, rates.Count);
        Assert.All(rates.Values, rate => Assert.Null(rate));
    }

    [Fact]
    public void EvaluateSetup_rewards_a_leading_sector_and_punishes_a_lagging_one()
    {
        var neutral = _service.EvaluateSetup(BuildStrongRequest(traps: null));
        var leading = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            SectorQuadrant = SectorQuadrant.Leading
        });
        var lagging = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            SectorQuadrant = SectorQuadrant.Lagging
        });

        Assert.Equal(0.02m, leading.WinProbability - neutral.WinProbability);
        Assert.Equal(0.025m, neutral.WinProbability - lagging.WinProbability);
    }

    [Fact]
    public void EvaluateSetup_rewards_accumulation_and_punishes_distribution()
    {
        var neutral = _service.EvaluateSetup(BuildStrongRequest(traps: null));
        var accumulating = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            UpDownVolumeRatio20d = 1.6m
        });
        var distributing = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            UpDownVolumeRatio20d = 0.6m
        });

        Assert.Equal(0.015m, accumulating.WinProbability - neutral.WinProbability);
        Assert.Equal(0.015m, neutral.WinProbability - distributing.WinProbability);
    }

    [Fact]
    public void EvaluateSetup_charges_a_wide_tick_spread_only_above_half_a_percent()
    {
        var tight = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            TickSpreadPct = 0.2m
        });
        var wide = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            TickSpreadPct = 2.0m
        });

        Assert.Equal(0.01m, tight.WinProbability - wide.WinProbability);
    }

    [Fact]
    public void EvaluateSetup_charges_the_slippage_inclusive_fee_rate_when_supplied()
    {
        var feeOnly = _service.EvaluateSetup(BuildStrongRequest(traps: null));
        var slippageInclusive = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            SlippageInclusiveFeeRate = 0.01095m
        });

        // The 0.690% round trip on its own still prints a 2.51:1 plan; the same plan with two
        // ticks of spread charged is 2.28:1, and the bar it must clear rises with it.
        Assert.Equal(2.51m, feeOnly.NetRiskReward);
        Assert.Equal(2.28m, slippageInclusive.NetRiskReward);
        Assert.Equal(0.3051m, slippageInclusive.BreakEvenWinRate);
        Assert.True(slippageInclusive.BreakEvenWinRate > feeOnly.BreakEvenWinRate);

        // A rate that ignores the mandatory round trip is not a discount, it is a bug: the
        // engine falls back to the real fee floor instead of trusting it.
        var belowFloor = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            SlippageInclusiveFeeRate = 0.001m
        });

        Assert.Equal(feeOnly.NetRiskReward, belowFloor.NetRiskReward);
    }

    [Fact]
    public void EvaluateSetup_clamps_the_walk_forward_calibration_offset()
    {
        var neutral = _service.EvaluateSetup(BuildStrongRequest(traps: null));
        var overconfident = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            CalibrationOffsetPct = 25m
        });
        var pessimistic = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            CalibrationOffsetPct = -25m
        });

        Assert.Equal(0.05m, overconfident.WinProbability - neutral.WinProbability);
        Assert.Equal(0.05m, neutral.WinProbability - pessimistic.WinProbability);
    }

    [Fact]
    public void EvaluateSetup_tilts_the_odds_with_the_official_foreign_flow()
    {
        var baseline = BuildStrongRequest(traps: null);
        var reported = _service.EvaluateSetup(baseline).WinProbability;

        var accumulation = _service.EvaluateSetup(
            baseline with { NetForeignTurnoverRatio = 0.10m }).WinProbability;
        var distribution = _service.EvaluateSetup(
            baseline with { NetForeignTurnoverRatio = -0.10m }).WinProbability;

        Assert.True(accumulation > reported);
        Assert.True(distribution < reported);
        Assert.Equal(0.03m, decimal.Round(reported - distribution, 4));
    }

    [Fact]
    public void EvaluateSetup_treats_an_unreported_foreign_ratio_exactly_like_a_missing_dial()
    {
        var baseline = BuildStrongRequest(traps: null);

        Assert.Equal(
            _service.EvaluateSetup(baseline).WinProbability,
            _service.EvaluateSetup(baseline with { NetForeignTurnoverRatio = null }).WinProbability);
    }

    [Fact]
    public void EvaluateSetup_penalises_an_income_name_whose_yield_no_longer_clears_the_us_ten_year()
    {
        var income = BuildStrongRequest(traps: null) with
        {
            Profile = HorizonProfile.For(SignalHorizon.MONTH),
            TrailingDividendYieldPct = 5.0m,
            Sector = "REIT"
        };

        var withoutRates = _service.EvaluateSetup(income).WinProbability;
        var belowTreasuries = _service.EvaluateSetup(income with { Us10YClosePct = 6.2m }).WinProbability;
        var farAboveTreasuries = _service.EvaluateSetup(income with { Us10YClosePct = 2.0m }).WinProbability;

        Assert.True(belowTreasuries < withoutRates);
        Assert.True(farAboveTreasuries > withoutRates);
    }

    [Fact]
    public void EvaluateSetup_suppresses_learned_model_tilt_and_kelly_scale_in_bearish_regime()
    {
        var weights = TrainedModelFeatures.Keys.ToDictionary(
            key => key,
            key => key == "relative_strength_63d" ? 1.2d : 0d,
            StringComparer.Ordinal);
        var stats = TrainedModelFeatures.Keys.ToDictionary(
            key => key,
            _ => new FeatureStat(0d, 1d),
            StringComparer.Ordinal);
        var learned = new LearnedEdgeModel("WEEK", 0d, weights, stats, KellyFractionMultiplier: 0.15m);
        var features = new decimal?[TrainedModelFeatures.Length];
        features[0] = 2m;

        var bearishBaseline = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            MarketRegime = MarketRegime.BEARISH
        });
        var bearishWithModel = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            MarketRegime = MarketRegime.BEARISH,
            LearnedModel = learned,
            LearnedFeatures = features
        });

        Assert.Equal(0m, bearishWithModel.LearnedEdgeTilt);
        Assert.Equal(bearishBaseline.WinProbability, bearishWithModel.WinProbability);
        Assert.Equal(bearishBaseline.QuarterKellyFraction, bearishWithModel.QuarterKellyFraction);
    }

    [Fact]
    public void EvaluateSetup_uses_barrier_stats_payoff_ratio_when_supplied()
    {
        var baseline = _service.EvaluateSetup(BuildStrongRequest(traps: null));
        var expiryHeavy = _service.EvaluateSetup(BuildStrongRequest(traps: null) with
        {
            BarrierStats = new BarrierStatistics(
                Trials: 30,
                Wins: 15,
                TargetHits: 4,
                StopOuts: 10,
                Expiries: 16,
                WinRate: 0.50m,
                AverageWinR: 0.85m,
                AverageLossR: 0.90m)
        });

        Assert.Equal(0.90m, expiryHeavy.ExpectedLossR);
        Assert.True(expiryHeavy.ExpiryRate > 0.50m);
        Assert.True(expiryHeavy.ExpectedValueR < baseline.ExpectedValueR);
    }

    [Fact]
    public void EvaluateSetup_caps_stacked_structural_tilts_to_avoid_inflating_win_probability()
    {
        var strong = _service.EvaluateSetup(BuildStrongRequest(traps: null));
        var superStacked = _service.EvaluateSetup(
            BuildStrongRequest(traps: null) with
            {
                ConvictionScore = 100m,
                EmpiricalWinRate = 0.42m,
                BreadthAboveSma50Pct = 85m
            });

        // Stacked dials saturate at +10pp tilt instead of unbounded additive inflation.
        Assert.InRange(strong.WinProbability, 0.44m, 0.50m);
        Assert.True(superStacked.WinProbability <= 0.55m);
    }

    [Fact]
    public void EvaluateSetup_rewards_peer_discount_earnings_growth_and_insider_buying_on_month_horizon()
    {
        var baseReq = new SetupEdgeRequest(
            EntryPrice: 100m,
            StopLoss: 94m,
            TargetPrice: 115m,
            ConvictionScore: 60m,
            MarketRegime: MarketRegime.NEUTRAL,
            Profile: HorizonProfile.For(SignalHorizon.MONTH));

        var neutral = _service.EvaluateSetup(baseReq);
        var supported = _service.EvaluateSetup(baseReq with
        {
            InstitutionalContext = new FundamentalEdgeContext(
                Fundamentals: new StockFundamentalsDto(
                    new DateOnly(2026, 11, 24),
                    50_000_000_000m,
                    1_000_000_000L,
                    30m,
                    40m,
                    "PHP",
                    new DateOnly(2025, 12, 31),
                    new DateOnly(2026, 9, 30),
                    10m,
                    60m,
                    10m,
                    1.67m,
                    RoePct: 18m,
                    NetMarginPct: 12m,
                    LiabilitiesToEquity: 0.9m,
                    RevenueGrowthYoYPct: 14m,
                    NetIncomeGrowthYoYPct: 22m),
                PeerValuation: new PeerValuationContextDto(15m, 2.2m, 14m, -33m, -24m, "DISCOUNT"),
                Insiders: new InsiderActivitySummaryDto(
                    12_000_000m,
                    18_000_000m,
                    3,
                    0,
                    2,
                    0,
                    "NET_BUYING",
                    Array.Empty<InsiderTransactionDto>()))
        });

        Assert.True(supported.WinProbability > neutral.WinProbability);
        Assert.True(supported.ExpectedValueR > neutral.ExpectedValueR);
    }

    private static SetupEdgeRequest BuildStrongRequest(IReadOnlyList<PseTrapFlag>? traps) =>
        new(
            EntryPrice: 100m,
            StopLoss: 95m,
            TargetPrice: 115m,
            ConvictionScore: 80m,
            MarketRegime: MarketRegime.BULLISH,
            Profile: HorizonProfile.For(SignalHorizon.WEEK),
            EmpiricalWinRate: 0.50m,
            RelativeStrength63d: 3.4m,
            VolatilityContractionRatio: 0.78m,
            WeinsteinStage: "STAGE_2",
            BreadthAboveSma50Pct: 66m,
            TrapFlags: traps);

    /// <summary>
    /// A series that lifts a WEEK entry far enough (+2.85 ATR) for the EMA20 trail to move the stop
    /// above the entry, stops short of the 3-ATR target, then reverses through that trail. A
    /// profitable exit there is a trailed stop, not a window that expired without touching a
    /// barrier, which is exactly what the classification test pins.
    /// </summary>
    private static IReadOnlyList<OhlcvBar> BuildTrailThenReversalBars()
    {
        var bars = new List<OhlcvBar>(72);
        var date = new DateOnly(2026, 1, 5);
        var close = 98m;

        // Fifty-five gently rising sessions with a 4.0 range: enough history for SMA50, an ATR
        // near 4.0, and an entry above its 50-day mean.
        for (var index = 0; index < 55; index++)
        {
            var open = close;
            close = 98m + (index * (2m / 54m));
            bars.Add(new OhlcvBar(date.AddDays(index), open, open + 2.2m, open - 1.8m, close, 3_000_000));
        }

        // Six sessions lifting the close 11.4 (2.85 ATR gross). That clears the 1.5R EMA20-trail
        // trigger, while every high stays below the 3-ATR target (~12 above the entry).
        for (var index = 0; index < 6; index++)
        {
            var open = close;
            close += 1.9m;
            bars.Add(new OhlcvBar(date.AddDays(55 + index), open, close + 0.1m, open - 0.2m, close, 3_000_000));
        }

        // One violent reversal bar that trades through the EMA20 trail, then a slide.
        bars.Add(new OhlcvBar(date.AddDays(61), close, close + 0.2m, close - 12m, close - 12m, 3_000_000));
        close -= 12m;

        for (var index = 0; index < 10; index++)
        {
            var open = close;
            close -= 0.5m;
            bars.Add(new OhlcvBar(date.AddDays(62 + index), open, open + 0.3m, close - 0.3m, close, 3_000_000));
        }

        return bars;
    }

    private static IReadOnlyList<OhlcvBar> BuildTrendingBars(int count)
    {
        var bars = new List<OhlcvBar>(count);
        var date = new DateOnly(2026, 1, 5);
        var price = 100m;

        for (var index = 0; index < count; index++)
        {
            var close = price + 1m;

            bars.Add(new OhlcvBar(
                date.AddDays(index),
                Open: price,
                High: close + 0.4m,
                Low: price - 0.4m,
                Close: close,
                Volume: 3_000_000));

            price = close;
        }

        return bars;
    }
}
