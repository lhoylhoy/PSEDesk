using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PseSignalDesk.Application.Interfaces;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;

namespace PseSignalDesk.Infrastructure.Scheduling;

/// <summary>
/// Idempotently seeds baseline Philippine and global macro / index-rebalance calendar events
/// at startup so event-risk windows are visible even on a fresh database.
/// </summary>
public sealed class MacroCalendarInitializer : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MacroCalendarInitializer> _logger;

    private static readonly MacroCalendarEvent[] BuiltInEvents =
    {
        new() { EventDate = new DateOnly(2026, 12, 4), Category = MacroEventCategory.PH_CPI, Title = "PSA Philippine CPI (Nov 2026)", Impact = "HIGH", Notes = "Monthly headline and core inflation print.", Source = "builtin" },
        new() { EventDate = new DateOnly(2026, 12, 10), Category = MacroEventCategory.FED_FOMC, Title = "FOMC Rate Decision", Impact = "HIGH", Notes = "US Federal Reserve policy rate & SEP projections.", Source = "builtin" },
        new() { EventDate = new DateOnly(2026, 12, 17), Category = MacroEventCategory.BSP_RATE, Title = "BSP Monetary Board Policy Meeting", Impact = "HIGH", Notes = "Bangko Sentral ng Pilipinas target RRP rate decision.", Source = "builtin" },
        new() { EventDate = new DateOnly(2027, 1, 28), Category = MacroEventCategory.PH_GDP, Title = "PSA Q4 & Full-Year 2026 PH GDP", Impact = "HIGH", Notes = "Quarterly & annual Philippine GDP release.", Source = "builtin" },
        new() { EventDate = new DateOnly(2027, 2, 18), Category = MacroEventCategory.BSP_RATE, Title = "BSP Monetary Board Policy Meeting", Impact = "HIGH", Notes = "Q1 BSP policy rate decision.", Source = "builtin" },
        new() { EventDate = new DateOnly(2027, 2, 26), Category = MacroEventCategory.MSCI_REBALANCE, Title = "MSCI Quarterly Index Rebalance Effective", Impact = "HIGH", Notes = "Closing-auction passive flow volatility on index constituents.", Source = "builtin" },
        new() { EventDate = new DateOnly(2027, 3, 15), Category = MacroEventCategory.PSEI_REBALANCE, Title = "PSEi Semi-Annual Rebalance Window", Impact = "HIGH", Notes = "Semi-annual PSEi constituent and free-float review window.", Source = "builtin" },
        new() { EventDate = new DateOnly(2027, 5, 28), Category = MacroEventCategory.MSCI_REBALANCE, Title = "MSCI Semi-Annual Index Rebalance Effective", Impact = "HIGH", Notes = "Closing-auction passive flow volatility on index constituents.", Source = "builtin" },
        new() { EventDate = new DateOnly(2027, 8, 16), Category = MacroEventCategory.PSEI_REBALANCE, Title = "PSEi Mid-Year Rebalance Window", Impact = "HIGH", Notes = "Semi-annual PSEi constituent and free-float review window.", Source = "builtin" },
    };

    public MacroCalendarInitializer(
        IServiceScopeFactory scopeFactory,
        ILogger<MacroCalendarInitializer> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<ISignalRepository>();

            foreach (var item in BuiltInEvents)
            {
                await repository.AddMacroEventAsync(new MacroCalendarEvent
                {
                    EventDate = item.EventDate,
                    Category = item.Category,
                    Title = item.Title,
                    Impact = item.Impact,
                    Notes = item.Notes,
                    Source = "builtin"
                }, cancellationToken);
            }

            _logger.LogInformation("Macro calendar ready ({Count} built-in baseline events ensured).", BuiltInEvents.Length);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Macro calendar seeding failed; continuing without baseline events.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
