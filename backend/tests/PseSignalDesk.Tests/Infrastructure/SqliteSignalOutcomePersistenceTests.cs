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

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
