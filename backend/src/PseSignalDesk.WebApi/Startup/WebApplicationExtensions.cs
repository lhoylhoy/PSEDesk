using System.Globalization;
using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PseSignalDesk.Infrastructure.AI;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.Infrastructure.Diagnostics;
using PseSignalDesk.Infrastructure.Knowledge;
using PseSignalDesk.Infrastructure.MarketData;
using PseSignalDesk.Infrastructure.Persistence;
using PseSignalDesk.Infrastructure.Scheduling;
using PseSignalDesk.WebApi.Middleware;
using PseSignalDesk.WebApi.Services;
using PseSignalDesk.Application.AI;
using PseSignalDesk.Application.Analytics;
using PseSignalDesk.Application.Knowledge;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Outcomes;
using PseSignalDesk.Application.Portfolio;
using PseSignalDesk.Application.Research;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.WebApi.Startup;

/// <summary>
/// The host's boot sequence: the SQLite file is narrowed and migrated, then the one middleware
/// order the desk documents is applied, then the endpoints are mapped.
/// </summary>
internal static class WebApplicationExtensions
{
    /// <summary>
    /// Boots the API. The order is the security posture: file permissions first, migrations before
    /// the first request, the exception handler outside the cancellation shim, and the compliance
    /// guard in front of the rate limiter so a refused request never spends upstream budget.
    /// </summary>
    internal static async Task UseDeskPipelineAsync(this WebApplication app, string connectionString)
    {
        DatabaseConnection.HardenDatabaseFilePermissions(connectionString, app.Logger);

        using (var scope = app.Services.CreateScope())
        {
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

            try
            {
                var db = scope.ServiceProvider.GetRequiredService<PseSignalDbContext>();
                await db.Database.MigrateAsync();
                logger.LogInformation("PSE Signal Desk SQLite schema is up to date.");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not apply PSE Signal Desk database migrations.");
                throw;
            }
        }

        app.UseExceptionHandler();

        // HSTS is only emitted over HTTPS (`HstsMiddleware` skips a plain-http request) and its default
        // exclusion list covers localhost, so this is inert on the personal desk and becomes a real
        // downgrade protection the moment a licensed deployment terminates TLS in front of the API.
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        // Registered before every other middleware and implemented through Response.OnStarting, so the
        // headers land on the problem-details responses the guard, the limiter and the exception handler
        // write — including the 499 a client-aborted request gets.
        app.UseMiddleware<SecurityHeadersMiddleware>();

        // Registered inside UseExceptionHandler on purpose: a request the browser abandoned is not
        // a fault, so it is answered with a quiet 499 before the problem-details handler sees it.
        app.UseMiddleware<RequestCancellationMiddleware>();

        app.UseCors("FrontendPolicy");

        // Refuses non-loopback traffic in PersonalLocal mode (the scraped Yahoo Finance / PSE Edge feed
        // may not be redistributed off this machine) and enforces the optional operator key on writes.
        app.UseMiddleware<ComplianceGuardMiddleware>();

        // Placed after the compliance guard on purpose: a refused request costs nothing upstream, so it
        // must not consume the operator's hourly budget for the endpoints that actually fan out.
        app.UseRateLimiter();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
        }

        app.MapControllers();
        app.MapGet("/health", () => Results.Ok(new
        {
            status = "ok",
            service = "PseSignalDesk.WebApi",
            utc = DateTime.UtcNow
        }));
    }
}
