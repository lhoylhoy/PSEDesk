using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Infrastructure.Persistence;
using PseSignalDesk.Application.Analytics;

namespace PseSignalDesk.Tests.Infrastructure;

/// <summary>
/// The benchmark history's write and read path against real SQLite. A benchmark is evidence, so the
/// two things that matter are that a new run never overwrites the previous answer and that the
/// stored payload still replays session by session after a round trip through the column.
/// </summary>
public sealed class SqlitePromptEvalPersistenceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly PseSignalDbContext _db;
    private readonly SignalRepository _repository;

    public SqlitePromptEvalPersistenceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _db = new PseSignalDbContext(
            new DbContextOptionsBuilder<PseSignalDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        _repository = new SignalRepository(_db);
    }

    [Fact]
    public async Task SavePromptEvalRunAsync_appends_history_newest_first_without_replacing_the_previous_run()
    {
        var first = DateTime.UtcNow.AddHours(-2);
        var second = DateTime.UtcNow;

        await _repository.SavePromptEvalRunAsync(
            PromptEvalRunMapper.ToEntity(BuildResult("model-v1", 33m, 66m), first, lookbackDays: 900));
        await _repository.SavePromptEvalRunAsync(
            PromptEvalRunMapper.ToEntity(BuildResult("model-v2", 66m, 33m), second, lookbackDays: 730));

        var history = await _repository.GetPromptEvalRunsAsync(SignalHorizon.WEEK);

        Assert.Equal(2, history.Count);
        Assert.Equal("model-v2", history[0].Model);
        Assert.Equal("model-v1", history[1].Model);
        Assert.True(history[0].Id > history[1].Id);
        Assert.Equal(second, history[0].EvaluatedAtUtc);
        Assert.Equal(730, history[0].LookbackDays);
    }

    [Fact]
    public async Task GetPromptEvalRunsAsync_filters_by_book_and_clamps_the_limit()
    {
        await _repository.SavePromptEvalRunAsync(
            PromptEvalRunMapper.ToEntity(BuildResult("week-model", 40m, 40m), DateTime.UtcNow.AddMinutes(-5), 900));
        await _repository.SavePromptEvalRunAsync(
            PromptEvalRunMapper.ToEntity(BuildResult("day-model", 40m, 40m, horizon: "DAY"), DateTime.UtcNow, 120));

        var week = await _repository.GetPromptEvalRunsAsync(SignalHorizon.WEEK);
        var day = await _repository.GetPromptEvalRunsAsync(SignalHorizon.DAY);
        var clamped = await _repository.GetPromptEvalRunsAsync(SignalHorizon.WEEK, limit: 0);

        Assert.Single(week);
        Assert.Equal("week-model", week[0].Model);
        Assert.Single(day);
        Assert.Equal("day-model", day[0].Model);

        // A limit of zero must not stream the table: it is clamped to one row, newest first.
        Assert.Single(clamped);
    }

    [Fact]
    public async Task GetPromptEvalRunsAsync_replays_the_stored_payload_session_by_session()
    {
        await _repository.SavePromptEvalRunAsync(
            PromptEvalRunMapper.ToEntity(BuildResult("replay-model", 50m, 25m), DateTime.UtcNow, 900));

        var stored = (await _repository.GetPromptEvalRunsAsync(SignalHorizon.WEEK)).Single();
        var history = PromptEvalRunMapper.ToHistoryItem(stored);

        Assert.Equal("replay-model", history.Model);
        Assert.Equal(5, history.SessionsEvaluated);
        Assert.Equal(0.35m, history.MeanSpearmanRho);
        Assert.Equal(50m, history.LlmSummary.Top3WinRate);
        Assert.Equal(25m, history.QuantBaselineSummary.Top3WinRate);
        Assert.Equal(1.5m, history.LlmSummary.ProfitFactor);

        var session = Assert.Single(history.Sessions);
        Assert.Equal(new DateOnly(2026, 10, 1), session.TradeDate);
        Assert.Equal(120, session.LatencyMs);
        Assert.Equal(100, session.PromptTokens);
    }

    [Fact]
    public async Task PromptEvalRun_round_trips_the_veto_arm_and_grades_the_model_refusals()
    {
        await _repository.SavePromptEvalRunAsync(
            PromptEvalRunMapper.ToEntity(
                BuildResult(
                    "veto-model",
                    50m,
                    25m,
                    vetoSummary: new PromptEvalCohortSummaryDto(6, 5, 1, 83.33m, 60m, 0.42m, 1.8m, 0.19m, 3, 66.67m, 0.71m),
                    vetoDiagnostics: new PromptEvalVetoDiagnosticsDto(4, 3, 0.3333m, -0.65m, 66.67m)),
                DateTime.UtcNow,
                900));

        var history = PromptEvalRunMapper.ToHistoryItem(
            (await _repository.GetPromptEvalRunsAsync(SignalHorizon.WEEK)).Single());

        Assert.NotNull(history.VetoSummary);
        Assert.Equal(6, history.VetoSummary!.TotalPicks);
        Assert.Equal(0.42m, history.VetoSummary.MeanRealizedNetR);
        Assert.NotNull(history.VetoDiagnostics);
        Assert.Equal(4, history.VetoDiagnostics!.VetoedCount);
        Assert.Equal(0.3333m, history.VetoDiagnostics.VetoedWinRate);
        Assert.Equal(66.67m, history.VetoDiagnostics.VetoPrecisionPct);
    }

    [Fact]
    public async Task PromptEvalRun_reads_a_stored_run_without_the_veto_arm_as_unmeasured_not_as_an_empty_book()
    {
        await _repository.SavePromptEvalRunAsync(
            PromptEvalRunMapper.ToEntity(BuildResult("legacy-model", 50m, 25m), DateTime.UtcNow, 900));

        var history = PromptEvalRunMapper.ToHistoryItem(
            (await _repository.GetPromptEvalRunsAsync(SignalHorizon.WEEK)).Single());

        // The veto arm did not exist when such a row was written: null, never a zero-pick book.
        Assert.Null(history.VetoSummary);
        Assert.Null(history.VetoDiagnostics);
    }

    private static PromptEvalResultDto BuildResult(
        string model,
        decimal llmTop3WinRate,
        decimal quantTop3WinRate,
        string horizon = "WEEK",
        PromptEvalCohortSummaryDto? vetoSummary = null,
        PromptEvalVetoDiagnosticsDto? vetoDiagnostics = null) =>
        new(
            horizon,
            "Ollama Cloud",
            model,
            5,
            5,
            new PromptEvalCohortSummaryDto(15, 12, 3, 80m, 50m, 0.4m, 1.5m, 0.22m, 6, llmTop3WinRate, 0.60m),
            new PromptEvalCohortSummaryDto(15, 12, 3, 80m, 40m, 0.10m, 1.2m, 0.25m, 6, quantTop3WinRate, 0.20m),
            0.35m,
            llmTop3WinRate - quantTop3WinRate,
            0.30m,
            -0.03m,
            500,
            250,
            1200,
            new[]
            {
                new PromptEvalSessionDto(
                    new DateOnly(2026, 10, 1),
                    "NEUTRAL",
                    12,
                    3,
                    10,
                    0.4m,
                    0.5m,
                    0.1m,
                    120,
                    100,
                    50)
            },
            vetoSummary,
            vetoDiagnostics);

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
