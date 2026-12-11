using System.Globalization;
using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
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

        // The built terminal, when this process owns it. `npm run package` publishes the Vite
        // bundle into the API's wwwroot, so one origin serves both the app and its API — which is
        // also what a browser requires before it offers to install it. A dev desk has no wwwroot
        // and keeps the Vite server on :5173 as its terminal.
        var terminalRoot = TerminalAssets.Resolve(app.Environment);

        if (terminalRoot is null)
        {
            app.Logger.LogInformation(
                "No built terminal found beside the API; serving the API only. Run the terminal with " +
                "`npm run dev`, or publish the two together with `npm run package`.");
        }
        else
        {
            app.Logger.LogInformation("Serving the installed terminal from {TerminalRoot}.", terminalRoot);

            // `UseDefaultFiles` answers `/` with the shell; the fallback below answers every other
            // non-API path, so a reload or a deep link lands on the app instead of a 404.
            app.UseDefaultFiles(new DefaultFilesOptions
            {
                FileProvider = new PhysicalFileProvider(terminalRoot),
            });

            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(terminalRoot),
                ContentTypeProvider = CreateTerminalContentTypes(),
                OnPrepareResponse = CacheTerminalResponse,
            });
        }

        app.MapControllers();
        app.MapGet("/health", () => Results.Ok(new
        {
            status = "ok",
            service = "PseSignalDesk.WebApi",
            utc = DateTime.UtcNow
        }));

        if (terminalRoot is not null)
        {
            app.MapFallback(context => ServeTerminal(context, terminalRoot).ExecuteAsync(context));
        }
    }

    /// <summary>
    /// `.webmanifest` is not in the framework's extension map, and that file is the one a browser
    /// reads before offering *Install* — served as `text/plain`, it is ignored.
    /// </summary>
    private static FileExtensionContentTypeProvider CreateTerminalContentTypes()
    {
        var provider = new FileExtensionContentTypeProvider();
        provider.Mappings[".webmanifest"] = "application/manifest+json";

        return provider;
    }

    /// <summary>
    /// One cache policy for the whole terminal: Vite's hashed bundles are immutable, the shell and
    /// the worker must be revalidated on every launch (see
    /// <see cref="TerminalAssets.CacheControlFor"/>).
    /// </summary>
    private static void CacheTerminalResponse(StaticFileResponseContext context) =>
        context.Context.Response.Headers.CacheControl =
            TerminalAssets.CacheControlFor(context.Context.Request.Path);

    /// <summary>
    /// The single-page fallback. A GET (or HEAD) that matched no endpoint and no static file is a
    /// launch of the terminal — including a reload of an installed app's start URL — so it gets
    /// the shell. Two shapes never do: the API's own namespaces, which must answer <c>404</c>
    /// rather than HTML, and a path with a file extension, which is a missing asset and would be
    /// misleading as a document.
    /// <para>
    /// This is the route that answers `/` in practice: endpoint routing selects this fallback
    /// before the static-file middleware runs (its pattern refuses a dotted last segment, so a real
    /// file still gets the file pipeline), which means the shell served here must carry the
    /// revalidate header itself — otherwise the browser would heuristically cache the document and
    /// an installed app could keep opening the previous build.
    /// </para>
    /// </summary>
    private static IResult ServeTerminal(HttpContext context, string terminalRoot)
    {
        var request = context.Request;

        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status405MethodNotAllowed,
                title: "Method not allowed",
                detail: "The terminal is served over GET.");
        }

        if (TerminalAssets.IsReservedPath(request.Path) || LooksLikeFile(request.Path))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not found",
                detail: $"No endpoint or terminal asset matches {request.Path}.");
        }

        context.Response.Headers.CacheControl = TerminalAssets.CacheControlFor(request.Path);

        return Results.File(TerminalAssets.IndexPath(terminalRoot), "text/html");
    }

    /// <summary>A last segment carrying a dot is an asset name (`app-4f2c.js`), not a route.</summary>
    private static bool LooksLikeFile(PathString path) =>
        path.Value?.Split('/') is { Length: > 0 } segments &&
        segments[^1].Contains('.', StringComparison.Ordinal);
}
