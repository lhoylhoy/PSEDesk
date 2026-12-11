using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;
using PseSignalDesk.Application.Analytics;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Outcomes;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Tests.Application.Outcomes;

public sealed class SignalOutcomeServiceTests
{
    private static readonly DateOnly RunDate = new(2026, 11, 23);

    [Fact]
    public void ResolveItem_grades_a_target_touch_as_a_fee_adjusted_win()
    {
        var item = BuildItem();
        var forward = new List<StockDailyMetric>
        {
            // The entry is a limit order: the first session only counts once its low trades
            // through PHP 100.
            BuildSession(RunDate.AddDays(1), close: 101m, high: 101.5m, low: 99.8m),
            BuildSession(RunDate.AddDays(2), close: 110m, high: 111m, low: 105m)
        };

        var resolved = SignalOutcomeService.ResolveItem(item, forward, forwardWindowBars: 10);

        Assert.True(resolved);
        Assert.Equal(SignalOutcomeStatus.WIN_TARGET, item.OutcomeStatus);
        Assert.Equal(RunDate.AddDays(2), item.OutcomeDate);
        Assert.Equal(110m, item.OutcomeExitPrice);
        Assert.Equal(2, item.BarsHeld);

        // PHP 10.00 of gain less the 0.295% buy and 0.395% sell legs, over the PHP 5.67025
        // of fee-paid risk: 1.6349R, not the 1.2039R a symmetric 0.895% model printed.
        Assert.Equal(1.6349m, item.RealizedNetR);
    }

    [Fact]
    public void ResolveItem_treats_a_same_session_stop_and_target_as_a_stop_out()
    {
        var item = BuildItem();
        var forward = new List<StockDailyMetric>
        {
            BuildSession(RunDate.AddDays(1), close: 102m, high: 112m, low: 94m)
        };

        var resolved = SignalOutcomeService.ResolveItem(item, forward, forwardWindowBars: 10);

        Assert.True(resolved);
        Assert.Equal(SignalOutcomeStatus.LOSS_STOP, item.OutcomeStatus);
        Assert.Equal(-1.0m, item.RealizedNetR);
        Assert.Equal(1, item.BarsHeld);
    }

    [Fact]
    public void ResolveItem_fills_post_entry_gap_down_stop_at_open_price()
    {
        var item = BuildItem();
        var forward = new List<StockDailyMetric>
        {
            BuildSession(RunDate.AddDays(1), close: 101m, high: 101.5m, low: 99.8m),
            new StockDailyMetric
            {
                TradeDate = RunDate.AddDays(2),
                Ticker = "ICT",
                OpenPrice = 91m,
                HighPrice = 92m,
                LowPrice = 90m,
                ClosePrice = 91m
            }
        };

        var resolved = SignalOutcomeService.ResolveItem(item, forward, forwardWindowBars: 10);

        Assert.True(resolved);
        Assert.Equal(SignalOutcomeStatus.LOSS_STOP, item.OutcomeStatus);
        Assert.Equal(91m, item.OutcomeExitPrice);
        Assert.True(item.RealizedNetR < -1.5m);
    }

    [Fact]
    public void ResolveItem_marks_the_expiry_close_when_neither_barrier_is_hit()
    {
        var item = BuildItem();
        var forward = Enumerable.Range(1, 3)
            .Select(offset => BuildSession(RunDate.AddDays(offset), close: 101m, high: 101.5m, low: 99.8m))
            .ToList();

        var resolved = SignalOutcomeService.ResolveItem(item, forward, forwardWindowBars: 3);

        Assert.True(resolved);
        Assert.Equal(SignalOutcomeStatus.EXPIRED_WIN, item.OutcomeStatus);
        Assert.Equal(101m, item.OutcomeExitPrice);
        Assert.Equal(3, item.BarsHeld);

        // A PHP 1.00 move pays the 0.295% buy and 0.395% sell legs and still nets 0.0540R.
        Assert.Equal(0.054m, item.RealizedNetR);
    }

    [Fact]
    public void ResolveItem_marks_a_horizon_that_closed_underwater_as_an_expired_loss()
    {
        var item = BuildItem();
        var forward = Enumerable.Range(1, 3)
            .Select(offset => BuildSession(RunDate.AddDays(offset), close: 100.2m, high: 100.5m, low: 99.8m))
            .ToList();

        var resolved = SignalOutcomeService.ResolveItem(item, forward, forwardWindowBars: 3);

        Assert.True(resolved);
        Assert.Equal(SignalOutcomeStatus.EXPIRED_LOSS, item.OutcomeStatus);
        Assert.Equal(100.2m, item.OutcomeExitPrice);

        // PHP 0.20 of gain cannot pay the PHP 0.69 round trip: -0.0866R.
        Assert.Equal(-0.0866m, item.RealizedNetR);
    }

    [Fact]
    public void ResolveItem_expires_unfilled_limit_entry_after_max_entry_wait_bars()
    {
        var item = BuildItem(); // EntryPrice = 100
        var forward = new List<StockDailyMetric>
        {
            BuildSession(RunDate.AddDays(1), close: 105m, high: 106m, low: 103m),
            BuildSession(RunDate.AddDays(2), close: 107m, high: 108m, low: 104m),
            BuildSession(RunDate.AddDays(3), close: 106m, high: 107m, low: 104m),
            // Session 4 crashes through entry — must NOT fill after a 3-bar wait limit.
            BuildSession(RunDate.AddDays(4), close: 94m, high: 102m, low: 93m)
        };

        var resolved = SignalOutcomeService.ResolveItem(
            item,
            forward,
            forwardWindowBars: 10,
            maxEntryWaitBars: 3);

        Assert.True(resolved);
        Assert.Equal(SignalOutcomeStatus.UNFILLED, item.OutcomeStatus);
        Assert.Equal(RunDate.AddDays(3), item.OutcomeDate);
        Assert.Null(item.OutcomeExitPrice);
        Assert.Null(item.RealizedNetR);
        Assert.Equal(3, item.BarsHeld);
    }

    [Fact]
    public void ResolveItem_uses_sma50_trail_instead_of_ema20_when_useSma50Trail_is_enabled()
    {
        var item = BuildItem(); // Entry 100, Stop 95, Target 120
        item.TargetPrice = 120m;

        var day1 = BuildSession(RunDate.AddDays(1), close: 109.5m, high: 110m, low: 99.8m);
        day1.Ema20 = 107m;
        day1.Sma50 = 102m;

        // Pullback to low 105: breaches EMA20 (107) but holds SMA50 (102).
        var day2 = BuildSession(RunDate.AddDays(2), close: 106m, high: 109m, low: 105m);
        day2.Ema20 = 107m;
        day2.Sma50 = 102.5m;

        var day3 = BuildSession(RunDate.AddDays(3), close: 120m, high: 121m, low: 106m);

        var resolved = SignalOutcomeService.ResolveItem(
            item,
            new[] { day1, day2, day3 },
            forwardWindowBars: 10,
            maxEntryWaitBars: 3,
            useSma50Trail: true);

        Assert.True(resolved);
        Assert.Equal(SignalOutcomeStatus.WIN_TARGET, item.OutcomeStatus);
        Assert.Equal(120m, item.OutcomeExitPrice);
    }

    [Fact]
    public void ResolveItem_never_grades_an_entry_the_tape_never_traded_at()
    {
        var item = BuildItem();

        // Every session in the window stayed above the PHP 100 limit, so the desk never owned
        // the name. Grading that as a win or a loss would book a P&L for a position that did
        // not exist.
        var forward = Enumerable.Range(1, 3)
            .Select(offset => BuildSession(RunDate.AddDays(offset), close: 101m, high: 101.5m, low: 100.5m))
            .ToList();

        var resolved = SignalOutcomeService.ResolveItem(item, forward, forwardWindowBars: 3);

        Assert.True(resolved);
        Assert.Equal(SignalOutcomeStatus.UNFILLED, item.OutcomeStatus);
        Assert.Null(item.OutcomeExitPrice);
        Assert.Null(item.RealizedNetR);
        Assert.Equal(3, item.BarsHeld);
    }

    [Fact]
    public void ResolveItem_leaves_a_pick_open_while_the_forward_window_is_still_filling()
    {
        var item = BuildItem();
        var forward = new List<StockDailyMetric>
        {
            BuildSession(RunDate.AddDays(1), close: 101m, high: 101.5m, low: 99.8m),
            BuildSession(RunDate.AddDays(2), close: 101m, high: 101.5m, low: 100.6m)
        };

        var resolved = SignalOutcomeService.ResolveItem(item, forward, forwardWindowBars: 3);

        Assert.False(resolved);
        Assert.Equal(SignalOutcomeStatus.OPEN, item.OutcomeStatus);
        Assert.Null(item.RealizedNetR);
    }

    [Fact]
    public async Task ResolveOpenSignalsAsync_persists_only_the_picks_it_could_grade()
    {
        var graded = BuildItem();
        graded.Id = 42;

        // Both picks are the same ticker on purpose: the grading window is per ticker, so
        // one stored series must be able to grade every stored item.
        var second = BuildItem();
        second.Id = 43;

        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem> { graded, second }
        });

        repository.Metrics.Add(BuildSession(RunDate.AddDays(1), close: 101m, high: 101.5m, low: 99.8m));
        repository.Metrics.Add(BuildSession(RunDate.AddDays(2), close: 111m, high: 112m, low: 105m));

        var service = new SignalOutcomeService(repository);

        var resolvedCount = await service.ResolveOpenSignalsAsync(SignalHorizon.WEEK);

        Assert.Equal(2, resolvedCount);
        Assert.Equal(new[] { 42, 43 }, repository.Updated.Select(item => item.Id).OrderBy(id => id));
        Assert.All(repository.Updated, item => Assert.Equal(SignalOutcomeStatus.WIN_TARGET, item.OutcomeStatus));
    }

    [Fact]
    public async Task BuildScorecardAsync_reports_expectancy_calibration_and_the_verdict_split()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                BuildGradedItem("WINNER", 0.60m, SignalOutcomeStatus.WIN_TARGET, 1.94m, EdgeVerdict.TRADE, RunDate.AddDays(2)),
                BuildGradedItem("LOSER", 0.40m, SignalOutcomeStatus.LOSS_STOP, -1m, EdgeVerdict.SMALL_SIZE, RunDate.AddDays(5)),
                BuildItem()
            }
        });

        var scorecard = await new SignalOutcomeService(repository).BuildScorecardAsync(SignalHorizon.WEEK);

        Assert.Equal(3, scorecard.TotalPicks);
        Assert.Equal(2, scorecard.ResolvedCount);
        Assert.Equal(1, scorecard.OpenCount);
        Assert.Equal(0.5m, scorecard.WinRate);
        Assert.Equal(0.47m, scorecard.AverageRealizedNetR);
        Assert.Equal(0.47m, scorecard.ExpectancyR);
        Assert.Equal(1.94m, scorecard.ProfitFactor);

        // (0.60 - 1)^2 and (0.40 - 0)^2 both equal 0.16.
        Assert.Equal(0.16m, scorecard.BrierScore);
        Assert.Equal(2, scorecard.Calibration.Count);
        Assert.Equal("40-60%", scorecard.Calibration[0].Label);
        Assert.Equal(0m, scorecard.Calibration[0].ActualWinPct);
        Assert.Equal("60-80%", scorecard.Calibration[1].Label);
        Assert.Equal(100m, scorecard.Calibration[1].ActualWinPct);

        var trade = scorecard.Verdicts.Single(verdict => verdict.Verdict == "TRADE");
        Assert.Equal(1, trade.ResolvedCount);
        Assert.Equal(1.94m, trade.TotalRealizedNetR);

        var watchOnly = scorecard.Verdicts.Single(verdict => verdict.Verdict == "WATCH_ONLY");
        Assert.Equal(1, watchOnly.Count);
        Assert.Equal(0, watchOnly.ResolvedCount);

        Assert.Equal("LOSER", scorecard.RecentResolved[0].Ticker);
    }

    [Fact]
    public async Task BuildScorecardAsync_splits_the_endorsed_record_out_of_the_all_picks_headline()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                BuildGradedItem("WINNER", 0.60m, SignalOutcomeStatus.WIN_TARGET, 1.94m, EdgeVerdict.TRADE, RunDate.AddDays(2)),
                BuildGradedItem("LOSER", 0.40m, SignalOutcomeStatus.LOSS_STOP, -1m, EdgeVerdict.SMALL_SIZE, RunDate.AddDays(5)),
                // The desk told the reader to skip this one, so its -1R must not drag the record of
                // the trades it did endorse.
                BuildGradedItem("SKIPPED", 0.30m, SignalOutcomeStatus.LOSS_STOP, -1m, EdgeVerdict.WATCH_ONLY, RunDate.AddDays(5))
            }
        });

        var scorecard = await new SignalOutcomeService(repository).BuildScorecardAsync(SignalHorizon.WEEK);

        // The all-picks headline still counts every graded row, which is why it needed a split.
        Assert.Equal(3, scorecard.TotalPicks);
        Assert.Equal(3, scorecard.ResolvedCount);
        Assert.Equal(0.3333m, scorecard.WinRate);
        Assert.Equal(-0.02m, scorecard.AverageRealizedNetR);

        var actionable = Assert.IsType<ActionableRecordDto>(scorecard.ActionableRecord);
        Assert.Equal(2, actionable.Picks);
        Assert.Equal(2, actionable.ResolvedCount);
        Assert.Equal(0.5m, actionable.WinRate);
        Assert.Equal(0.47m, actionable.AverageRealizedNetR);
        Assert.Equal(0.94m, actionable.TotalRealizedNetR);
        Assert.Equal(1.94m, actionable.ProfitFactor);
        Assert.Equal(2, actionable.ForecastedCount);
        Assert.Equal(0.16m, actionable.BrierScore);

        // Each verdict also carries its own calibration now.
        Assert.Equal(0.16m, scorecard.Verdicts.Single(v => v.Verdict == "TRADE").BrierScore);
        Assert.Equal(0.09m, scorecard.Verdicts.Single(v => v.Verdict == "WATCH_ONLY").BrierScore);
    }

    [Fact]
    public async Task BuildScorecardAsync_counts_distinct_names_so_repeated_rows_are_not_read_as_independent_bets()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                BuildGradedItem("IMI", 0.30m, SignalOutcomeStatus.WIN_TARGET, 1.80m, EdgeVerdict.SMALL_SIZE, RunDate.AddDays(2)),
                BuildGradedItem("MER", 0.35m, SignalOutcomeStatus.LOSS_STOP, -1m, EdgeVerdict.SMALL_SIZE, RunDate.AddDays(5))
            }
        });
        var stillOpen = BuildGradedItem("GTCAP", 0.31m, SignalOutcomeStatus.OPEN, 0m, EdgeVerdict.SMALL_SIZE, RunDate.AddDays(7));
        stillOpen.RealizedNetR = null;

        repository.Runs.Add(new SignalRun
        {
            Id = 2,
            RunDate = RunDate.AddDays(5),
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                // The same name republished a session later: a second row, not a second bet.
                BuildGradedItem("IMI", 0.28m, SignalOutcomeStatus.WIN_TARGET, 1.78m, EdgeVerdict.SMALL_SIZE, RunDate.AddDays(7)),
                // Still working, so it is a name in the book but not yet a graded row.
                stillOpen
            }
        });

        var scorecard = await new SignalOutcomeService(repository).BuildScorecardAsync(SignalHorizon.WEEK);
        var actionable = Assert.IsType<ActionableRecordDto>(scorecard.ActionableRecord);

        Assert.Equal(4, actionable.Picks);
        Assert.Equal(3, actionable.ResolvedCount);
        Assert.Equal(3, actionable.DistinctTickers);
        Assert.Equal(2, actionable.DistinctResolvedTickers);

        // A second session is a second decision even when it is the same company, so the ticker
        // session — not the ticker — is the independent-bet count the readiness gate reads.
        Assert.Equal(4, actionable.DistinctTickerSessions);
        Assert.Equal(3, actionable.DistinctResolvedTickerSessions);

        // The row count still decides the win rate; the distinct count is what says how much of it
        // is the same tape sold twice.
        Assert.Equal(0.6667m, actionable.WinRate);
    }

    [Fact]
    public async Task BuildScorecardAsync_keeps_rows_priced_under_an_older_rule_set_out_of_the_current_record()
    {
        var repository = new FakeSignalRepository();

        var currentWinner = BuildGradedItem("NOW", 0.60m, SignalOutcomeStatus.WIN_TARGET, 1.94m, EdgeVerdict.TRADE, RunDate.AddDays(2));

        // Two rows priced before the stamp existed: one endorsed loser and one skip. Neither says
        // anything about the rules that price today's book, so both leave the endorsed record and
        // both are counted as legacy history instead.
        var legacyLoser = BuildGradedItem("OLD", 0.55m, SignalOutcomeStatus.LOSS_STOP, -1m, EdgeVerdict.SMALL_SIZE, RunDate.AddDays(5));
        legacyLoser.PricingRuleVersion = PricingRules.Unversioned;
        var legacySkip = BuildGradedItem("SKIP", 0.40m, SignalOutcomeStatus.LOSS_STOP, -1m, EdgeVerdict.WATCH_ONLY, RunDate.AddDays(5));
        legacySkip.PricingRuleVersion = "  ";

        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem> { currentWinner, legacyLoser, legacySkip }
        });

        var scorecard = await new SignalOutcomeService(repository).BuildScorecardAsync(SignalHorizon.WEEK);

        Assert.Equal(PricingRules.CurrentVersion, scorecard.PricingRuleVersion);
        Assert.Equal(2, scorecard.LegacyPricingPickCount);

        // The all-picks headline still grades the whole stored ledger...
        Assert.Equal(3, scorecard.ResolvedCount);
        Assert.Equal(0.3333m, scorecard.WinRate);

        // ...but the record of what the desk endorsed today is one pick, one bet, one winner.
        var actionable = Assert.IsType<ActionableRecordDto>(scorecard.ActionableRecord);
        Assert.Equal(1, actionable.Picks);
        Assert.Equal(1, actionable.ResolvedCount);
        Assert.Equal(1m, actionable.WinRate);
        Assert.Equal(1.94m, actionable.TotalRealizedNetR);
        Assert.Equal(1, actionable.DistinctTickers);
        Assert.Equal(1, actionable.DistinctTickerSessions);
    }

    [Fact]
    public async Task BuildScorecardAsync_measures_calibration_error_on_the_endorsed_set_only()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                // The desk told the reader to take this one at 60% and it lost: the endorsed odds were
                // 60 points wrong.
                BuildGradedItem("ENDORSED", 0.60m, SignalOutcomeStatus.LOSS_STOP, -1m, EdgeVerdict.SMALL_SIZE, RunDate.AddDays(5)),
                // The desk told the reader to skip this one, at the same printed 60%, and it won. Its
                // outcome says nothing about the endorsement, so it must not soften that reading.
                BuildGradedItem("SKIPPED", 0.60m, SignalOutcomeStatus.WIN_TARGET, 1.9m, EdgeVerdict.WATCH_ONLY, RunDate.AddDays(2))
            }
        });

        var scorecard = await new SignalOutcomeService(repository).BuildScorecardAsync(SignalHorizon.WEEK);
        var actionable = Assert.IsType<ActionableRecordDto>(scorecard.ActionableRecord);

        Assert.Equal(1, actionable.ForecastedCount);
        Assert.Equal(0.36m, actionable.BrierScore);
        Assert.Equal(60m, actionable.ExpectedCalibrationErrorPct);

        // The whole book — one win and one loss at the same printed 60% — reads as only 10 points
        // off, which is exactly why the readiness gate may not use it to judge an endorsed claim.
        Assert.Equal(2, scorecard.Reliability!.ForecastedCount);
        Assert.Equal(10m, scorecard.Reliability.ExpectedCalibrationErrorPct);
    }

    [Fact]
    public async Task BuildScorecardAsync_reports_no_endorsed_record_until_an_endorsed_pick_resolves()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                BuildGradedItem("SKIPPED", 0.30m, SignalOutcomeStatus.LOSS_STOP, -1m, EdgeVerdict.WATCH_ONLY, RunDate.AddDays(5)),
                BuildItem()
            }
        });

        var scorecard = await new SignalOutcomeService(repository).BuildScorecardAsync(SignalHorizon.WEEK);

        // A book that only ever asked the reader to watch has no actionable record to report, and
        // must not advertise a 0% win rate as one.
        Assert.Null(scorecard.ActionableRecord);
        Assert.Equal(1, scorecard.ResolvedCount);
    }

    [Fact]
    public async Task BuildScorecardAsync_keeps_rows_without_a_stored_forecast_out_of_the_calibration()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                BuildGradedItem("FORECAST", 0.60m, SignalOutcomeStatus.WIN_TARGET, 1.94m, EdgeVerdict.TRADE, RunDate.AddDays(2)),
                // Pre-migration row: graded for real, but it never carried a probability.
                BuildGradedItem("LEGACY", 0m, SignalOutcomeStatus.WIN_TARGET, 1.94m, EdgeVerdict.WATCH_ONLY, RunDate.AddDays(3))
            }
        });

        var scorecard = await new SignalOutcomeService(repository).BuildScorecardAsync(SignalHorizon.WEEK);

        Assert.Equal(2, scorecard.ResolvedCount);
        Assert.Equal(1m, scorecard.WinRate);
        Assert.Equal(1.94m, scorecard.ExpectancyR);

        // Only the forecasted pick is graded against its probability: (0.60 - 1)^2 = 0.16.
        Assert.Equal(0.16m, scorecard.BrierScore);
        var bucket = Assert.Single(scorecard.Calibration);
        Assert.Equal("60-80%", bucket.Label);
        Assert.Equal(60m, bucket.PredictedWinPct);
        Assert.Equal(100m, bucket.ActualWinPct);
        Assert.Equal(1, bucket.SampleCount);
        Assert.Equal(2, scorecard.RecentResolved.Count);
    }

    [Fact]
    public async Task BuildScorecardAsync_keeps_an_unfilled_pick_out_of_the_ledger()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                BuildGradedItem("WINNER", 0.60m, SignalOutcomeStatus.WIN_TARGET, 1.94m, EdgeVerdict.TRADE, RunDate.AddDays(2)),
                BuildGradedItem("LOSER", 0.40m, SignalOutcomeStatus.LOSS_STOP, -1m, EdgeVerdict.SMALL_SIZE, RunDate.AddDays(5)),
                // The limit never traded, so the desk never owned the name and has no P&L to book.
                BuildUnfilledItem("NEVER", 0.55m, EdgeVerdict.TRADE, RunDate.AddDays(3))
            }
        });

        var scorecard = await new SignalOutcomeService(repository).BuildScorecardAsync(SignalHorizon.WEEK);

        // Still a published pick, but neither graded nor open: a third resolved row (or a phantom
        // open position) would dilute every ratio below.
        Assert.Equal(3, scorecard.TotalPicks);
        Assert.Equal(2, scorecard.ResolvedCount);
        Assert.Equal(0, scorecard.OpenCount);
        Assert.Equal(0.5m, scorecard.WinRate);
        Assert.Equal(0.47m, scorecard.ExpectancyR);
        Assert.Equal(1.94m, scorecard.ProfitFactor);

        // A zero R would have been graded as a 45-point miss on the 0.55 forecast.
        Assert.Equal(0.16m, scorecard.BrierScore);
        Assert.Equal(2, scorecard.Calibration.Sum(bucket => bucket.SampleCount));

        Assert.Equal(2, scorecard.RecentResolved.Count);
        Assert.DoesNotContain(
            scorecard.RecentResolved,
            pick => pick.OutcomeStatus == nameof(SignalOutcomeStatus.UNFILLED));
        Assert.All(scorecard.RecentResolved, pick => Assert.NotNull(pick.RealizedNetR));

        // The verdict split counts the pick (it was published as a TRADE) without crediting it.
        var trade = scorecard.Verdicts.Single(verdict => verdict.Verdict == "TRADE");
        Assert.Equal(2, trade.Count);
        Assert.Equal(1, trade.ResolvedCount);
        Assert.Equal(1.94m, trade.TotalRealizedNetR);
    }

    [Fact]
    public async Task ResolveOpenSignalsAsync_never_regrades_a_pick_the_tape_left_unfilled()
    {
        var item = BuildItem();
        item.Id = 7;

        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem> { item }
        });

        // A full WEEK window (10 bars) that never traded down to the PHP 100 limit.
        foreach (var offset in Enumerable.Range(1, 10))
        {
            repository.Metrics.Add(
                BuildSession(RunDate.AddDays(offset), close: 101m, high: 101.5m, low: 100.5m));
        }

        var service = new SignalOutcomeService(repository);

        Assert.Equal(1, await service.ResolveOpenSignalsAsync(SignalHorizon.WEEK));
        Assert.Equal(SignalOutcomeStatus.UNFILLED, item.OutcomeStatus);

        // UNFILLED is terminal: the next pass has nothing left to grade and must not invent a
        // realized R or re-book the item.
        Assert.Equal(0, await service.ResolveOpenSignalsAsync(SignalHorizon.WEEK));
        Assert.Single(repository.Updated);
        Assert.Null(item.RealizedNetR);
        Assert.Null(item.OutcomeExitPrice);
    }

    [Fact]
    public async Task ComputeLiveCalibrationOffsetPctAsync_stays_at_zero_while_the_sample_is_too_thin()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = Enumerable.Range(0, 5)
                .Select(index => BuildGradedItem(
                    "ICT",
                    0.55m,
                    SignalOutcomeStatus.WIN_TARGET,
                    1.94m,
                    EdgeVerdict.TRADE,
                    RunDate.AddDays(index + 1)))
                .ToList()
        });

        var service = new SignalOutcomeService(repository);

        Assert.Equal(0m, await service.ComputeLiveCalibrationOffsetPctAsync(SignalHorizon.WEEK));
    }

    [Fact]
    public async Task ComputeLiveCalibrationOffsetPctAsync_caps_a_hopelessly_under_forecast_ledger()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = Enumerable.Range(0, 20)
                .Select(index => BuildGradedItem(
                    "ICT",
                    0.55m,
                    SignalOutcomeStatus.WIN_TARGET,
                    1.94m,
                    EdgeVerdict.TRADE,
                    RunDate.AddDays(index + 1)))
                .ToList()
        });

        var service = new SignalOutcomeService(repository);

        // 20 wins at a claimed 55% is a +45 point miss, but the offset may never exceed 10.
        Assert.Equal(10m, await service.ComputeLiveCalibrationOffsetPctAsync(SignalHorizon.WEEK));
    }

    [Fact]
    public async Task ComputeLiveCalibrationOffsetPctAsync_shrinks_a_modest_miss_toward_the_prior()
    {
        var repository = new FakeSignalRepository();
        var items = Enumerable.Range(0, 25)
            .Select(index => BuildGradedItem(
                "ICT",
                0.50m,
                index < 10 ? SignalOutcomeStatus.WIN_TARGET : SignalOutcomeStatus.LOSS_STOP,
                index < 10 ? 1.94m : -1m,
                EdgeVerdict.SMALL_SIZE,
                RunDate.AddDays(index + 1)))
            .ToList();

        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = items
        });

        var service = new SignalOutcomeService(repository);

        // 40% realized against 50% claimed is a -10 point miss at 25 samples, and the
        // 20 pseudo-samples shrink the applied offset to 25/45 of that.
        Assert.Equal(-5.56m, await service.ComputeLiveCalibrationOffsetPctAsync(SignalHorizon.WEEK));
    }

    [Fact]
    public async Task BuildDeskMemoryAsync_reports_the_realized_ledger_and_its_stop_outs()
    {
        var repository = new FakeSignalRepository();
        var win = BuildGradedItem("ICT", 0.60m, SignalOutcomeStatus.WIN_TARGET, 1.94m, EdgeVerdict.TRADE, RunDate.AddDays(2));
        win.Thesis = "Tight base breakout above 100.";
        var loss = BuildGradedItem("ICT", 0.40m, SignalOutcomeStatus.LOSS_STOP, -1m, EdgeVerdict.SMALL_SIZE, RunDate.AddDays(5));
        loss.Thesis = "Chased intraday spike.";
        loss.BearCase = "Failure below 95 breaks trend.";

        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                win,
                loss,
                BuildItem()
            }
        });
        repository.Metrics.Add(BuildSession(RunDate, close: 100m, high: 101m, low: 99m));

        var service = new SignalOutcomeService(repository);

        var memory = await service.BuildDeskMemoryAsync(SignalHorizon.WEEK);

        Assert.Equal("WEEK", memory.Horizon);
        Assert.Equal(2, memory.ResolvedCount);
        Assert.Equal(0.5m, memory.WinRate);
        Assert.Equal(0.47m, memory.ExpectancyR);
        Assert.Equal(0.16m, memory.BrierScore);
        Assert.Equal(0m, memory.CalibrationBiasPct);

        var sector = Assert.Single(memory.BestSectors);
        Assert.Equal("Industrial", sector.Sector);
        Assert.Equal(2, sector.Samples);
        Assert.Equal(0.47m, sector.AverageRealizedNetR);

        var stopOut = Assert.Single(memory.RecentStopOuts);
        Assert.Equal(-1m, stopOut.RealizedNetR);
        Assert.Equal(3, stopOut.BarsHeld);
        Assert.Equal("Chased intraday spike.", stopOut.Thesis);
        Assert.Equal("Failure below 95 breaks trend.", stopOut.BearCase);

        var recentWin = Assert.Single(memory.RecentWinners!);
        Assert.Equal("ICT", recentWin.Ticker);
        Assert.Equal(1.94m, recentWin.RealizedNetR);
        Assert.Equal("WIN_TARGET", recentWin.OutcomeStatus);
        Assert.Equal("Tight base breakout above 100.", recentWin.Thesis);

        // No promoted model exists in this ledger, so no factor can claim to be learned.
        Assert.Empty(memory.TopFactors);
    }

    [Fact]
    public async Task BuildDeskMemoryAsync_is_empty_and_honest_before_the_first_pick()
    {
        var memory = await new SignalOutcomeService(new FakeSignalRepository())
            .BuildDeskMemoryAsync(SignalHorizon.MONTH);

        Assert.Equal("MONTH", memory.Horizon);
        Assert.Equal(0, memory.ResolvedCount);
        Assert.Empty(memory.BestSectors);
        Assert.Empty(memory.WorstSectors);
        Assert.Empty(memory.RecentStopOuts);
    }

    [Fact]
    public async Task BuildStopOutCooldownAsync_holds_a_stopped_out_name_for_the_books_entry_window()
    {
        // ICT stopped out on Tuesday 24 Nov. The WEEK book waits its own entry window — three
        // sessions — so the name is refused on 25 and 27 Nov and free again on 30 Nov.
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                BuildGradedItem(
                    "ICT",
                    0.5m,
                    SignalOutcomeStatus.LOSS_STOP,
                    -1m,
                    EdgeVerdict.TRADE,
                    new DateOnly(2026, 11, 24))
            }
        });

        var service = new SignalOutcomeService(repository);

        var nextSession = await service.BuildStopOutCooldownAsync(
            SignalHorizon.WEEK,
            new DateOnly(2026, 11, 25),
            sessions: 3);
        Assert.True(nextSession.TryGetValue("ICT", out var stoppedOn));
        Assert.Equal(new DateOnly(2026, 11, 24), stoppedOn);

        var twoSessionsLater = await service.BuildStopOutCooldownAsync(
            SignalHorizon.WEEK,
            new DateOnly(2026, 11, 27),
            sessions: 3);
        Assert.True(twoSessionsLater.ContainsKey("ICT"));

        // Three sessions have elapsed: the plan's own patience has run out and the name is tradeable.
        var afterWindow = await service.BuildStopOutCooldownAsync(
            SignalHorizon.WEEK,
            new DateOnly(2026, 11, 30),
            sessions: 3);
        Assert.Empty(afterWindow);
    }

    [Fact]
    public async Task BuildStopOutCooldownAsync_ignores_other_books_and_everything_that_is_not_a_graded_stop_out()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                BuildGradedItem("ICT", 0.5m, SignalOutcomeStatus.LOSS_STOP, -1m, EdgeVerdict.TRADE, RunDate.AddDays(1)),
                BuildGradedItem("AC", 0.5m, SignalOutcomeStatus.WIN_TARGET, 1.9m, EdgeVerdict.TRADE, RunDate.AddDays(1)),
                BuildGradedItem("SM", 0.5m, SignalOutcomeStatus.EXPIRED_LOSS, -0.2m, EdgeVerdict.SMALL_SIZE, RunDate.AddDays(1)),
                BuildUnfilledItem("CBC", 0.5m, EdgeVerdict.SMALL_SIZE, RunDate.AddDays(1)),
                BuildItem()
            }
        });

        var service = new SignalOutcomeService(repository);
        var runDate = RunDate.AddDays(2);

        var week = await service.BuildStopOutCooldownAsync(SignalHorizon.WEEK, runDate, sessions: 3);
        Assert.Equal(new[] { "ICT" }, week.Keys.ToArray());

        // A stop-out in the WEEK book says nothing about the DAY mandate: the books are separate bets.
        var day = await service.BuildStopOutCooldownAsync(SignalHorizon.DAY, runDate, sessions: 1);
        Assert.Empty(day);

        // A horizon that asks for no patience gets no cooldown, so the rule can never become an
        // accidental permanent ban.
        var disabled = await service.BuildStopOutCooldownAsync(SignalHorizon.WEEK, runDate, sessions: 0);
        Assert.Empty(disabled);
    }

    [Fact]
    public async Task BuildStopOutCooldownAsync_dates_the_wait_from_the_most_recent_stop_out()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                BuildGradedItem("ICT", 0.5m, SignalOutcomeStatus.LOSS_STOP, -1m, EdgeVerdict.TRADE, new DateOnly(2026, 11, 24)),
                BuildGradedItem("ICT", 0.5m, SignalOutcomeStatus.LOSS_STOP, -1m, EdgeVerdict.TRADE, new DateOnly(2026, 11, 25))
            }
        });

        var cooldown = await new SignalOutcomeService(repository)
            .BuildStopOutCooldownAsync(SignalHorizon.WEEK, new DateOnly(2026, 11, 26), sessions: 3);

        // Re-entering a name that keeps stopping out restarts the wait; it does not inherit the
        // earlier, almost-expired one.
        Assert.Equal(new DateOnly(2026, 11, 25), cooldown["ICT"]);
    }

    [Fact]
    public async Task EvaluateLiveDriftAsync_halts_a_promoted_book_whose_rolling_expectancy_turned_negative()
    {
        var repository = new FakeSignalRepository();
        repository.TrainedModel = BuildActiveModel();
        repository.Runs.Add(BuildRunWithLosses(15));

        var drift = await new SignalOutcomeService(repository).EvaluateLiveDriftAsync(SignalHorizon.WEEK);

        Assert.Equal(LiveDriftStatus.HALTED, drift.Status);
        Assert.Equal(15, drift.GradedPicks);
        Assert.Equal(0m, drift.RealizedWinRate);
        Assert.Equal(0.50m, drift.ExpectedWinRate);
        Assert.Equal(-1m, drift.RollingExpectancyR);
        Assert.Equal(0.60m, drift.BaselineExpectancyR);

        // Positive gaps mean the live book is behind the record it was promoted on.
        Assert.Equal(50m, drift.WinRateGapPct);
        Assert.Equal(1.60m, drift.ExpectancyGapR);
        Assert.Contains("HALTED", drift.Reason, StringComparison.Ordinal);

        // The verdict is persisted, because the release hysteresis has to survive a restart.
        var saved = Assert.Single(repository.SavedModels);
        Assert.Equal(LiveDriftStatus.HALTED, saved.LiveDrift);
        Assert.Equal(15, saved.LiveDriftGradedPicks);
    }

    [Fact]
    public async Task EvaluateLiveDriftAsync_leaves_a_prior_priced_book_unthrottled()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(BuildRunWithLosses(15));

        var drift = await new SignalOutcomeService(repository).EvaluateLiveDriftAsync(SignalHorizon.WEEK);

        // No promoted model means no promoted record to drift from: the prior is priced by the
        // structural odds and corrected by the calibration offset, so nothing is throttled.
        Assert.Equal(LiveDriftStatus.STABLE, drift.Status);
        Assert.Equal(15, drift.GradedPicks);
        Assert.Null(drift.Reason);
        Assert.Empty(repository.SavedModels);
    }

    [Fact]
    public async Task EvaluateLiveDriftAsync_reads_only_the_most_recent_graded_window()
    {
        var repository = new FakeSignalRepository();
        repository.TrainedModel = BuildActiveModel();
        repository.Runs.Add(BuildRunWithLosses(40));

        var drift = await new SignalOutcomeService(repository).EvaluateLiveDriftAsync(SignalHorizon.WEEK);

        Assert.Equal(LiveDriftSnapshot.WindowPicks, drift.GradedPicks);
        Assert.Equal(LiveDriftStatus.HALTED, drift.Status);
    }

    [Fact]
    public async Task BuildScorecardAsync_reports_a_perfect_rank_agreement_when_the_model_follows_the_screen()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                BuildQuantItem("AAA", rank: 1, quantRank: 1, SignalOutcomeStatus.WIN_TARGET, 1.5m),
                BuildQuantItem("BBB", rank: 2, quantRank: 2, SignalOutcomeStatus.LOSS_STOP, -1m),
                BuildQuantItem("CCC", rank: 3, quantRank: 3, SignalOutcomeStatus.WIN_TARGET, 2m)
            }
        });

        var scorecard = await new SignalOutcomeService(repository).BuildScorecardAsync(SignalHorizon.WEEK);

        var quality = scorecard.RankingQuality;
        Assert.NotNull(quality);
        Assert.Equal(1, quality!.RunsMeasured);
        Assert.Equal(3, quality.PicksWithQuantRank);
        Assert.Equal(1m, quality.MeanSpearmanRho);
        Assert.Equal(3, quality.ModelTop3Resolved);
        Assert.Equal(3, quality.QuantTop3Resolved);
        Assert.Equal(0.6667m, quality.ModelTop3WinRate);
        Assert.Equal(0.8333m, quality.ModelTop3AverageRealizedNetR);
    }

    [Fact]
    public async Task BuildScorecardAsync_shows_when_the_models_top_three_beat_the_screens_top_three()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                // The model promoted AAA and CCC, which are mid-table in the quant ordering,
                // and pushed the screen's second-best name (DDD) to the bottom.
                BuildQuantItem("AAA", rank: 1, quantRank: 5, SignalOutcomeStatus.WIN_TARGET, 1.5m),
                BuildQuantItem("BBB", rank: 2, quantRank: 1, SignalOutcomeStatus.LOSS_STOP, -1m),
                BuildQuantItem("CCC", rank: 3, quantRank: 6, SignalOutcomeStatus.WIN_TARGET, 2m),
                BuildQuantItem("DDD", rank: 4, quantRank: 2, SignalOutcomeStatus.LOSS_STOP, -1m)
            }
        });

        var scorecard = await new SignalOutcomeService(repository).BuildScorecardAsync(SignalHorizon.WEEK);

        var quality = scorecard.RankingQuality;
        Assert.NotNull(quality);
        Assert.Equal(0m, quality!.MeanSpearmanRho);
        Assert.Equal(3, quality.ModelTop3Resolved);
        Assert.Equal(0.6667m, quality.ModelTop3WinRate);
        Assert.Equal(0.8333m, quality.ModelTop3AverageRealizedNetR);

        // Quant's top three of the names the model actually picked: BBB and DDD only — neither
        // of the screen's best two names paid, so the screen's own top three would have lost.
        Assert.Equal(2, quality.QuantTop3Resolved);
        Assert.Equal(0m, quality.QuantTop3WinRate);
        Assert.Equal(-1m, quality.QuantTop3AverageRealizedNetR);
    }

    [Fact]
    public async Task BuildScorecardAsync_omits_the_ranking_read_when_no_run_stored_a_quant_rank()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                BuildGradedItem("ICT", 0.55m, SignalOutcomeStatus.WIN_TARGET, 1.5m, EdgeVerdict.TRADE, RunDate.AddDays(3))
            }
        });

        var scorecard = await new SignalOutcomeService(repository).BuildScorecardAsync(SignalHorizon.WEEK);

        Assert.Null(scorecard.RankingQuality);
    }

    [Fact]
    public void ResolveItem_ratchets_stop_after_one_r_and_trails_ema20_after_one_point_five_r()
    {
        var breakEvenItem = BuildItem();
        breakEvenItem.TargetPrice = 115m; // 1R = +5 -> BE trigger at 105
        var breakEvenDay2 = BuildSession(RunDate.AddDays(2), close: 99m, high: 103m, low: 98.5m);
        breakEvenDay2.OpenPrice = 102m;
        var breakEvenSessions = new[]
        {
            BuildSession(RunDate.AddDays(1), close: 106.5m, high: 107m, low: 100m),
            breakEvenDay2
        };

        var breakEvenResolved = SignalOutcomeService.ResolveItem(breakEvenItem, breakEvenSessions, forwardWindowBars: 10);

        Assert.True(breakEvenResolved);
        // Stop moved from PHP 95 (-1R) up to fee-paid break-even after +1R was touched.
        Assert.True(breakEvenItem.RealizedNetR >= 0m, $"Expected fee-paid break-even protection >= 0R, got {breakEvenItem.RealizedNetR}");

        var trailingItem = BuildItem();
        trailingItem.TargetPrice = 120m; // +1.5R net trigger (~PHP 109.3)
        var session1 = BuildSession(RunDate.AddDays(1), close: 111m, high: 112m, low: 100m);
        session1.Ema20 = 105m;
        var session2 = BuildSession(RunDate.AddDays(2), close: 104.5m, high: 107m, low: 103.5m);
        session2.OpenPrice = 106m;
        session2.Ema20 = 105m;

        var trailingResolved = SignalOutcomeService.ResolveItem(trailingItem, new[] { session1, session2 }, forwardWindowBars: 10);

        Assert.True(trailingResolved);
        Assert.Equal(SignalOutcomeStatus.EXPIRED_WIN, trailingItem.OutcomeStatus);
        Assert.True(trailingItem.RealizedNetR > 0.5m, $"Expected positive trailed R, got {trailingItem.RealizedNetR}");
    }

    [Fact]
    public void ResolveItem_records_a_deterministic_cause_for_every_resolution()
    {
        var target = BuildItem();
        Assert.True(SignalOutcomeService.ResolveItem(
            target,
            new[]
            {
                BuildSession(RunDate.AddDays(1), close: 101m, high: 101.5m, low: 99.8m),
                BuildSession(RunDate.AddDays(2), close: 110m, high: 111m, low: 105m)
            },
            forwardWindowBars: 10));
        Assert.Equal(SignalOutcomeCause.TARGET_HIT, target.OutcomeCause);

        var unfilled = BuildItem();
        Assert.True(SignalOutcomeService.ResolveItem(
            unfilled,
            new[] { BuildSession(RunDate.AddDays(1), close: 105m, high: 106m, low: 103m) },
            forwardWindowBars: 2,
            maxEntryWaitBars: 1));
        Assert.Equal(SignalOutcomeCause.UNFILLED, unfilled.OutcomeCause);

        var expiry = BuildItem();
        Assert.True(SignalOutcomeService.ResolveItem(
            expiry,
            Enumerable.Range(1, 3)
                .Select(offset => BuildSession(RunDate.AddDays(offset), close: 101m, high: 101.5m, low: 99.8m))
                .ToList(),
            forwardWindowBars: 3));
        Assert.Equal(SignalOutcomeCause.EXPIRY_PROFIT, expiry.OutcomeCause);

        var gap = BuildItem();
        Assert.True(SignalOutcomeService.ResolveItem(
            gap,
            new[]
            {
                BuildSession(RunDate.AddDays(1), close: 101m, high: 101.5m, low: 99.8m),
                new StockDailyMetric
                {
                    TradeDate = RunDate.AddDays(2),
                    Ticker = "ICT",
                    OpenPrice = 91m,
                    HighPrice = 92m,
                    LowPrice = 90m,
                    ClosePrice = 91m
                }
            },
            forwardWindowBars: 10));
        Assert.Equal(SignalOutcomeCause.GAP_THROUGH_STOP, gap.OutcomeCause);
    }

    [Fact]
    public void ResolveItem_calls_a_stop_inside_the_horizons_atr_floor_too_tight()
    {
        // Stop 98.00 puts only PHP 2.00 at risk where the WEEK profile's 2.0 × ATR14 floor wants
        // PHP 5.00: ordinary noise could take this stop out, and the resolver says so.
        var item = BuildItem();
        item.StopLoss = 98m;

        // The session opens above the stop and dips through it, so the fill is the stop's own price
        // and the loss is not a gap — which is what lets the sizing rule speak.
        var day2 = BuildSession(RunDate.AddDays(2), close: 97m, high: 99m, low: 96.8m);
        day2.OpenPrice = 99m;

        var resolved = SignalOutcomeService.ResolveItem(
            item,
            new[] { BuildSession(RunDate.AddDays(1), close: 100.5m, high: 101m, low: 99.5m), day2 },
            forwardWindowBars: 10,
            diagnosis: new SignalDiagnosisContext(AtrAtIssue: 2.5m, AtrStopMultiplier: 2.0m));

        Assert.True(resolved);
        Assert.Equal(SignalOutcomeStatus.LOSS_STOP, item.OutcomeStatus);
        Assert.Equal(SignalOutcomeCause.STOP_TOO_TIGHT, item.OutcomeCause);
    }

    [Fact]
    public void ResolveItem_calls_a_trap_filed_after_entry_a_screening_miss()
    {
        var item = BuildItem();

        // Opens above the stop and closes through it: a stop-out, not a gap, so the trap rule runs.
        var day2 = BuildSession(RunDate.AddDays(2), close: 94.5m, high: 99.5m, low: 94m);
        day2.OpenPrice = 99m;

        var resolved = SignalOutcomeService.ResolveItem(
            item,
            new[] { BuildSession(RunDate.AddDays(1), close: 100.5m, high: 101m, low: 99.5m), day2 },
            forwardWindowBars: 10,
            diagnosis: new SignalDiagnosisContext(HardTrapFilingDates: new[] { RunDate.AddDays(2) }));

        Assert.True(resolved);
        Assert.Equal(SignalOutcomeStatus.LOSS_STOP, item.OutcomeStatus);
        Assert.Equal(SignalOutcomeCause.TRAP_FILED_AFTER_ENTRY, item.OutcomeCause);
    }

    [Fact]
    public async Task BuildScorecardAsync_reads_the_book_as_causes_and_grades_the_forecast_against_profitability()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                WithCause(
                    BuildGradedItem("WON", 0.60m, SignalOutcomeStatus.WIN_TARGET, 1.94m, EdgeVerdict.TRADE, RunDate.AddDays(2)),
                    SignalOutcomeCause.TARGET_HIT),
                // A managed exit: it paid, so the forecast was right — but it never touched the target.
                WithCause(
                    BuildGradedItem("TRAIL", 0.55m, SignalOutcomeStatus.EXPIRED_WIN, 0.40m, EdgeVerdict.TRADE, RunDate.AddDays(3)),
                    SignalOutcomeCause.TRAIL_EXIT_PROFIT),
                WithCause(
                    BuildGradedItem("GAP", 0.50m, SignalOutcomeStatus.LOSS_STOP, -1.40m, EdgeVerdict.SMALL_SIZE, RunDate.AddDays(4)),
                    SignalOutcomeCause.GAP_THROUGH_STOP),
                // Never filled: no realized R, so it must appear in no statistic at all.
                BuildUnfilledItem("NEVER", 0.50m, EdgeVerdict.TRADE, RunDate.AddDays(3))
            }
        });

        var scorecard = await new SignalOutcomeService(repository).BuildScorecardAsync(SignalHorizon.WEEK);

        Assert.Equal(4, scorecard.TotalPicks);
        Assert.Equal(3, scorecard.ResolvedCount);
        Assert.Equal(0.6667m, scorecard.WinRate);

        var causes = scorecard.OutcomeCauses;
        Assert.NotNull(causes);
        Assert.Equal(3, causes!.Count);
        // Worst total realized R first: the gap is the biggest destroyer in this book.
        Assert.Equal(nameof(SignalOutcomeCause.GAP_THROUGH_STOP), causes[0].Cause);
        Assert.Equal(-1.40m, causes[0].TotalRealizedNetR);
        Assert.Equal(nameof(SignalOutcomeCause.TARGET_HIT), causes[2].Cause);

        var reliability = scorecard.Reliability;
        Assert.NotNull(reliability);
        Assert.Equal(3, reliability!.ForecastedCount);

        // (0.6−1)² + (0.55−1)² + (0.5−0)² over three picks.
        Assert.Equal(0.2042m, reliability.ProfitBrierScore);

        // Only the target hit and the stop-out were decided by a barrier; the managed exit is censored.
        Assert.Equal(2, reliability.BarrierResolvedCount);
        Assert.Equal(0.205m, reliability.TargetBrierScore);

        Assert.Equal(15m, reliability.ExpectedCalibrationErrorPct);
        Assert.Equal(0.6667m, reliability.RealizedWinRate);
        Assert.InRange(reliability.RealizedWinRateLowerBoundPct, 20m, 21m);
        Assert.InRange(reliability.RealizedWinRateUpperBoundPct, 93m, 94.5m);

        // One of the two wins never reached the target.
        Assert.Equal(50m, reliability.ManagedExitSharePct);
    }

    private static SignalItem WithCause(SignalItem item, SignalOutcomeCause cause)
    {
        item.OutcomeCause = cause;
        return item;
    }

    private static SignalItem BuildQuantItem(
        string ticker,
        int rank,
        int quantRank,
        SignalOutcomeStatus status,
        decimal realizedNetR)
    {
        var item = BuildGradedItem(ticker, 0.55m, status, realizedNetR, EdgeVerdict.TRADE, RunDate.AddDays(3));
        item.Rank = rank;
        item.QuantRank = quantRank;
        item.QuantPreScore = 100 - quantRank;
        return item;
    }

    private static TrainedHorizonModel BuildActiveModel() => new()
    {
        Horizon = SignalHorizon.WEEK,
        TrainedAtUtc = DateTime.UtcNow,
        ValidationWinRate = 0.50m,
        ValidationExpectancyR = 0.60m,
        IsActive = true,
        LiveDrift = LiveDriftStatus.STABLE
    };

    private static SignalRun BuildRunWithLosses(int count) => new()
    {
        Id = 1,
        RunDate = RunDate,
        Horizon = SignalHorizon.WEEK,
        CreatedAtUtc = DateTime.UtcNow,
        Items = Enumerable.Range(0, count)
            .Select(index => BuildGradedItem(
                $"LOSER{index}",
                0.5m,
                SignalOutcomeStatus.LOSS_STOP,
                -1m,
                EdgeVerdict.TRADE,
                RunDate.AddDays(index + 1)))
            .ToList()
    };

    [Fact]
    public void ResolveFunnelEntry_grades_a_refused_name_with_the_same_ladder_as_a_pick()
    {
        // The control group has to be measured by the pick resolver itself. Same plan, same forward
        // bars, same exit rules — otherwise a difference between picked and refused is arithmetic.
        var item = BuildItem();
        var entry = new SignalFunnelEntry
        {
            Ticker = item.Ticker,
            ReferenceEntryPrice = item.EntryPrice,
            ReferenceStopLoss = item.StopLoss,
            ReferenceTargetPrice = item.TargetPrice
        };

        var forward = new List<StockDailyMetric>
        {
            BuildSession(RunDate.AddDays(1), close: 101m, high: 101.5m, low: 99.8m),
            BuildSession(RunDate.AddDays(2), close: 110m, high: 111m, low: 105m)
        };

        Assert.True(SignalOutcomeService.ResolveItem(item, forward, forwardWindowBars: 10));
        Assert.True(SignalOutcomeService.ResolveFunnelEntry(entry, forward, forwardWindowBars: 10));

        Assert.Equal(item.OutcomeStatus, entry.OutcomeStatus);
        Assert.Equal(item.OutcomeDate, entry.OutcomeDate);
        Assert.Equal(item.OutcomeExitPrice, entry.OutcomeExitPrice);
        Assert.Equal(item.RealizedNetR, entry.RealizedNetR);
        Assert.Equal(item.BarsHeld, entry.BarsHeld);
        Assert.Equal(item.OutcomeCause, entry.OutcomeCause);
        Assert.Equal(SignalOutcomeStatus.WIN_TARGET, entry.OutcomeStatus);
    }

    [Fact]
    public void ResolveFunnelEntry_leaves_a_row_without_a_reference_plan_open()
    {
        var entry = new SignalFunnelEntry { Ticker = "ICT", ReferenceEntryPrice = null };
        var forward = new List<StockDailyMetric> { BuildSession(RunDate.AddDays(1), 110m, 111m, 105m) };

        Assert.False(SignalOutcomeService.ResolveFunnelEntry(entry, forward, forwardWindowBars: 10));
        Assert.Equal(SignalOutcomeStatus.OPEN, entry.OutcomeStatus);
        Assert.Null(entry.RealizedNetR);
    }

    [Fact]
    public async Task ResolveOpenSignalsAsync_grades_open_funnel_rows_without_counting_them_as_picks()
    {
        var repository = new FakeSignalRepository();
        var run = new SignalRun { RunDate = RunDate, Horizon = SignalHorizon.WEEK };
        run.Funnel.Add(new SignalFunnelEntry
        {
            Ticker = "ICT",
            ReferenceEntryPrice = 100m,
            ReferenceStopLoss = 95m,
            ReferenceTargetPrice = 110m,
            ReferenceNetRiskReward = 2m
        });
        // A row the desk could never have priced stays OPEN forever and is excluded from the ledger.
        run.Funnel.Add(new SignalFunnelEntry { Ticker = "NOATR" });
        repository.Runs.Add(run);

        repository.Metrics.Add(BuildSession(RunDate, 100m, 100.5m, 99.5m));
        repository.Metrics.Add(BuildSession(RunDate.AddDays(1), close: 101m, high: 101.5m, low: 99.8m));
        repository.Metrics.Add(BuildSession(RunDate.AddDays(2), close: 110m, high: 111m, low: 105m));

        var graded = await new SignalOutcomeService(repository).ResolveOpenSignalsAsync(SignalHorizon.WEEK);

        // The return value counts picks only: a funnel row is never a bet.
        Assert.Equal(0, graded);
        Assert.Empty(repository.Updated);

        var row = Assert.Single(repository.UpdatedFunnel);
        Assert.Equal("ICT", row.Ticker);
        Assert.Equal(SignalOutcomeStatus.WIN_TARGET, row.OutcomeStatus);
        Assert.Equal(1.6349m, row.RealizedNetR);
        Assert.Equal(2, row.BarsHeld);
    }

    [Fact]
    public async Task BuildFunnelAuditAsync_grades_each_cohort_and_leaves_the_scorecard_headline_alone()
    {
        var repository = new FakeSignalRepository();
        var run = new SignalRun { RunDate = RunDate, Horizon = SignalHorizon.WEEK };
        run.Funnel.Add(BuildFunnelRow(
            "PICK",
            ScreenDisposition.PICKED,
            9_000_000m,
            SignalOutcomeStatus.WIN_TARGET,
            1.63m));
        run.Funnel.Add(BuildFunnelRow(
            "RANKED",
            ScreenDisposition.CANDIDATE_NOT_PICKED,
            9_000_000m,
            SignalOutcomeStatus.LOSS_STOP,
            -1m));
        run.Funnel.Add(BuildFunnelRow(
            "THIN",
            ScreenDisposition.EXCLUDED_LIQUIDITY,
            2_000_000m,
            SignalOutcomeStatus.LOSS_STOP,
            -1m));
        // No usable ATR on the run date, so the desk could never have priced it: unfilled, not a loss.
        run.Funnel.Add(BuildFunnelRow(
            "NOATR",
            ScreenDisposition.EXCLUDED_HARD_TRAP,
            9_000_000m,
            SignalOutcomeStatus.UNFILLED,
            null,
            withPlan: false));
        repository.Runs.Add(run);

        var service = new SignalOutcomeService(repository);
        var audit = await service.BuildFunnelAuditAsync(SignalHorizon.WEEK);
        var scorecard = await service.BuildScorecardAsync(SignalHorizon.WEEK);

        Assert.Equal("WEEK", audit.Horizon);
        Assert.Equal(1, audit.RunCount);
        Assert.Equal(4, audit.TotalEvaluated);
        Assert.Equal(3, audit.TotalWithReferencePlan);
        Assert.Equal(3, audit.TotalGraded);
        Assert.Equal(0, audit.TotalOpen);

        var picked = audit.PickedCohort;
        Assert.Equal(1, picked.EvaluatedCount);
        Assert.Equal(1, picked.GradedCount);
        Assert.Equal(1m, picked.WinRate);
        Assert.Equal(1.63m, picked.AverageRealizedNetR);

        var candidateNotPicked = audit.CandidateNotPickedCohort;
        Assert.Equal(1, candidateNotPicked.EvaluatedCount);
        Assert.Equal(0m, candidateNotPicked.WinRate);
        Assert.Equal(-1m, candidateNotPicked.AverageRealizedNetR);

        var excluded = audit.ExcludedCohort;
        Assert.Equal(2, excluded.EvaluatedCount);
        Assert.Equal(1, excluded.GradedCount);
        Assert.Equal(1, excluded.UnfilledCount);
        Assert.Equal(-1m, excluded.TotalRealizedNetR);

        // The funnel is a control group, not a ledger: none of it may reach the published record.
        Assert.Equal(0, scorecard.TotalPicks);
        Assert.Equal(0, scorecard.ResolvedCount);
        Assert.Equal(0m, scorecard.WinRate);
        Assert.Null(scorecard.ActionableRecord);
    }

    [Fact]
    public async Task BuildFunnelAuditAsync_bands_the_names_by_turnover_so_the_floor_can_be_retested()
    {
        var repository = new FakeSignalRepository();
        var run = new SignalRun { RunDate = RunDate, Horizon = SignalHorizon.WEEK };
        // Two winners under the floor and a loser above it: the band read exists so the PHP 5M
        // threshold can be argued with evidence instead of faith.
        run.Funnel.Add(BuildFunnelRow("A", ScreenDisposition.EXCLUDED_LIQUIDITY, 600_000m, SignalOutcomeStatus.WIN_TARGET, 1.5m));
        run.Funnel.Add(BuildFunnelRow("B", ScreenDisposition.EXCLUDED_LIQUIDITY, 2_000_000m, SignalOutcomeStatus.WIN_TARGET, 1.5m));
        run.Funnel.Add(BuildFunnelRow("C", ScreenDisposition.EXCLUDED_LIQUIDITY, 4_000_000m, SignalOutcomeStatus.LOSS_STOP, -1m));
        run.Funnel.Add(BuildFunnelRow("D", ScreenDisposition.PICKED, 30_000_000m, SignalOutcomeStatus.LOSS_STOP, -1m));
        // A fat average on a thin median: the floor demands both clear PHP 5M, so this name belongs
        // to the band its median puts it in, which is exactly the band the floor rejects today.
        run.Funnel.Add(BuildFunnelRow(
            "E",
            ScreenDisposition.EXCLUDED_LIQUIDITY,
            30_000_000m,
            SignalOutcomeStatus.WIN_TARGET,
            1.5m,
            medianTurnover20dPhp: 3_000_000m));
        repository.Runs.Add(run);

        var audit = await new SignalOutcomeService(repository).BuildFunnelAuditAsync(SignalHorizon.WEEK);

        Assert.Equal(
            new[] { "< ₱1M", "₱1M–₱3M", "₱3M–₱5M", "≥ ₱5M" },
            audit.LiquidityFloorSensitivity.Select(bucket => bucket.BucketLabel));

        Assert.Equal(1, audit.LiquidityFloorSensitivity[0].EvaluatedCount);
        Assert.Equal(1, audit.LiquidityFloorSensitivity[1].EvaluatedCount);

        var nearFloor = audit.LiquidityFloorSensitivity[2];
        Assert.Equal(2, nearFloor.EvaluatedCount);
        Assert.Equal(2, nearFloor.GradedCount);
        Assert.Equal(0.5m, nearFloor.WinRate);
        Assert.Equal(0.25m, nearFloor.AverageRealizedNetR);

        var liquid = audit.LiquidityFloorSensitivity[3];
        Assert.Equal(1, liquid.EvaluatedCount);
        Assert.Equal(0m, liquid.WinRate);
        Assert.Equal(-1m, liquid.AverageRealizedNetR);
    }

    [Fact]
    public async Task BuildFunnelAuditAsync_names_the_worst_avoided_loss_and_the_best_missed_winner()
    {
        var repository = new FakeSignalRepository();
        var run = new SignalRun { RunDate = RunDate, Horizon = SignalHorizon.WEEK };
        run.Funnel.Add(BuildFunnelRow("SMALL", ScreenDisposition.EXCLUDED_RANK_CAP, 9_000_000m, SignalOutcomeStatus.LOSS_STOP, -0.4m));
        run.Funnel.Add(BuildFunnelRow("DEEP", ScreenDisposition.EXCLUDED_LIQUIDITY, 9_000_000m, SignalOutcomeStatus.LOSS_STOP, -2.5m));
        run.Funnel.Add(BuildFunnelRow("RUNAWAY", ScreenDisposition.CANDIDATE_NOT_PICKED, 9_000_000m, SignalOutcomeStatus.WIN_TARGET, 3.1m));
        run.Funnel.Add(BuildFunnelRow("CREEP", ScreenDisposition.MODEL_DISCARDED_NET_RR, 9_000_000m, SignalOutcomeStatus.EXPIRED_WIN, 0.2m));
        // The desk actually held this one, so its -5R is a loss it booked, never an avoided one.
        run.Funnel.Add(BuildFunnelRow("HELD", ScreenDisposition.PICKED, 9_000_000m, SignalOutcomeStatus.LOSS_STOP, -5m));
        repository.Runs.Add(run);

        var audit = await new SignalOutcomeService(repository).BuildFunnelAuditAsync(SignalHorizon.WEEK);

        Assert.Equal(new[] { "DEEP", "SMALL" }, audit.BiggestAvoidedLosses.Select(row => row.Ticker));
        Assert.Equal(new[] { "RUNAWAY", "CREEP" }, audit.BiggestMissedWinners.Select(row => row.Ticker));

        var worst = audit.BiggestAvoidedLosses[0];
        Assert.Equal(-2.5m, worst.RealizedNetR);
        Assert.Equal("EXCLUDED_LIQUIDITY", worst.Disposition);
        Assert.Equal(RunDate, worst.RunDate);
        Assert.Equal("LOSS_STOP", worst.OutcomeStatus);
        Assert.Equal("STOP_BREACH", worst.OutcomeCause);
        Assert.Contains("turnover", worst.Reason);
    }

    [Fact]
    public async Task BuildFunnelAuditAsync_reports_an_empty_funnel_without_dividing_by_zero()
    {
        var repository = new FakeSignalRepository();
        repository.Runs.Add(new SignalRun { RunDate = RunDate, Horizon = SignalHorizon.WEEK });

        var audit = await new SignalOutcomeService(repository).BuildFunnelAuditAsync(SignalHorizon.WEEK);

        Assert.Equal(1, audit.RunCount);
        Assert.Equal(0, audit.TotalEvaluated);
        Assert.Equal(0, audit.TotalGraded);
        Assert.Equal(0m, audit.PickedCohort.WinRate);
        Assert.Equal(0m, audit.ExcludedCohort.AverageRealizedNetR);
        Assert.Empty(audit.ByDisposition);
        Assert.Empty(audit.BiggestAvoidedLosses);
        Assert.Empty(audit.BiggestMissedWinners);

        // The bands are still published, so the reader sees an empty universe rather than silence.
        Assert.Equal(4, audit.LiquidityFloorSensitivity.Count);
        Assert.All(audit.LiquidityFloorSensitivity, bucket => Assert.Equal(0, bucket.EvaluatedCount));
    }

    [Fact]
    public async Task BuildFunnelAuditAsync_collapses_repeated_refusals_into_the_three_commonest_reasons()
    {
        var repository = new FakeSignalRepository();
        var run = new SignalRun { RunDate = RunDate, Horizon = SignalHorizon.WEEK };
        run.Funnel.Add(BuildFunnelRow("A", ScreenDisposition.EXCLUDED_LIQUIDITY, 1_000_000m, SignalOutcomeStatus.OPEN, null, "only 4 of the last 20 sessions traded (minimum 16)"));
        run.Funnel.Add(BuildFunnelRow("B", ScreenDisposition.EXCLUDED_LIQUIDITY, 1_000_000m, SignalOutcomeStatus.OPEN, null, "only 4 of the last 20 sessions traded (minimum 16)"));
        run.Funnel.Add(BuildFunnelRow("C", ScreenDisposition.EXCLUDED_LIQUIDITY, 1_000_000m, SignalOutcomeStatus.OPEN, null, "median 20-day turnover is below the PHP 5,000,000 floor"));
        run.Funnel.Add(BuildFunnelRow("D", ScreenDisposition.EXCLUDED_LIQUIDITY, 1_000_000m, SignalOutcomeStatus.OPEN, null, "scored outside the 25-name candidate cap"));
        run.Funnel.Add(BuildFunnelRow("E", ScreenDisposition.EXCLUDED_LIQUIDITY, 1_000_000m, SignalOutcomeStatus.OPEN, null, "carries a hard trap: rights offering"));
        repository.Runs.Add(run);

        var audit = await new SignalOutcomeService(repository).BuildFunnelAuditAsync(SignalHorizon.WEEK);

        var liquidity = Assert.Single(audit.ByDisposition);
        Assert.Equal("EXCLUDED_LIQUIDITY", liquidity.Disposition);
        Assert.Equal(5, liquidity.EvaluatedCount);
        Assert.Equal(5, liquidity.OpenCount);
        Assert.Equal(0, liquidity.GradedCount);

        // Four distinct reasons, three published, the twice-repeated one first.
        Assert.Equal(3, liquidity.TopReasons.Count);
        Assert.Equal("only 4 of the last 20 sessions traded (minimum 16)", liquidity.TopReasons[0]);
    }

    [Fact]
    public async Task BuildScorecard_and_DeskMemory_measure_funnel_quant_top3_and_skipped_feedback_without_leaking_kpis()
    {
        var repository = new FakeSignalRepository();
        var picked = BuildGradedItem("ICT", 0.45m, SignalOutcomeStatus.LOSS_STOP, -1.0m, EdgeVerdict.SMALL_SIZE, RunDate.AddDays(2));
        picked.Rank = 1;
        picked.QuantRank = 4;

        var skippedTop1 = BuildFunnelRow("BDO", ScreenDisposition.CANDIDATE_NOT_PICKED, 50_000_000m, SignalOutcomeStatus.WIN_TARGET, 1.50m, "the model did not rank this candidate");
        skippedTop1.QuantRank = 1;
        var skippedTop2 = BuildFunnelRow("ALI", ScreenDisposition.CANDIDATE_NOT_PICKED, 40_000_000m, SignalOutcomeStatus.WIN_TARGET, 2.00m, "the model did not rank this candidate");
        skippedTop2.QuantRank = 2;
        var pickedFunnel = BuildFunnelRow("ICT", ScreenDisposition.PICKED, 60_000_000m, SignalOutcomeStatus.LOSS_STOP, -1.0m, "ranked and published in the book");
        pickedFunnel.QuantRank = 4;

        repository.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            Items = new List<SignalItem> { picked },
            Funnel = new List<SignalFunnelEntry> { pickedFunnel, skippedTop1, skippedTop2 }
        });

        var service = new SignalOutcomeService(repository);
        var scorecard = await service.BuildScorecardAsync(SignalHorizon.WEEK);
        var memory = await service.BuildDeskMemoryAsync(SignalHorizon.WEEK);

        // Scorecard headline KPIs and ActionableRecord stay strictly isolated from funnel rows.
        Assert.Equal(1, scorecard.TotalPicks);
        Assert.Equal(1, scorecard.ResolvedCount);
        Assert.Equal(-1.0m, scorecard.ExpectancyR);
        Assert.Equal(-1.0m, scorecard.ActionableRecord!.AverageRealizedNetR);

        // Funnel-inclusive Quant Top-3 captures skipped #1-#3 quant leaders.
        Assert.NotNull(scorecard.RankingQuality);
        Assert.Equal(2, scorecard.RankingQuality!.FunnelQuantTop3Resolved);
        Assert.Equal(1.0m, scorecard.RankingQuality.FunnelQuantTop3WinRate);
        Assert.Equal(1.75m, scorecard.RankingQuality.FunnelQuantTop3AverageRealizedNetR);

        // Desk memory surfaces skipped-candidate feedback for the LLM prompt.
        Assert.NotNull(memory.FunnelFeedback);
        Assert.Equal(1, memory.FunnelFeedback!.PickedGraded);
        Assert.Equal(-1.00m, memory.FunnelFeedback.PickedAvgR);
        Assert.Equal(2, memory.FunnelFeedback.SkippedGraded);
        Assert.Equal(1.75m, memory.FunnelFeedback.SkippedAvgR);
        Assert.Contains(memory.FunnelFeedback.TopMissedWinners, line => line.Contains("ALI (+2.00R, rank #2)", StringComparison.Ordinal));
    }


    private static SignalItem BuildItem() =>
        new()
        {
            Ticker = "ICT",
            Rank = 1,
            ConvictionScore = 80,
            EntryPrice = 100m,
            StopLoss = 95m,
            TargetPrice = 110m,
            RiskRewardRatio = 2m,
            Thesis = "Breakout on volume.",
            DeviationReason = string.Empty
        };

    /// <summary>
    /// One funnel row for the audit tests: a refused name carries the reason it was refused, the
    /// turnover figures the floor was applied to, and — unless the test says otherwise — the same
    /// reference plan shape a pick would have carried.
    /// </summary>
    private static SignalFunnelEntry BuildFunnelRow(
        string ticker,
        ScreenDisposition disposition,
        decimal turnover20dPhp,
        SignalOutcomeStatus status,
        decimal? realizedNetR,
        string reason = "average 20-day turnover is below the PHP 5,000,000 floor",
        bool withPlan = true,
        decimal? medianTurnover20dPhp = null)
    {
        var entry = new SignalFunnelEntry
        {
            Ticker = ticker,
            Disposition = disposition,
            Reason = reason,
            QuantPreScore = 70,
            QuantRank = disposition == ScreenDisposition.PICKED ? 1 : null,
            AvgTurnover20dPhp = turnover20dPhp,
            MedianTurnover20dPhp = medianTurnover20dPhp ?? turnover20dPhp,
            ActiveTradingDays20d = 20,
            OutcomeStatus = status,
            OutcomeDate = realizedNetR is null ? null : RunDate.AddDays(2),
            RealizedNetR = realizedNetR,
            BarsHeld = realizedNetR is null ? null : 3,
            OutcomeCause = status switch
            {
                SignalOutcomeStatus.WIN_TARGET => SignalOutcomeCause.TARGET_HIT,
                SignalOutcomeStatus.EXPIRED_WIN => SignalOutcomeCause.EXPIRY_PROFIT,
                SignalOutcomeStatus.LOSS_STOP => SignalOutcomeCause.STOP_BREACH,
                _ => SignalOutcomeCause.NONE
            }
        };

        if (withPlan)
        {
            entry.ReferenceEntryPrice = 100m;
            entry.ReferenceStopLoss = 95m;
            entry.ReferenceTargetPrice = 110m;
            entry.ReferenceNetRiskReward = 2m;
        }

        return entry;
    }

    private static SignalItem BuildGradedItem(
        string ticker,
        decimal winProbability,
        SignalOutcomeStatus status,
        decimal realizedNetR,
        EdgeVerdict verdict,
        DateOnly outcomeDate)
    {
        var item = BuildItem();
        item.Ticker = ticker;
        item.WinProbability = winProbability;
        item.OutcomeStatus = status;
        item.RealizedNetR = realizedNetR;
        item.OutcomeDate = outcomeDate;
        item.OutcomeExitPrice = status == SignalOutcomeStatus.WIN_TARGET ? 110m : 95m;
        item.BarsHeld = 3;
        item.EdgeVerdict = verdict;
        return item;
    }

    /// <summary>
    /// A pick the tape never filled: the row exists and was published, but it carries no exit
    /// price and no realized R because no position was ever opened.
    /// </summary>
    private static SignalItem BuildUnfilledItem(
        string ticker,
        decimal winProbability,
        EdgeVerdict verdict,
        DateOnly outcomeDate)
    {
        var item = BuildItem();
        item.Ticker = ticker;
        item.WinProbability = winProbability;
        item.OutcomeStatus = SignalOutcomeStatus.UNFILLED;
        item.OutcomeDate = outcomeDate;
        item.OutcomeExitPrice = null;
        item.RealizedNetR = null;
        item.BarsHeld = 10;
        item.EdgeVerdict = verdict;
        return item;
    }

    private static StockDailyMetric BuildSession(DateOnly tradeDate, decimal close, decimal high, decimal low) =>
        new()
        {
            TradeDate = tradeDate,
            Ticker = "ICT",
            CompanyName = "International Container Terminal Services, Inc.",
            Sector = "Industrial",
            ClosePrice = close,
            HighPrice = high,
            LowPrice = low,
            OpenPrice = close,
            ChangePct = 0.5m,
            AvgTurnover20dPhp = 250_000_000m,
            VolumeRatioVs20d = 1.2m,
            Rsi14 = 58m,
            Ema20 = close - 2m,
            Sma50 = close - 5m,
            Sma200 = close - 10m,
            Atr14 = 3m,
            SupportLevel = close - 4m,
            ResistanceLevel = close + 6m,
            QuantPreScore = 80
        };

    private sealed class FakeSignalRepository : ISignalRepository
    {
        public List<SignalRun> Runs { get; } = new();

        public List<StockDailyMetric> Metrics { get; } = new();

        public List<SignalItem> Updated { get; } = new();

        public TrainedHorizonModel? TrainedModel { get; set; }

        public List<TrainedHorizonModel> SavedModels { get; } = new();

        public Task<TrainedHorizonModel?> GetTrainedModelAsync(
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(
                TrainedModel is not null && TrainedModel.Horizon == horizon ? TrainedModel : null);

        public Task SaveTrainedModelAsync(
            TrainedHorizonModel model,
            CancellationToken cancellationToken = default)
        {
            SavedModels.Add(model);
            TrainedModel = model;
            return Task.CompletedTask;
        }

        public Task<DailyMarketSnapshot?> GetSnapshotAsync(
            DateOnly tradeDate,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<DailyMarketSnapshot?> GetLatestSnapshotAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<StockDailyMetric>> GetMetricsAsync(
            DateOnly tradeDate,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<StockDailyMetric?> GetMetricAsync(
            DateOnly tradeDate,
            string ticker,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<DateOnly>> GetSnapshotDatesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<DateOnly>> GetRunDatesAsync(
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<SignalRun?> GetLatestRunAsync(
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<SignalRun?> GetRunAsync(
            DateOnly runDate,
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<SignalRun?> GetPreviousRunAsync(
            DateOnly beforeDate,
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<SignalRun>> GetRunsForTickerAsync(
            string ticker,
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<SignalRun>> GetAllRunsAsync(
            SignalHorizon? horizon = null,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<SignalRun> runs = Runs
                .Where(run => horizon is null || run.Horizon == horizon)
                .ToList();

            return Task.FromResult(runs);
        }

        public Task<IReadOnlyList<StockDailyMetric>> GetMetricsRangeAsync(
            DateOnly fromDate,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<StockDailyMetric> metrics = Metrics
                .Where(metric => metric.TradeDate >= fromDate)
                .OrderBy(metric => metric.TradeDate)
                .ToList();

            return Task.FromResult(metrics);
        }

        public Task UpdateResolvedOutcomesAsync(
            IReadOnlyList<SignalItem> items,
            CancellationToken cancellationToken = default)
        {
            Updated.AddRange(items);
            return Task.CompletedTask;
        }

        public List<SignalFunnelEntry> UpdatedFunnel { get; } = new();

        public Task UpdateResolvedFunnelAsync(
            IReadOnlyList<SignalFunnelEntry> entries,
            CancellationToken cancellationToken = default)
        {
            UpdatedFunnel.AddRange(entries);
            return Task.CompletedTask;
        }

        public Task SaveMarketDataAsync(
            MarketDataBatch batch,
            IReadOnlyList<StockDailyMetric> metrics,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SaveSignalRunAsync(SignalRun run, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
