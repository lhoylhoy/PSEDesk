using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Application.Analytics;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Outcomes;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Tests.Application.Analytics;

/// <summary>
/// The accuracy report is the desk's own audit, so these tests are adversarial: an empty ledger must
/// read as <c>PENDING</c> rather than as a pass, a losing book must read as <c>FAILING</c> rather
/// than as "not enough data", and a stored benchmark must outrank the live ranking read it was run
/// to settle.
/// </summary>
public sealed class AccuracyReportServiceTests
{
    private static readonly DateOnly RunDate = new(2026, 11, 23);

    [Fact]
    public async Task BuildAsync_reports_pending_gates_on_an_empty_ledger()
    {
        var repository = new StubSignalRepository();
        var report = await BuildAsync(repository);

        Assert.Equal(AccuracyVerdicts.Unproven, report.OverallVerdict);
        Assert.Equal(4, report.Horizons.Count);
        Assert.All(report.Horizons, row => Assert.Equal(AccuracyVerdicts.Unproven, row.Verdict));
        Assert.All(
            report.Horizons,
            row => Assert.All(row.Gates, gate => Assert.Equal(AccuracyGateStatuses.Pending, gate.Status)));
        Assert.All(report.OverallGates, gate => Assert.Equal(AccuracyGateStatuses.Pending, gate.Status));
        Assert.All(report.Horizons, row => Assert.Null(row.LatestLlmEval));

        // Nothing was measured, so nothing may be claimed: no calls, no snapshots, no accuracy.
        Assert.Equal(0, report.MarketDirection.TotalSnapshots);
        Assert.Equal(0, report.MarketDirection.ResolvedCalls);
        Assert.Equal(0m, report.MarketDirection.AccuracyPct);
    }

    [Fact]
    public async Task BuildAsync_passes_three_gates_once_thirty_endorsed_picks_resolve_profitably()
    {
        var repository = new StubSignalRepository();
        repository.Runs.Add(BuildWinRun(count: 30));

        var report = await BuildAsync(repository);
        var week = report.Horizons.Single(row => row.Horizon == nameof(SignalHorizon.WEEK));
        var gates = week.Gates.ToDictionary(gate => gate.Gate, gate => gate.Status);

        Assert.Equal(30, week.Endorsed?.ResolvedCount);
        Assert.Equal(AccuracyGateStatuses.Pass, gates[AccuracyGateNames.SampleSize]);
        Assert.Equal(AccuracyGateStatuses.Pass, gates[AccuracyGateNames.PositiveExpectancy]);
        Assert.Equal(AccuracyGateStatuses.Pass, gates[AccuracyGateNames.CalibrationHonest]);

        // A profitable live book is not proof on its own: no benchmark has been stored and no
        // holdout model has been promoted, so the row stays unproven instead of overclaiming.
        Assert.Equal(AccuracyGateStatuses.Pending, gates[AccuracyGateNames.LlmBeatsQuant]);
        Assert.Equal(AccuracyGateStatuses.Pending, gates[AccuracyGateNames.HoldoutEdge]);
        Assert.Equal(AccuracyVerdicts.Unproven, week.Verdict);
    }

    [Fact]
    public async Task BuildAsync_fails_the_desk_when_the_endorsed_book_loses_money()
    {
        var repository = new StubSignalRepository();
        repository.Runs.Add(BuildLossRun(count: 30));

        var report = await BuildAsync(repository);
        var week = report.Horizons.Single(row => row.Horizon == nameof(SignalHorizon.WEEK));
        var gates = week.Gates.ToDictionary(gate => gate.Gate, gate => gate.Status);

        Assert.Equal(AccuracyGateStatuses.Pass, gates[AccuracyGateNames.SampleSize]);
        Assert.Equal(AccuracyGateStatuses.Fail, gates[AccuracyGateNames.PositiveExpectancy]);
        Assert.Equal(AccuracyGateStatuses.Fail, gates[AccuracyGateNames.CalibrationHonest]);
        Assert.Equal(AccuracyVerdicts.Failing, week.Verdict);
        Assert.Equal(AccuracyVerdicts.Failing, report.OverallVerdict);

        // The negative expectancy is the whole point: -1.00R per pick across thirty graded picks.
        var overallExpectancy = report.OverallGates
            .Single(gate => gate.Gate == AccuracyGateNames.PositiveExpectancy);
        Assert.Equal(AccuracyGateStatuses.Fail, overallExpectancy.Status);
        Assert.Contains("-1.00 R", overallExpectancy.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildAsync_lets_the_newest_stored_benchmark_decide_whether_the_llm_beats_the_quant_screen()
    {
        var repository = new StubSignalRepository();

        // The first stored run found the model behind the deterministic screen.
        repository.EvalRuns.Add(BuildEvalRun(
            id: 1,
            evaluatedAtUtc: new DateTime(2026, 11, 20, 8, 0, 0, DateTimeKind.Utc),
            llmTop3WinRate: 0.33m,
            quantTop3WinRate: 0.66m,
            deltaMeanRealizedNetR: -0.45m));

        var first = await BuildAsync(repository);
        var firstGate = GateOf(first, SignalHorizon.WEEK, AccuracyGateNames.LlmBeatsQuant);
        Assert.Equal(AccuracyGateStatuses.Fail, firstGate.Status);
        Assert.Contains("Stored benchmark 2026-11-20", firstGate.Detail, StringComparison.Ordinal);

        // A later run reversed the finding. The gate must follow the newest evidence, not the first
        // answer that happened to be stored.
        repository.EvalRuns.Add(BuildEvalRun(
            id: 2,
            evaluatedAtUtc: new DateTime(2026, 11, 24, 8, 0, 0, DateTimeKind.Utc),
            llmTop3WinRate: 0.66m,
            quantTop3WinRate: 0.33m,
            deltaMeanRealizedNetR: 0.55m));

        var second = await BuildAsync(repository);
        var week = second.Horizons.Single(row => row.Horizon == nameof(SignalHorizon.WEEK));
        var secondGate = GateOf(second, SignalHorizon.WEEK, AccuracyGateNames.LlmBeatsQuant);

        Assert.Equal(AccuracyGateStatuses.Pass, secondGate.Status);
        Assert.Equal(2, week.LatestLlmEval?.Id);
        Assert.Equal(new DateTime(2026, 11, 24, 8, 0, 0, DateTimeKind.Utc), week.LatestLlmEval?.EvaluatedAtUtc);
    }

    [Fact]
    public async Task BuildAsync_grades_a_bearish_tape_as_a_correct_stay_in_cash_call()
    {
        var repository = new StubSignalRepository();
        var firstDate = new DateOnly(2026, 9, 1);

        // Fourteen sessions with a falling index and a bearish regime. The WEEK book's forward
        // window is ten sessions, so the first four calls have a return to be graded against.
        for (var index = 0; index < 14; index++)
        {
            repository.Snapshots.Add(new DailyMarketSnapshot
            {
                TradeDate = firstDate.AddDays(index),
                PseiClose = 8000m - (index * 20m),
                PseiSma50 = 7800m,
                PseiSma200 = 7500m,
                MarketRegime = MarketRegime.BEARISH,
                RegimeNote = "Distribution day."
            });
        }

        var report = await BuildAsync(repository);
        var stayInCash = report.MarketDirection.Calls
            .Single(call => call.Call == MarketDirectionService.StayInCash);

        Assert.Equal(14, report.MarketDirection.TotalSnapshots);
        Assert.Equal(10, report.MarketDirection.ForwardWindowSessions);
        Assert.Equal(14, stayInCash.Calls);
        Assert.Equal(4, stayInCash.ResolvedCalls);
        Assert.Equal(4, stayInCash.CorrectCalls);
        Assert.Equal(100m, stayInCash.AccuracyPct);
        Assert.False(stayInCash.IsNeutral);
        Assert.True(stayInCash.AverageForwardReturnPct < 0m);

        // BE_SELECTIVE is a "do less" call, not a directional bet: never scored, always neutral.
        var beSelective = report.MarketDirection.Calls
            .Single(call => call.Call == MarketDirectionService.BeSelective);
        Assert.True(beSelective.IsNeutral);
        Assert.Equal(0m, beSelective.AccuracyPct);
    }

    [Fact]
    public async Task BuildAsync_grades_a_bullish_tape_as_a_correct_ride_the_wave_call()
    {
        var repository = new StubSignalRepository();
        var firstDate = new DateOnly(2026, 9, 1);

        // Price above both averages with the 50-day above the 200-day (+20), 70% breadth (+10) and
        // half the universe in Stage 2 (+4) clears the ride-the-wave threshold on its own.
        for (var index = 0; index < 14; index++)
        {
            repository.Snapshots.Add(new DailyMarketSnapshot
            {
                TradeDate = firstDate.AddDays(index),
                PseiClose = 8000m + (index * 20m),
                PseiSma50 = 7800m,
                PseiSma200 = 7500m,
                MarketRegime = MarketRegime.NEUTRAL,
                RegimeNote = "Advancing tape.",
                BreadthAboveSma50Pct = 70m,
                Stage2Count = 50,
                EvaluatedStockCount = 100
            });
        }

        var report = await BuildAsync(repository);
        var rideTheWave = report.MarketDirection.Calls
            .Single(call => call.Call == MarketDirectionService.RideTheWave);

        Assert.Equal(14, rideTheWave.Calls);
        Assert.Equal(4, rideTheWave.ResolvedCalls);
        Assert.Equal(4, rideTheWave.CorrectCalls);
        Assert.Equal(100m, rideTheWave.AccuracyPct);
        Assert.Equal(100m, report.MarketDirection.AccuracyPct);
    }

    private static Task<AccuracyReportDto> BuildAsync(StubSignalRepository repository) =>
        new AccuracyReportService(repository, new SignalOutcomeService(repository))
            .BuildAsync(RunDate);

    private static ReadinessGateDto GateOf(
        AccuracyReportDto report,
        SignalHorizon horizon,
        string gateName) =>
        report.Horizons
            .Single(row => row.Horizon == horizon.ToString())
            .Gates
            .Single(gate => gate.Gate == gateName);

    /// <summary>Thirty endorsed winners forecast at 95%: profitable, calibrated and large enough.</summary>
    private static SignalRun BuildWinRun(int count) =>
        BuildRun(count, SignalOutcomeStatus.WIN_TARGET, realizedNetR: 1m, winProbability: 0.95m);

    /// <summary>Thirty endorsed losers forecast at 90%: both the expectancy and the odds are wrong.</summary>
    private static SignalRun BuildLossRun(int count) =>
        BuildRun(count, SignalOutcomeStatus.LOSS_STOP, realizedNetR: -1m, winProbability: 0.90m);

    private static SignalRun BuildRun(
        int count,
        SignalOutcomeStatus status,
        decimal realizedNetR,
        decimal winProbability)
    {
        var items = Enumerable.Range(0, count)
            .Select(index => new SignalItem
            {
                Ticker = $"T{index:00}",
                Rank = index + 1,
                ConvictionScore = 80,
                EntryPrice = 100m,
                StopLoss = 95m,
                TargetPrice = 110m,
                RiskRewardRatio = 2m,
                Thesis = "Breakout on volume.",
                DeviationReason = string.Empty,
                WinProbability = winProbability,
                EdgeVerdict = EdgeVerdict.TRADE,
                OutcomeStatus = status,
                RealizedNetR = realizedNetR,
                OutcomeExitPrice = status == SignalOutcomeStatus.WIN_TARGET ? 110m : 95m,
                OutcomeDate = RunDate.AddDays(5),
                BarsHeld = 3
            })
            .ToList();

        return new SignalRun
        {
            Id = 1,
            RunDate = RunDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = items
        };
    }

    private static PromptEvalRun BuildEvalRun(
        int id,
        DateTime evaluatedAtUtc,
        decimal llmTop3WinRate,
        decimal quantTop3WinRate,
        decimal deltaMeanRealizedNetR) =>
        new()
        {
            Id = id,
            EvaluatedAtUtc = evaluatedAtUtc,
            Horizon = SignalHorizon.WEEK,
            Engine = "Ollama Cloud",
            Model = "test-model",
            LookbackDays = 900,
            SessionsRequested = 5,
            SessionsEvaluated = 5,
            LlmTotalPicks = 15,
            LlmTop3Resolved = 12,
            LlmTop3WinRate = llmTop3WinRate,
            LlmTop3MeanRealizedNetR = 0.55m,
            QuantTotalPicks = 15,
            QuantTop3Resolved = 12,
            QuantTop3WinRate = quantTop3WinRate,
            QuantTop3MeanRealizedNetR = 0.20m,
            DeltaMeanRealizedNetR = deltaMeanRealizedNetR,
            ResultPayloadJson = "null"
        };

    /// <summary>
    /// Only the four reads the report actually makes are implemented; everything else throws so a
    /// future change that starts reading a different table is caught here instead of silently
    /// returning an empty answer.
    /// </summary>
    private sealed class StubSignalRepository : ISignalRepository
    {
        public List<SignalRun> Runs { get; } = new();

        public List<DailyMarketSnapshot> Snapshots { get; } = new();

        public List<TrainedHorizonModel> Models { get; } = new();

        public List<PromptEvalRun> EvalRuns { get; } = new();

        public Task<IReadOnlyList<SignalRun>> GetAllRunsAsync(
            SignalHorizon? horizon = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SignalRun>>(
                Runs.Where(run => horizon is null || run.Horizon == horizon).ToList());

        public Task<IReadOnlyList<DailyMarketSnapshot>> GetAllSnapshotsAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DailyMarketSnapshot>>(
                Snapshots.OrderBy(snapshot => snapshot.TradeDate).ToList());

        public Task<IReadOnlyList<TrainedHorizonModel>> GetTrainedModelsAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TrainedHorizonModel>>(Models);

        public Task SavePromptEvalRunAsync(
            PromptEvalRun run,
            CancellationToken cancellationToken = default)
        {
            EvalRuns.Add(run);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<PromptEvalRun>> GetPromptEvalRunsAsync(
            SignalHorizon horizon,
            int limit = 10,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PromptEvalRun>>(
                EvalRuns
                    .Where(run => run.Horizon == horizon)
                    .OrderByDescending(run => run.EvaluatedAtUtc)
                    .Take(limit)
                    .ToList());

        public Task<DailyMarketSnapshot?> GetSnapshotAsync(
            DateOnly tradeDate,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<DailyMarketSnapshot?> GetLatestSnapshotAsync(
            CancellationToken cancellationToken = default) =>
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

        public Task<IReadOnlyList<DateOnly>> GetSnapshotDatesAsync(
            CancellationToken cancellationToken = default) =>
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

        public Task<IReadOnlyList<StockDailyMetric>> GetMetricsRangeAsync(
            DateOnly fromDate,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task UpdateResolvedOutcomesAsync(
            IReadOnlyList<SignalItem> items,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SaveMarketDataAsync(
            MarketDataBatch batch,
            IReadOnlyList<StockDailyMetric> metrics,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SaveSignalRunAsync(
            SignalRun run,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
