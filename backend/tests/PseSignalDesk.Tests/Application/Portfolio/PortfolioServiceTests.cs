using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Outcomes;
using PseSignalDesk.Application.Portfolio;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Tests.Application.Portfolio;

/// <summary>
/// The blotter is the only place that may debit cash or move a stop, so every rule it
/// enforces is covered here against an in-memory book: board lots, free cash, the
/// single-position cap, portfolio heat, the exit ladder and the settle arithmetic.
/// </summary>
public sealed class PortfolioServiceTests
{
    [Fact]
    public async Task OpenTradeAsync_debits_the_fee_paid_buy_cost_and_records_the_all_in_risk()
    {
        var portfolio = new FakePortfolioRepository();
        var service = CreateService(portfolio);

        var position = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));

        Assert.Equal("ICT", position.Ticker);
        Assert.Equal(1_000, position.Shares);
        Assert.Equal(100m, position.EntryPrice);
        Assert.Equal(95m, position.CurrentStopLoss);
        Assert.Equal(110m, position.TargetPrice);
        Assert.Equal(100_295m, position.BuyCostPhp);
        Assert.Equal(5_670.25m, position.InitialNetRiskPhp);
        Assert.Equal(899_705m, portfolio.Account.CashBalancePhp);
        Assert.Equal(nameof(PositionActionSignal.HOLD), position.Action);
        Assert.Single(portfolio.Trades);
    }

    [Fact]
    public async Task OpenTradeAsync_rejects_a_quantity_that_is_not_a_whole_board_lot()
    {
        var service = CreateService(new FakePortfolioRepository());

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.OpenTradeAsync(BuildOpenRequest(shares: 105)));

        Assert.Contains("board lots", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenTradeAsync_rejects_an_order_the_free_cash_cannot_fund()
    {
        var portfolio = new FakePortfolioRepository();
        portfolio.Account.CashBalancePhp = 50_000m;
        var service = CreateService(portfolio);

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.OpenTradeAsync(BuildOpenRequest(shares: 500)));

        Assert.Contains("cash balance", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenTradeAsync_rejects_a_position_above_the_single_position_cap()
    {
        var service = CreateService(new FakePortfolioRepository());

        // 2,000 shares at PHP 100.295 all-in is PHP 200,590: just over the 20% cap.
        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.OpenTradeAsync(BuildOpenRequest(shares: 2_000)));

        Assert.Contains("single-position cap", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenTradeAsync_rejects_a_trade_that_breaches_the_portfolio_heat_cap()
    {
        var service = CreateService(new FakePortfolioRepository());

        await service.UpdateSettingsAsync(new PortfolioSettingsUpdateRequest(MaxPortfolioHeatPct: 1m));

        // PHP 100.295 in, PHP 89.6445 out at a PHP 90 stop: PHP 10.6505 per share, i.e. 1.065%.
        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.OpenTradeAsync(BuildOpenRequest(shares: 1_000, stopLoss: 90m)));

        Assert.Contains("portfolio heat", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateStopAsync_moves_the_stop_onto_the_break_even_tick()
    {
        var service = CreateService(new FakePortfolioRepository());
        var opened = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));
        var breakEven = PseBoardLotService.ComputeBreakEvenStopPrice(opened.EntryPrice);

        var updated = await service.UpdateStopAsync(opened.Id, new UpdateStopRequest(breakEven));

        Assert.Equal(breakEven, updated.CurrentStopLoss);
        Assert.Equal(breakEven, updated.BreakEvenStopPrice);
    }

    [Fact]
    public async Task UpdateStopAsync_does_not_report_a_breach_before_any_session_has_printed()
    {
        var service = CreateService(new FakePortfolioRepository());
        var opened = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));
        var breakEven = PseBoardLotService.ComputeBreakEvenStopPrice(opened.EntryPrice);

        var updated = await service.UpdateStopAsync(opened.Id, new UpdateStopRequest(breakEven));

        // With no stored session there is no low to breach: the mark is the entry price, so the
        // desk must not claim a stop-out it never observed.
        Assert.Equal(breakEven, updated.CurrentStopLoss);
        Assert.Equal(nameof(PositionActionSignal.HOLD), updated.Action);
        Assert.Equal(0, updated.SessionsHeld);
    }

    [Fact]
    public async Task UpdateStopAsync_rejects_a_stop_at_or_above_the_target()
    {
        var service = CreateService(new FakePortfolioRepository());
        var opened = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.UpdateStopAsync(opened.Id, new UpdateStopRequest(110m)));

        Assert.Contains("target", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CloseTradeAsync_settles_the_sell_leg_credits_cash_and_records_the_R()
    {
        var portfolio = new FakePortfolioRepository();
        var service = CreateService(portfolio);
        var opened = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));

        var closed = await service.CloseTradeAsync(opened.Id, new CloseTradeRequest(110m));

        Assert.Equal(109_565.50m, closed.SellProceedsPhp);
        Assert.Equal(9_270.50m, closed.RealizedNetPnlPhp);
        Assert.Equal(1.6349m, closed.RealizedNetR);
        Assert.Equal(1_009_270.50m, portfolio.Account.CashBalancePhp);

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.CloseTradeAsync(opened.Id, new CloseTradeRequest(110m)));

        Assert.Contains("already closed", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSummaryAsync_reports_heat_realized_pnl_and_the_equity_curve()
    {
        var service = CreateService(new FakePortfolioRepository());
        var opened = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));
        await service.CloseTradeAsync(opened.Id, new CloseTradeRequest(110m, new DateOnly(2026, 11, 24)));

        var summary = await service.GetSummaryAsync();

        // No stored session has printed since the entry, so the book is cash-only: one
        // settled winner at PHP 1,009,270.50 of equity and 100% win rate.
        Assert.Equal(1_009_270.50m, summary.TotalEquityPhp);
        Assert.Equal(9_270.50m, summary.RealizedNetPnlPhp);
        Assert.Equal(0m, summary.UnrealizedNetPnlPhp);
        Assert.Equal(0, summary.OpenPositions);
        Assert.Equal(1, summary.ClosedTrades);
        Assert.Equal(1m, summary.WinRate);
        Assert.Equal(0m, summary.OpenHeatPct);
        Assert.Single(summary.RealizedEquityCurve);
        Assert.Equal(1_009_270.50m, summary.RealizedEquityCurve[0].EquityPhp);
    }

    [Fact]
    public async Task UpdateSettingsAsync_clamps_percentages_and_resets_cash_on_an_empty_book()
    {
        var service = CreateService(new FakePortfolioRepository());

        var account = await service.UpdateSettingsAsync(new PortfolioSettingsUpdateRequest(
            StartingCapitalPhp: 250_000m,
            MaxRiskPerTradePct: 99m,
            SmallSizeRiskMultiplier: 0.01m,
            MaxPositionPct: 500m,
            MaxPortfolioHeatPct: 0m));

        Assert.Equal(250_000m, account.StartingCapitalPhp);
        Assert.Equal(250_000m, account.CashBalancePhp);
        Assert.Equal(10m, account.MaxRiskPerTradePct);
        Assert.Equal(0.1m, account.SmallSizeRiskMultiplier);
        Assert.Equal(100m, account.MaxPositionPct);
        Assert.Equal(1m, account.MaxPortfolioHeatPct);
    }

    [Fact]
    public async Task UpdateSettingsAsync_clamps_the_pod_shop_dials()
    {
        var service = CreateService(new FakePortfolioRepository());

        var account = await service.UpdateSettingsAsync(new PortfolioSettingsUpdateRequest(
            MaxSectorExposurePct: 2m,
            MaxPositionsPerSector: 42,
            SoftDrawdownThresholdPct: 0.5m,
            HardDrawdownThresholdPct: 0.75m,
            TargetAnnualVolPct: 500m));

        // A 2% sector cap would block every sector on day one, so the floor is 5%; the
        // position count is 1-10 and the volatility target 5-60%.
        Assert.Equal(5m, account.MaxSectorExposurePct);
        Assert.Equal(10, account.MaxPositionsPerSector);
        Assert.Equal(1m, account.SoftDrawdownThresholdPct);
        Assert.Equal(2m, account.HardDrawdownThresholdPct);
        Assert.Equal(60m, account.TargetAnnualVolPct);
    }

    [Fact]
    public async Task UpdateSettingsAsync_rejects_a_hard_drawdown_below_the_soft_one()
    {
        var service = CreateService(new FakePortfolioRepository());

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.UpdateSettingsAsync(new PortfolioSettingsUpdateRequest(
                SoftDrawdownThresholdPct: 15m,
                HardDrawdownThresholdPct: 12m)));

        Assert.Contains("hard drawdown", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateSettingsAsync_rejects_starting_capital_above_the_desk_ceiling()
    {
        // audit A-01: `decimal.MaxValue` was persisted, overflowed the sizing maths and left every
        // later ticket answering 500. The ceiling keeps the account usable instead.
        var portfolio = new FakePortfolioRepository();
        var service = CreateService(portfolio);

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.UpdateSettingsAsync(new PortfolioSettingsUpdateRequest(decimal.MaxValue)));

        Assert.Contains("ceiling", error.Message, StringComparison.Ordinal);
        Assert.Equal(1_000_000m, portfolio.Account.StartingCapitalPhp);
        Assert.Equal(1_000_000m, portfolio.Account.CashBalancePhp);
    }

    [Fact]
    public async Task GetOrderTicketAsync_rejects_an_entry_above_the_tradable_ceiling()
    {
        var service = CreateService(new FakePortfolioRepository());

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.GetOrderTicketAsync(
                "ICT",
                decimal.MaxValue,
                1m,
                decimal.MaxValue,
                EdgeVerdict.TRADE));

        Assert.Contains("not an orderable PSE price", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenTradeAsync_rejects_an_entry_above_the_tradable_ceiling()
    {
        var service = CreateService(new FakePortfolioRepository());

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.OpenTradeAsync(
                BuildOpenRequest(shares: 1_000, entryPrice: decimal.MaxValue, stopLoss: 1m, targetPrice: decimal.MaxValue)));

        Assert.Contains("not an orderable PSE price", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CloseTradeAsync_rejects_an_exit_price_above_the_tradable_ceiling()
    {
        // The fee identities answer zero for such a price, so without the bound the position would
        // settle at PHP 0 instead of the caller being told the fill price is impossible.
        var service = CreateService(new FakePortfolioRepository());
        var opened = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.CloseTradeAsync(opened.Id, new CloseTradeRequest(decimal.MaxValue)));

        Assert.Contains("ceiling", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSummaryAsync_measures_the_drawdown_from_the_stored_equity_peak()
    {
        var portfolio = new FakePortfolioRepository();
        // The book peaked at PHP 1.10m and is now flat at the PHP 1.00m bankroll: a 9.09%
        // drawdown, i.e. defensive but not yet halted.
        portfolio.Account.PeakEquityPhp = 1_100_000m;

        var summary = await CreateService(portfolio).GetSummaryAsync();

        Assert.Equal(1_000_000m, summary.TotalEquityPhp);
        Assert.Equal(1_100_000m, summary.PeakEquityPhp);
        Assert.Equal(9.09m, summary.DrawdownPct);
        Assert.Equal(RiskGovernorState.Defensive, summary.RiskPosture);
        Assert.Contains(summary.Alerts, alert => alert.Contains("soft limit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetSummaryAsync_halts_the_posture_past_the_hard_drawdown_limit()
    {
        var portfolio = new FakePortfolioRepository();
        portfolio.Account.PeakEquityPhp = 1_200_000m;

        var summary = await CreateService(portfolio).GetSummaryAsync();

        // PHP 1.00m against a PHP 1.20m peak is a 16.67% drawdown: capital preservation.
        Assert.Equal(16.67m, summary.DrawdownPct);
        Assert.Equal(RiskGovernorState.Halted, summary.RiskPosture);
        Assert.Contains(summary.Alerts, alert => alert.Contains("hard limit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetSummaryAsync_reports_expectancy_profit_factor_and_payoff_in_r()
    {
        var service = CreateService(new FakePortfolioRepository());

        var winner = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));
        await service.CloseTradeAsync(winner.Id, new CloseTradeRequest(110m));

        var loser = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));
        await service.CloseTradeAsync(loser.Id, new CloseTradeRequest(90m));

        var summary = await service.GetSummaryAsync();

        // +1.6349R and -1.8783R settle into a slightly negative edge with a 0.87 profit factor.
        Assert.Equal(-0.1217m, summary.ExpectancyR);
        Assert.Equal(0.87m, summary.ProfitFactor);
        Assert.Equal(0.87m, summary.PayoffRatio);
    }

    [Fact]
    public async Task TrimTradeAsync_banks_a_whole_lot_slice_and_splits_the_cost_proportionally()
    {
        var portfolio = new FakePortfolioRepository();
        var service = CreateService(portfolio);
        var opened = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));

        // The desk offers to bank half the position: 500 shares in whole board lots.
        Assert.Equal(500, opened.RecommendedTrimShares);

        var trimmed = await service.TrimTradeAsync(opened.Id, new TrimTradeRequest(Shares: 500, ExitPrice: 110m));

        Assert.Equal(500, trimmed.RemainingPosition.Shares);
        Assert.Equal(50_147.50m, trimmed.RemainingPosition.BuyCostPhp);
        Assert.Equal(2_835.12m, trimmed.RemainingPosition.InitialNetRiskPhp);

        // Banking above the break-even tick ratchets the remainder's stop up to it.
        Assert.Equal(
            PseBoardLotService.ComputeBreakEvenStopPrice(opened.EntryPrice),
            trimmed.RemainingPosition.CurrentStopLoss);

        Assert.Equal(500, trimmed.SettledSlice.Shares);
        Assert.Equal(54_782.75m, trimmed.SettledSlice.SellProceedsPhp);
        Assert.Equal(4_635.25m, trimmed.SettledSlice.RealizedNetPnlPhp);
        Assert.Equal(1.6349m, trimmed.SettledSlice.RealizedNetR);
        Assert.Contains("Trimmed 500 of 1000 shares", trimmed.SettledSlice.Notes, StringComparison.Ordinal);

        // PHP 899,705 after the buy, plus the PHP 54,782.75 the slice sold for.
        Assert.Equal(954_487.75m, portfolio.Account.CashBalancePhp);
        Assert.Equal(2, portfolio.Trades.Count);
        Assert.Single(portfolio.Trades, trade => trade.Status == PortfolioTradeStatus.OPEN);
    }

    [Fact]
    public async Task OpenTradeAsync_only_recommends_a_trim_that_is_a_legal_lot_at_the_marked_price()
    {
        // Bought at PHP 5.00 in 100-share lots; the mark has slipped to PHP 4.99, where the
        // board lot coarsens to 1,000 shares. Half of this 3,000-share position (1,500) is
        // unsellable at that price, so the desk recommends the largest legal slice instead.
        var service = CreateService(new FakePortfolioRepository(), BuildMetric(close: 4.99m));

        var opened = await service.OpenTradeAsync(
            BuildOpenRequest(shares: 3_000, entryPrice: 5m, stopLoss: 4.5m, targetPrice: 6m));

        // A freshly opened position is marked at its own entry, so read the guidance from the
        // blotter once the session has marked it lower.
        var position = (await service.GetSummaryAsync()).Positions.Single();

        Assert.Equal(4.99m, position.LastPrice);
        Assert.Equal(1_000, position.RecommendedTrimShares);

        // The recommendation is executable as-is: a whole exit lot that leaves a whole entry lot.
        var trimmed = await service.TrimTradeAsync(
            opened.Id, new TrimTradeRequest(Shares: position.RecommendedTrimShares, ExitPrice: 4.99m));

        Assert.Equal(2_000, trimmed.RemainingPosition.Shares);
        Assert.Equal(1_000, trimmed.SettledSlice.Shares);
    }

    [Fact]
    public async Task TrimTradeAsync_rejects_a_slice_that_is_not_a_whole_board_lot()
    {
        var service = CreateService(new FakePortfolioRepository());
        var opened = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.TrimTradeAsync(opened.Id, new TrimTradeRequest(Shares: 505, ExitPrice: 110m)));

        Assert.Contains("board lots", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TrimTradeAsync_rejects_closing_the_whole_position_as_a_trim()
    {
        var service = CreateService(new FakePortfolioRepository());
        var opened = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.TrimTradeAsync(opened.Id, new TrimTradeRequest(Shares: 1_000, ExitPrice: 110m)));

        Assert.Contains("different action", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TrimTradeAsync_refuses_to_leave_an_illegal_board_lot_behind()
    {
        var service = CreateService(new FakePortfolioRepository());

        // Bought at PHP 5 in 100-share lots; trimming 50 at PHP 100 leaves 950 shares, which is
        // not a whole 100-share lot at the price the position was bought at.
        var opened = await service.OpenTradeAsync(
            BuildOpenRequest(shares: 1_000, entryPrice: 5m, stopLoss: 4m, targetPrice: 8m));

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.TrimTradeAsync(opened.Id, new TrimTradeRequest(Shares: 50, ExitPrice: 100m)));

        Assert.Contains("left behind", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TrimTradeAsync_rejects_a_position_that_is_already_closed()
    {
        var service = CreateService(new FakePortfolioRepository());
        var opened = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));
        await service.CloseTradeAsync(opened.Id, new CloseTradeRequest(110m));

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.TrimTradeAsync(opened.Id, new TrimTradeRequest(Shares: 500, ExitPrice: 110m)));

        Assert.Contains("already closed", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenTradeAsync_pyramids_into_an_open_winner_and_keeps_one_position()
    {
        var portfolio = new FakePortfolioRepository();
        var service = CreateService(portfolio, BuildMetric(close: 130m));

        var opened = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));
        var breakEven = PseBoardLotService.ComputeBreakEvenStopPrice(opened.EntryPrice);
        await service.UpdateStopAsync(opened.Id, new UpdateStopRequest(breakEven));

        var merged = await service.OpenTradeAsync(
            BuildOpenRequest(shares: 500, entryPrice: 105m, stopLoss: 95m, targetPrice: 120m));

        // One position, averaged up on the actual fee-paid costs, still targeting PHP 110. The
        // all-in risk is recomputed from the merged book against the ratcheted break-even stop.
        Assert.Single(portfolio.Trades);
        Assert.Equal(1, merged.PyramidCount);
        Assert.Equal(1_500, merged.Shares);
        Assert.Equal(101.7m, merged.EntryPrice);
        Assert.Equal(152_949.88m, merged.BuyCostPhp);
        Assert.Equal(2_496.53m, merged.InitialNetRiskPhp);
        Assert.Equal(breakEven, merged.CurrentStopLoss);
        Assert.Equal(110m, merged.TargetPrice);
        Assert.Equal(847_050.12m, portfolio.Account.CashBalancePhp);
    }

    [Fact]
    public async Task OpenTradeAsync_rejects_a_pyramid_add_before_the_stop_is_at_break_even()
    {
        var portfolio = new FakePortfolioRepository();
        var service = CreateService(portfolio, BuildMetric(close: 130m));

        await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.OpenTradeAsync(
                BuildOpenRequest(shares: 500, entryPrice: 105m, stopLoss: 95m, targetPrice: 120m)));

        Assert.Contains("break-even tick", error.Message, StringComparison.Ordinal);
        Assert.Single(portfolio.Trades);
    }

    [Fact]
    public async Task OpenTradeAsync_rejects_a_pyramid_add_below_one_r()
    {
        var portfolio = new FakePortfolioRepository();
        var service = CreateService(portfolio, BuildMetric(close: 101m));

        var opened = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));
        var breakEven = PseBoardLotService.ComputeBreakEvenStopPrice(opened.EntryPrice);
        await service.UpdateStopAsync(opened.Id, new UpdateStopRequest(breakEven));

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.OpenTradeAsync(
                BuildOpenRequest(shares: 500, entryPrice: 105m, stopLoss: 95m, targetPrice: 120m)));

        Assert.Contains("unrealized profit", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenTradeAsync_rejects_an_average_down_on_an_open_position()
    {
        var portfolio = new FakePortfolioRepository();
        var service = CreateService(portfolio, BuildMetric(close: 130m));

        var opened = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));
        var breakEven = PseBoardLotService.ComputeBreakEvenStopPrice(opened.EntryPrice);
        await service.UpdateStopAsync(opened.Id, new UpdateStopRequest(breakEven));

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.OpenTradeAsync(
                BuildOpenRequest(shares: 500, entryPrice: 97m, stopLoss: 92m, targetPrice: 115m)));

        Assert.Contains("No averaging down", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenTradeAsync_rejects_a_third_pyramid_add()
    {
        var portfolio = new FakePortfolioRepository();
        var service = CreateService(portfolio, BuildMetric(close: 130m));

        var opened = await service.OpenTradeAsync(BuildOpenRequest(shares: 1_000));
        var breakEven = PseBoardLotService.ComputeBreakEvenStopPrice(opened.EntryPrice);
        await service.UpdateStopAsync(opened.Id, new UpdateStopRequest(breakEven));

        portfolio.Trades.Single().PyramidCount = OrderTicketCalculator.MaxPyramidAdds;

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.OpenTradeAsync(
                BuildOpenRequest(shares: 500, entryPrice: 105m, stopLoss: 95m, targetPrice: 120m)));

        Assert.Contains("maximum of 2 pyramid", error.Message, StringComparison.Ordinal);
    }

    private static StockDailyMetric BuildMetric(decimal close, DateOnly? tradeDate = null) => new()
    {
        TradeDate = tradeDate ?? new DateOnly(2026, 11, 24),
        Ticker = "ICT",
        CompanyName = "International Container Terminal Services, Inc.",
        Sector = "Transportation",
        ClosePrice = close,
        HighPrice = close,
        LowPrice = close,
        Ema20 = close,
        AtrPct = 3m
    };

    [Fact]
    public async Task GetOrderTicketContextAsync_applies_the_live_drift_throttle_to_every_ticket()
    {
        var portfolio = new FakePortfolioRepository();
        var signals = new EmptySignalRepository();
        signals.TrainedModel = new TrainedHorizonModel
        {
            Horizon = SignalHorizon.WEEK,
            IsActive = true,
            ValidationWinRate = 0.50m,
            ValidationExpectancyR = 0.60m
        };
        signals.Runs.Add(new SignalRun
        {
            Id = 1,
            RunDate = new DateOnly(2026, 11, 23),
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = Enumerable.Range(0, 15).Select(index => new SignalItem
            {
                Id = index + 1,
                Ticker = $"LOSER{index}",
                Rank = index + 1,
                ConvictionScore = 70,
                EntryPrice = 100m,
                StopLoss = 95m,
                TargetPrice = 110m,
                RiskRewardRatio = 2m,
                Thesis = "failed",
                DeviationReason = string.Empty,
                WinProbability = 0.5m,
                EdgeVerdict = EdgeVerdict.TRADE,
                OutcomeStatus = SignalOutcomeStatus.LOSS_STOP,
                OutcomeExitPrice = 95m,
                OutcomeDate = new DateOnly(2026, 11, 24),
                RealizedNetR = -1m,
                BarsHeld = 3
            }).ToList()
        });

        var service = new PortfolioService(
            portfolio,
            signals,
            outcomes: new SignalOutcomeService(signals));

        var context = await service.GetOrderTicketContextAsync("ICT", default, SignalHorizon.WEEK);

        Assert.NotNull(context);
        Assert.Equal(LiveDriftStatus.HALTED, context!.LiveDrift);
        Assert.Equal(15, context.LiveDriftGradedPicks);
        Assert.True(context.LiveDriftExpectancyGapR > 0m);

        // A halted book may not fund anything, even a textbook TRADE the governor would
        // otherwise size at the full risk unit.
        var ticket = OrderTicketCalculator.Build(context, 100m, 95m, 110m, EdgeVerdict.TRADE, 100_000_000m);

        Assert.Equal(0, ticket.Shares);
        Assert.Contains(ticket.Warnings, warning => warning.Contains("HALTED", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetOrderTicketContextAsync_scales_a_candidate_that_duplicates_an_open_holding()
    {
        var session = new DateOnly(2026, 11, 24);
        var portfolio = new FakePortfolioRepository();
        var signals = new EmptySignalRepository(BuildMetric(100m, session));
        var service = new PortfolioService(portfolio, signals, outcomes: new SignalOutcomeService(signals));

        await service.OpenTradeAsync(new OpenTradeRequest(
            Ticker: "SM",
            Shares: 100,
            EntryPrice: 800m,
            StopLoss: 760m,
            TargetPrice: 880m,
            Horizon: SignalHorizon.WEEK,
            EdgeVerdict: EdgeVerdict.TRADE,
            Sector: "Holding Firms"));

        // Two names compounding by the same daily return is the definition of one exposure, so
        // the stored range gives both the identical return series.
        var price = 100m;
        for (var index = 0; index < 64; index++)
        {
            var tradeDate = session.AddDays(index - 63);
            signals.Range.Add(new StockDailyMetric { TradeDate = tradeDate, Ticker = "SM", ClosePrice = price });
            signals.Range.Add(new StockDailyMetric { TradeDate = tradeDate, Ticker = "AC", ClosePrice = price * 2m });
            price *= 1m + (((index % 7) - 3) * 0.004m);
        }

        var context = await service.GetOrderTicketContextAsync("AC", default, SignalHorizon.WEEK);

        Assert.NotNull(context);
        Assert.Equal(0.50m, context!.CorrelationRiskMultiplier);
        Assert.Contains("SM", context.CorrelationRiskWarning!, StringComparison.Ordinal);

        // The 1% risk unit is halved, so the ticket funds about PHP 5,000 of open risk rather
        // than PHP 10,000. Equity is marked, so the figure is asserted within centavos.
        var ticket = OrderTicketCalculator.Build(context, 100m, 95m, 110m, EdgeVerdict.TRADE, 100_000_000m);

        Assert.InRange(ticket.RiskBudgetPhp, 4_995m, 5_005m);
        Assert.Contains(ticket.Warnings, warning => warning.Contains("SM", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetOrderTicketContextAsync_without_a_horizon_stays_unthrottled()
    {
        var portfolio = new FakePortfolioRepository();
        var signals = new EmptySignalRepository();
        var service = new PortfolioService(portfolio, signals, outcomes: new SignalOutcomeService(signals));

        // The manual sizing endpoint does not name a horizon, so no book is judged and no
        // throttle is invented.
        var context = await service.GetOrderTicketContextAsync("ICT");

        Assert.NotNull(context);
        Assert.Equal(LiveDriftStatus.STABLE, context!.LiveDrift);
        Assert.Equal(0, context.LiveDriftGradedPicks);
    }

    [Fact]
    public async Task OpenTradeAsync_rejects_orders_when_hard_drawdown_limit_is_breached()
    {
        var portfolio = new FakePortfolioRepository();
        portfolio.Account.PeakEquityPhp = 1_200_000m; // 1M / 1.2M = 16.67% drawdown >= 10% hard limit.
        var service = CreateService(portfolio);

        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.OpenTradeAsync(BuildOpenRequest(shares: 500)));

        Assert.Contains("hard drawdown", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenTradeAsync_rejects_orders_when_conglomerate_group_cap_is_full()
    {
        var portfolio = new FakePortfolioRepository();
        var service = CreateService(portfolio);

        await service.OpenTradeAsync(new OpenTradeRequest(
            Ticker: "SM",
            Shares: 100,
            EntryPrice: 800m,
            StopLoss: 760m,
            TargetPrice: 880m,
            Horizon: SignalHorizon.WEEK,
            EdgeVerdict: EdgeVerdict.TRADE,
            Sector: "Holding Firms"));

        await service.OpenTradeAsync(new OpenTradeRequest(
            Ticker: "BDO",
            Shares: 500,
            EntryPrice: 150m,
            StopLoss: 142m,
            TargetPrice: 166m,
            Horizon: SignalHorizon.WEEK,
            EdgeVerdict: EdgeVerdict.TRADE,
            Sector: "Financials"));

        // SMPH is in Property (different sector), but it is the 3rd SM Group name.
        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.OpenTradeAsync(new OpenTradeRequest(
                Ticker: "SMPH",
                Shares: 1_000,
                EntryPrice: 30m,
                StopLoss: 28.5m,
                TargetPrice: 33m,
                Horizon: SignalHorizon.WEEK,
                EdgeVerdict: EdgeVerdict.TRADE,
                Sector: "Property")));

        Assert.Contains("SM Group", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenTradeAsync_rejects_orders_exceeding_two_percent_adv_liquidity_cap()
    {
        var portfolio = new FakePortfolioRepository();
        var metric = new StockDailyMetric
        {
            TradeDate = new DateOnly(2026, 11, 24),
            Ticker = "ICT",
            Sector = "Industrials",
            ClosePrice = 100m,
            AvgTurnover20dPhp = 5_000_000m // 2% cap = PHP 100,000
        };
        var service = CreateService(portfolio, metric);

        // 1,100 shares @ PHP 100 = PHP 110,000 gross > PHP 100,000 (2% ADV).
        var error = await Assert.ThrowsAsync<PortfolioRuleViolationException>(
            () => service.OpenTradeAsync(BuildOpenRequest(shares: 1_100)));

        Assert.Contains("2% 20-day turnover", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSummaryAsync_signals_trail_stop_sma50_for_month_positions_above_one_point_five_r()
    {
        var portfolio = new FakePortfolioRepository();
        var metric = new StockDailyMetric
        {
            TradeDate = new DateOnly(2026, 11, 25),
            Ticker = "ICT",
            Sector = "Industrials",
            OpenPrice = 109m,
            HighPrice = 110m,
            LowPrice = 108m,
            ClosePrice = 109m, // ~+1.47R at 100 entry / 95 stop; use 110 close for >= +1.5R
            Ema20 = 106m,
            Sma50 = 103m
        };
        metric.ClosePrice = 110m;
        metric.HighPrice = 110.5m;

        var service = CreateService(portfolio, metric);
        var opened = await service.OpenTradeAsync(new OpenTradeRequest(
            Ticker: "ICT",
            Shares: 500,
            EntryPrice: 100m,
            StopLoss: 95m,
            TargetPrice: 120m,
            Horizon: SignalHorizon.MONTH,
            EdgeVerdict: EdgeVerdict.TRADE,
            Sector: "Industrials",
            OpenedDate: new DateOnly(2026, 11, 24)));

        var breakEven = PseBoardLotService.ComputeBreakEvenStopPrice(opened.EntryPrice);
        await service.UpdateStopAsync(opened.Id, new UpdateStopRequest(breakEven));

        var summary = await service.GetSummaryAsync();
        var pos = Assert.Single(summary.Positions);

        Assert.Equal(nameof(PositionActionSignal.TRAIL_STOP_SMA50), pos.Action);
        Assert.Contains("SMA50", pos.ActionNote, StringComparison.Ordinal);
    }

    private static PortfolioService CreateService(
        FakePortfolioRepository portfolio,
        StockDailyMetric? metric = null) =>
        new(portfolio, new EmptySignalRepository(metric));

    private static OpenTradeRequest BuildOpenRequest(
        int shares,
        decimal entryPrice = 100m,
        decimal stopLoss = 95m,
        decimal targetPrice = 110m) =>
        new(
            Ticker: "ICT",
            Shares: shares,
            EntryPrice: entryPrice,
            StopLoss: stopLoss,
            TargetPrice: targetPrice,
            Horizon: SignalHorizon.WEEK,
            EdgeVerdict: EdgeVerdict.TRADE,
            CompanyName: "International Container Terminal Services, Inc.",
            Sector: "Transportation");

    /// <summary>In-memory book with the same defaults the API creates on first read.</summary>
    private sealed class FakePortfolioRepository : IPortfolioRepository
    {
        private int _nextId = 1;

        public PortfolioAccount Account { get; } = new()
        {
            Id = 1,
            StartingCapitalPhp = 1_000_000m,
            CashBalancePhp = 1_000_000m
        };

        public List<PortfolioTrade> Trades { get; } = new();

        public Task<PortfolioAccount> GetOrCreateAccountAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Account);

        public Task<PortfolioAccount> UpdateAccountAsync(
            PortfolioAccount account,
            CancellationToken cancellationToken = default)
        {
            Account.StartingCapitalPhp = account.StartingCapitalPhp;
            Account.CashBalancePhp = account.CashBalancePhp;
            Account.MaxRiskPerTradePct = account.MaxRiskPerTradePct;
            Account.SmallSizeRiskMultiplier = account.SmallSizeRiskMultiplier;
            Account.MaxPositionPct = account.MaxPositionPct;
            Account.MaxPortfolioHeatPct = account.MaxPortfolioHeatPct;
            Account.UpdatedAtUtc = account.UpdatedAtUtc;

            return Task.FromResult(Account);
        }

        public Task<IReadOnlyList<PortfolioTrade>> GetOpenTradesAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PortfolioTrade>>(
                Trades.Where(trade => trade.Status == PortfolioTradeStatus.OPEN).ToList());

        public Task<IReadOnlyList<PortfolioTrade>> GetClosedTradesAsync(
            int take = 100,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PortfolioTrade>>(
                Trades
                    .Where(trade => trade.Status == PortfolioTradeStatus.CLOSED)
                    .OrderByDescending(trade => trade.ClosedDate)
                    .Take(take)
                    .ToList());

        public Task<PortfolioTrade?> GetTradeAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Trades.FirstOrDefault(trade => trade.Id == id));

        public Task<PortfolioTrade> AddTradeAsync(
            PortfolioTrade trade,
            CancellationToken cancellationToken = default)
        {
            trade.Id = _nextId++;
            Trades.Add(trade);
            return Task.FromResult(trade);
        }

        public Task<PortfolioTrade> UpdateTradeAsync(
            PortfolioTrade trade,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(trade);
    }

    /// <summary>
    /// No stored sessions: marks fall back to the entry price and the latest-session helpers
    /// fall back to the trade date, which is exactly the offline behaviour under test. A test
    /// that needs a mark (the pyramid add has to be at least +1R) passes one metric instead.
    /// </summary>
    private sealed class EmptySignalRepository : ISignalRepository
    {
        private readonly StockDailyMetric? _metric;

        public EmptySignalRepository(StockDailyMetric? metric = null)
        {
            _metric = metric;
        }

        /// <summary>The horizon's stored book, when a test needs the drift governor to see one.</summary>
        public TrainedHorizonModel? TrainedModel { get; set; }

        public List<TrainedHorizonModel> SavedModels { get; } = new();

        public List<SignalRun> Runs { get; } = new();

        /// <summary>
        /// Stored rows the correlation haircut reads. Empty is the honest answer for a book whose
        /// history has never been stored, and that is the state every other test runs in.
        /// </summary>
        public List<StockDailyMetric> Range { get; } = new();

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
            Task.FromResult(_metric is not null && _metric.TradeDate == tradeDate ? BuildSnapshot() : null);

        public Task<DailyMarketSnapshot?> GetLatestSnapshotAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(_metric is null ? null : BuildSnapshot());

        public Task<IReadOnlyList<StockDailyMetric>> GetMetricsAsync(
            DateOnly tradeDate,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<StockDailyMetric>>(
                _metric is not null && _metric.TradeDate == tradeDate
                    ? new[] { _metric }
                    : Array.Empty<StockDailyMetric>());

        public Task<StockDailyMetric?> GetMetricAsync(
            DateOnly tradeDate,
            string ticker,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(
                _metric is not null &&
                _metric.TradeDate == tradeDate &&
                string.Equals(_metric.Ticker, ticker, StringComparison.OrdinalIgnoreCase)
                    ? _metric
                    : null);

        public Task<IReadOnlyList<DateOnly>> GetSnapshotDatesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(
                _metric is null ? Array.Empty<DateOnly>() : new[] { _metric.TradeDate });

        private DailyMarketSnapshot BuildSnapshot() => new()
        {
            TradeDate = _metric!.TradeDate,
            PseiClose = 8_500m,
            PseiSma50 = 8_400m,
            PseiSma200 = 8_100m,
            UsdPhp = 58.3m,
            MarketRegime = MarketRegime.BULLISH,
            RegimeNote = "unit-test"
        };

        public Task<IReadOnlyList<DateOnly>> GetRunDatesAsync(
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(Array.Empty<DateOnly>());

        public Task<SignalRun?> GetLatestRunAsync(
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<SignalRun?>(null);

        public Task<SignalRun?> GetRunAsync(
            DateOnly runDate,
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<SignalRun?>(null);

        public Task<SignalRun?> GetPreviousRunAsync(
            DateOnly beforeDate,
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<SignalRun?>(null);

        public Task<IReadOnlyList<SignalRun>> GetRunsForTickerAsync(
            string ticker,
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SignalRun>>(Array.Empty<SignalRun>());

        public Task<IReadOnlyList<SignalRun>> GetAllRunsAsync(
            SignalHorizon? horizon = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SignalRun>>(
                Runs.Where(run => horizon is null || run.Horizon == horizon).ToList());

        public Task<IReadOnlyList<StockDailyMetric>> GetMetricsRangeAsync(
            DateOnly fromDate,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<StockDailyMetric>>(
                Range.Where(metric => metric.TradeDate >= fromDate).ToList());

        public Task UpdateResolvedOutcomesAsync(
            IReadOnlyList<SignalItem> items,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SaveMarketDataAsync(
            MarketDataBatch batch,
            IReadOnlyList<StockDailyMetric> metrics,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SaveSignalRunAsync(SignalRun run, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
