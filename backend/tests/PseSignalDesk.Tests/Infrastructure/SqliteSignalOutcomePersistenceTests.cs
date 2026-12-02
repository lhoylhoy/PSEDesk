using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Infrastructure.Persistence;

namespace PseSignalDesk.Tests.Infrastructure;

/// <summary>
/// The outcome ledger's write path against real SQLite. `UpdateResolvedOutcomesAsync` copies the
/// grade field by field instead of saving the tracked entity, so a new column is silently dropped
/// unless it is added there — which is exactly the bug this test exists to catch.
/// </summary>
public sealed class SqliteSignalOutcomePersistenceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly PseSignalDbContext _db;
    private readonly SignalRepository _repository;

    public SqliteSignalOutcomePersistenceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _db = new PseSignalDbContext(
            new DbContextOptionsBuilder<PseSignalDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        _repository = new SignalRepository(_db);
    }

    [Fact]
    public async Task UpdateResolvedOutcomesAsync_persists_the_diagnosed_cause_with_the_grade()
    {
        var run = new SignalRun
        {
            RunDate = new DateOnly(2026, 11, 23),
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                new()
                {
                    Rank = 1,
                    Ticker = "ICT",
                    ConvictionScore = 80,
                    EntryPrice = 100m,
                    StopLoss = 95m,
                    TargetPrice = 110m,
                    RiskRewardRatio = 2m,
                    Thesis = "Breakout on volume.",
                    DeviationReason = string.Empty
                }
            }
        };

        _db.SignalRuns.Add(run);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var stored = await _db.SignalItems.SingleAsync();

        // A fresh row is undiagnosed, and the enum-string column reads back cleanly.
        Assert.Equal(SignalOutcomeCause.NONE, stored.OutcomeCause);

        stored.OutcomeStatus = SignalOutcomeStatus.LOSS_STOP;
        stored.OutcomeDate = new DateOnly(2026, 11, 25);
        stored.OutcomeExitPrice = 95m;
        stored.RealizedNetR = -1m;
        stored.BarsHeld = 2;
        stored.OutcomeCause = SignalOutcomeCause.GAP_THROUGH_STOP;

        await _repository.UpdateResolvedOutcomesAsync(new[] { stored });
        _db.ChangeTracker.Clear();

        var reloaded = await _db.SignalItems.SingleAsync();

        Assert.Equal(SignalOutcomeStatus.LOSS_STOP, reloaded.OutcomeStatus);
        Assert.Equal(-1m, reloaded.RealizedNetR);
        Assert.Equal(SignalOutcomeCause.GAP_THROUGH_STOP, reloaded.OutcomeCause);
    }

    [Fact]
    public async Task SaveSignalRunAsync_replaces_its_own_funnel_rows_when_the_same_day_is_re_run()
    {
        var runDate = new DateOnly(2026, 11, 23);
        var run = BuildRunWithFunnel(runDate);

        // The same in-memory entity is saved twice, exactly as a manual re-run does. Without the id
        // reset the second save collides with the unique (SignalRunId, Ticker) index instead of
        // replacing the day's screen verdict.
        await _repository.SaveSignalRunAsync(run);
        await _repository.SaveSignalRunAsync(run);
        _db.ChangeTracker.Clear();

        var stored = await _db.SignalFunnelEntries
            .OrderBy(entry => entry.Ticker)
            .ToListAsync();

        Assert.Equal(2, stored.Count);
        Assert.Equal(new[] { "ICT", "SMPH" }, stored.Select(entry => entry.Ticker));
        Assert.Equal(ScreenDisposition.PICKED, stored[0].Disposition);
        Assert.Equal(ScreenDisposition.EXCLUDED_LIQUIDITY, stored[1].Disposition);
        Assert.All(stored, entry => Assert.Equal(SignalOutcomeStatus.OPEN, entry.OutcomeStatus));
        Assert.All(stored, entry => Assert.Equal(SignalOutcomeCause.NONE, entry.OutcomeCause));
    }

    [Fact]
    public async Task UpdateResolvedFunnelAsync_copies_the_grade_field_by_field()
    {
        var run = BuildRunWithFunnel(new DateOnly(2026, 11, 23));

        _db.SignalRuns.Add(run);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var stored = await _db.SignalFunnelEntries.SingleAsync(entry => entry.Ticker == "ICT");

        stored.OutcomeStatus = SignalOutcomeStatus.LOSS_STOP;
        stored.OutcomeDate = new DateOnly(2026, 11, 25);
        stored.OutcomeExitPrice = 95m;
        stored.RealizedNetR = -1m;
        stored.BarsHeld = 2;
        stored.OutcomeCause = SignalOutcomeCause.GAP_THROUGH_STOP;

        await _repository.UpdateResolvedFunnelAsync(new[] { stored });
        _db.ChangeTracker.Clear();

        var reloaded = await _db.SignalFunnelEntries.SingleAsync(entry => entry.Ticker == "ICT");

        // Every graded field travels; a shared copy helper would have dropped the cause before it was
        // added to this list, which is the exact regression that once silently lost the pick's cause.
        Assert.Equal(SignalOutcomeStatus.LOSS_STOP, reloaded.OutcomeStatus);
        Assert.Equal(new DateOnly(2026, 11, 25), reloaded.OutcomeDate);
        Assert.Equal(95m, reloaded.OutcomeExitPrice);
        Assert.Equal(-1m, reloaded.RealizedNetR);
        Assert.Equal(2, reloaded.BarsHeld);
        Assert.Equal(SignalOutcomeCause.GAP_THROUGH_STOP, reloaded.OutcomeCause);
        Assert.Equal(ScreenDisposition.PICKED, reloaded.Disposition);
        Assert.Equal(100m, reloaded.ReferenceEntryPrice);
    }

    private static SignalRun BuildRunWithFunnel(DateOnly runDate) =>
        new()
        {
            RunDate = runDate,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DateTime.UtcNow,
            Items = new List<SignalItem>
            {
                new()
                {
                    Rank = 1,
                    Ticker = "ICT",
                    ConvictionScore = 80,
                    EntryPrice = 100m,
                    StopLoss = 95m,
                    TargetPrice = 110m,
                    RiskRewardRatio = 2m,
                    Thesis = "Breakout on volume.",
                    DeviationReason = string.Empty
                }
            },
            Funnel = new List<SignalFunnelEntry>
            {
                new()
                {
                    Ticker = "ICT",
                    Disposition = ScreenDisposition.PICKED,
                    Reason = "ranked and published in the book",
                    QuantPreScore = 88,
                    QuantRank = 1,
                    HorizonScore = 71.5m,
                    ReferenceEntryPrice = 100m,
                    ReferenceStopLoss = 95m,
                    ReferenceTargetPrice = 110m,
                    ReferenceNetRiskReward = 1.98m,
                    AvgTurnover20dPhp = 250_000_000m,
                    MedianTurnover20dPhp = 240_000_000m,
                    ActiveTradingDays20d = 20
                },
                new()
                {
                    Ticker = "SMPH",
                    Disposition = ScreenDisposition.EXCLUDED_LIQUIDITY,
                    Reason = "average 20-day turnover is below the PHP 5,000,000 floor",
                    QuantPreScore = 91,
                    ReferenceEntryPrice = 28.5m,
                    ReferenceStopLoss = 27.4m,
                    ReferenceTargetPrice = 31.2m,
                    ReferenceNetRiskReward = 1.42m,
                    AvgTurnover20dPhp = 1_400_000m,
                    MedianTurnover20dPhp = 1_100_000m,
                    ActiveTradingDays20d = 12
                }
            }
        };

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
