using System.Globalization;
using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PseSignalDesk.Application.Interfaces;
using PseSignalDesk.Application.Services;
using PseSignalDesk.Infrastructure.AI;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.Infrastructure.Diagnostics;
using PseSignalDesk.Infrastructure.Knowledge;
using PseSignalDesk.Infrastructure.MarketData;
using PseSignalDesk.Infrastructure.Persistence;
using PseSignalDesk.Infrastructure.Scheduling;
using PseSignalDesk.WebApi.Middleware;
using PseSignalDesk.WebApi.Services;

var builder = WebApplication.CreateBuilder(args);

// Kestrel stamps `Server: Kestrel` on every response by default. That banner is free
// reconnaissance on an API with no other fingerprint to give away, so the desk stops advertising
// which server (and which major version) answers on the port.
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// Ceiling on one upstream response body (see the market-data client registration below).
const long MarketDataResponseCeilingBytes = 8L * 1024 * 1024;

builder.Services
    .AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();

var connectionString = ResolveConnectionString(
    builder.Configuration.GetConnectionString("DefaultConnection"),
    builder.Environment.ContentRootPath);

builder.Services.AddDbContext<PseSignalDbContext>(options => options.UseSqlite(connectionString));

builder.Services
    .AddOptions<OllamaCloudOptions>()
    .Bind(builder.Configuration.GetSection(OllamaCloudOptions.SectionName))
    .PostConfigure(options =>
    {
        var environmentApiKey = builder.Configuration["OLLAMA_API_KEY"];
        if (!string.IsNullOrWhiteSpace(environmentApiKey))
        {
            options.ApiKey = environmentApiKey.Trim();
        }

        var environmentBaseUrl = builder.Configuration["OLLAMA_BASE_URL"];
        if (!string.IsNullOrWhiteSpace(environmentBaseUrl))
        {
            options.BaseUrl = environmentBaseUrl.Trim();
        }

        var environmentModel = builder.Configuration["OLLAMA_MODEL"];
        if (!string.IsNullOrWhiteSpace(environmentModel))
        {
            options.Model = environmentModel.Trim();
        }

        var environmentFastModel = builder.Configuration["OLLAMA_FAST_MODEL"];
        if (!string.IsNullOrWhiteSpace(environmentFastModel))
        {
            options.FastExtractionModel = environmentFastModel.Trim();
        }

        var environmentEmbeddingModel = builder.Configuration["OLLAMA_EMBEDDING_MODEL"];
        if (!string.IsNullOrWhiteSpace(environmentEmbeddingModel))
        {
            options.EmbeddingModel = environmentEmbeddingModel.Trim();
        }
    });

// The binder appends configuration onto the initialized lists instead of replacing them, so a
// section that repeats the code defaults (the shipped appsettings.json does) would double every
// index symbol and proxy constituent. Normalize once, before any consumer reads the options.
builder.Services
    .AddOptions<MarketDataOptions>()
    .Bind(builder.Configuration.GetSection(MarketDataOptions.SectionName))
    .PostConfigure(options => options.Normalize());
builder.Services
    .AddOptions<KnowledgeBaseOptions>()
    .Bind(builder.Configuration.GetSection(KnowledgeBaseOptions.SectionName));

// Deployment-scope guardrails (personal-use market data + optional operator key). Bound from the
// "Compliance" section; the key itself is meant to arrive through PSEDESK_OPERATOR_API_KEY so it
// never has to be written into appsettings.json.
builder.Services
    .AddOptions<ComplianceOptions>()
    .Bind(builder.Configuration.GetSection(ComplianceOptions.SectionName))
    .PostConfigure(options =>
    {
        var environmentOperatorKey = builder.Configuration["PSEDESK_OPERATOR_API_KEY"];
        if (!string.IsNullOrWhiteSpace(environmentOperatorKey))
        {
            options.OperatorApiKey = environmentOperatorKey.Trim();
        }
    });

var frontendCors = builder.Configuration
    .GetSection(FrontendCorsOptions.SectionName)
    .Get<FrontendCorsOptions>() ?? new FrontendCorsOptions();

var allowedOrigins = frontendCors.AllowedOrigins.Length > 0
    ? frontendCors.AllowedOrigins
    : new[] { FrontendCorsOptions.DefaultOrigin };

// One origin list feeds both the CORS policy and ComplianceGuardMiddleware's cross-site check, so
// the browser that may read a response is exactly the browser that may change state.
builder.Services.AddSingleton(Options.Create(new FrontendCorsOptions { AllowedOrigins = allowedOrigins }));

builder.Services.AddCors(options => options.AddPolicy("FrontendPolicy", policy =>
    policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()));

// A LicensedCommercial deployment is normally served under a real host name, but the shipped
// AllowedHosts is the loopback allowlist (the personal default), so every request carrying a
// domain in Host: would answer 400 and the documented licensed mode could not be reached. Only a
// deployment that has explicitly declared the licensed mode may widen it, so a leftover value in
// configuration can never loosen the personal desk.
var complianceConfiguration = builder.Configuration.GetSection(ComplianceOptions.SectionName);

if (string.Equals(
        complianceConfiguration["DeploymentMode"],
        ComplianceOptions.LicensedCommercialMode,
        StringComparison.OrdinalIgnoreCase))
{
    var licensedHosts = complianceConfiguration["AllowedHosts"];

    if (!string.IsNullOrWhiteSpace(licensedHosts))
    {
        builder.Configuration["AllowedHosts"] = licensedHosts.Trim();
    }
}

// The endpoints that fan out to Yahoo Finance / PSE Edge and spend Ollama Cloud credit get an
// hourly ceiling on top of the single-job DeskWorkGate. Stored-session reads stay uncapped: the
// terminal reads its stored session as often as it likes.
var expensiveRequestsPerHour = Math.Clamp(
    complianceConfiguration.GetValue("ExpensiveRequestsPerHour", 30),
    1,
    1000);

// run-all prices four horizons in one request, so its budget is counted separately and tighter.
var sessionRequestsPerHour = Math.Clamp(
    complianceConfiguration.GetValue("SessionRequestsPerHour", 6),
    1,
    1000);

var researchRequestsPerHour = Math.Clamp(
    complianceConfiguration.GetValue("ResearchRequestsPerHour", 120),
    1,
    10_000);

var knowledgeRequestsPerHour = Math.Clamp(
    complianceConfiguration.GetValue("KnowledgeRequestsPerHour", 10),
    1,
    1000);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy(
        DeskRateLimitPolicies.Expensive,
        _ => FixedWindowPartition(DeskRateLimitPolicies.Expensive, expensiveRequestsPerHour));

    options.AddPolicy(
        DeskRateLimitPolicies.Session,
        _ => FixedWindowPartition(DeskRateLimitPolicies.Session, sessionRequestsPerHour));

    options.AddPolicy(
        DeskRateLimitPolicies.Upstream,
        _ => FixedWindowPartition(DeskRateLimitPolicies.Upstream, researchRequestsPerHour));

    options.AddPolicy(
        DeskRateLimitPolicies.Model,
        _ => FixedWindowPartition(DeskRateLimitPolicies.Model, knowledgeRequestsPerHour));

    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;

        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        await context.HttpContext.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Hourly request budget exhausted",
                Detail = $"The desk bounds how often it fans out to Yahoo Finance / PSE Edge or " +
                         $"spends Ollama Cloud credit: {expensiveRequestsPerHour} live runs/replays/" +
                         $"training jobs, {sessionRequestsPerHour} whole-session runs, " +
                         $"{researchRequestsPerHour} ticker lookups and " +
                         $"{knowledgeRequestsPerHour} knowledge ingestions per hour. Nothing was " +
                         "persisted; wait for the window to reset and try again."
            },
            options: (System.Text.Json.JsonSerializerOptions?)null,
            contentType: "application/problem+json",
            cancellationToken: cancellationToken);
    };
});

// One expensive job at a time: a second concurrent run would double the upstream traffic and could
// overwrite a newer run for the same (date, horizon).
builder.Services.AddSingleton<DeskWorkGate>();

// Wrong operator keys are remembered per caller, so a constant-time comparison cannot be turned
// into an unlimited guessing oracle.
builder.Services.AddSingleton<OperatorKeyThrottle>();

builder.Services.AddSingleton<QuantitativeFilterService>();
builder.Services.AddSingleton<SignalJsonParser>();
builder.Services.AddSingleton<IDailyQuotationParser, PseDailyQuotationParser>();

// One upstream cache for the whole process: the typed market-data client is transient, so a
// per-instance cache would never be reused. The daily run, the research endpoint and a manual
// backtest all request the same Yahoo chart URLs, and the cache serves those repeats (and
// concurrent duplicates) from a single download.
builder.Services.AddSingleton<MarketDataCache>();

// What each upstream actually answered, so a silent degradation — PSE Edge returning an empty
// disclosure page with HTTP 200 — is reported by GET /api/health/feeds instead of only existing
// as a log line. In memory only: a restart honestly reports "unknown" until the first fetch.
builder.Services.AddSingleton<IFeedHealthRegistry, FeedHealthRegistry>();

builder.Services.AddHttpClient<IOllamaSignalEngine, OllamaSignalEngine>((serviceProvider, client) =>
{
    var options = serviceProvider.GetRequiredService<IOptions<OllamaCloudOptions>>().Value;

    // Each call enforces its own budget with a cancellation token — one book and one four-book
    // session are allowed very different amounts of time — so the client's timeout is only the outer
    // ceiling that stops a socket from outliving the call that owns it.
    client.Timeout = TimeSpan.FromSeconds(
        Math.Max(Math.Max(30, options.RequestTimeoutSeconds), options.SessionRequestTimeoutSeconds) + 30);
});

builder.Services.AddHttpClient<IMarketDataProvider, PseMarketDataProvider>((serviceProvider, client) =>
{
    var marketOptions = serviceProvider.GetRequiredService<IOptions<MarketDataOptions>>().Value;
    client.Timeout = TimeSpan.FromSeconds(30);

    // Every upstream body is read with ReadAsStringAsync, which buffers the whole response. Eight
    // megabytes is generous for what these feeds actually send (a chart is a few hundred kilobytes,
    // a PSE Edge page tens) and bounds what a misbehaving or hijacked host can make the process
    // hold: past the cap the read throws and the existing soft-fail path answers as a feed warning
    // instead of growing the heap for the whole 30-second timeout.
    client.MaxResponseContentBufferSize = MarketDataResponseCeilingBytes;

    // A transparent, application-identifying User-Agent. The desk used to impersonate a desktop
    // Chrome build to get past upstream bot checks; that misrepresents the client and breaches
    // the feeds' terms of use, so it is configurable instead.
    if (!string.IsNullOrWhiteSpace(marketOptions.UserAgent))
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd(marketOptions.UserAgent.Trim());
    }
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
{
    // Yahoo answers each chart with a few hundred kilobytes of JSON and PSE Edge sends HTML; the
    // default handler asks for the identity encoding, so every download would pay full size.
    AutomaticDecompression = DecompressionMethods.All,

    // Neither feed needs a cookie jar, and a shared one is a lock and an unbounded container for
    // no benefit.
    UseCookies = false,

    // Recycle idle connections so a DNS move (or a failover to the mirror host) is picked up
    // instead of pinning a stale socket for the life of the process.
    PooledConnectionLifetime = TimeSpan.FromMinutes(5)
});

builder.Services.AddHttpClient<OllamaEmbeddingClient>(client =>
    client.Timeout = TimeSpan.FromSeconds(60));

builder.Services.AddScoped<IKnowledgeRepository, KnowledgeRepository>();
builder.Services.AddScoped<IKnowledgeRetrievalService, SqliteKnowledgeService>();

builder.Services.AddScoped<ISignalRepository, SignalRepository>();
builder.Services.AddScoped<IPortfolioRepository, PortfolioRepository>();
builder.Services.AddScoped<ProbabilisticEdgeService>();
builder.Services.AddScoped<SignalOutcomeService>();
builder.Services.AddScoped<AccuracyReportService>();
builder.Services.AddScoped<SignalPipelineService>();
builder.Services.AddScoped<PortfolioService>();
builder.Services.AddScoped<TickerResearchService>();
builder.Services.AddScoped<ScreenerService>();
builder.Services.AddScoped<DailyQuotationImportService>();
builder.Services.AddScoped<BacktestService>();
builder.Services.AddScoped<MoneyManagerTrainingService>();
builder.Services.AddScoped<PromptEvalService>();
builder.Services.AddHostedService<KnowledgeBaseInitializer>();
builder.Services.AddHostedService<MacroCalendarInitializer>();
builder.Services.AddHostedService<DailySignalSchedulerService>();

var app = builder.Build();

// The book is the most sensitive file the desk writes: paper blotter, research vault, knowledge
// base. SQLite creates it with the process umask, which is world-readable on a default login, so
// the permissions are narrowed before SQLite opens it.
HardenDatabaseFilePermissions(connectionString, app.Logger);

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

app.Run();

// Narrows the SQLite database (and any existing -wal/-shm sidecar) to owner-only access. SQLite
// creates the file with the process umask — 0644 on a default macOS/Linux login — which would let
// any other account on a shared machine read the blotter, the research vault and the knowledge
// base. The file is opened (creating it empty when it does not exist yet) and the mode set before
// the first migration, so SQLite never gets to write a world-readable file; SQLite copies the main
// file's permissions onto a sidecar it creates later. Windows inherits the per-user profile ACL,
// and an in-memory or unwritable path is not worth failing the boot over: a warning names the file
// and the OS default stands.
static void HardenDatabaseFilePermissions(string connectionString, ILogger logger)
{
    if (OperatingSystem.IsWindows())
    {
        return;
    }

    var dataSource = new SqliteConnectionStringBuilder(connectionString).DataSource;

    if (string.IsNullOrWhiteSpace(dataSource) ||
        dataSource.Equals(":memory:", StringComparison.OrdinalIgnoreCase))
    {
        return;
    }

    try
    {
        var path = Path.GetFullPath(dataSource);
        var directory = Path.GetDirectoryName(path);

        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // OpenOrCreate so an existing book keeps its contents: only the mode changes.
        using (File.Open(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
        }

        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        foreach (var sidecar in new[] { path + "-wal", path + "-shm" })
        {
            if (File.Exists(sidecar))
            {
                File.SetUnixFileMode(sidecar, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
    {
        logger.LogWarning(
            ex,
            "Could not restrict {Path} to the current account; it keeps the operating system's default permissions.",
            dataSource);
    }
}

static string ResolveConnectionString(string? configured, string contentRootPath)
{
    var value = string.IsNullOrWhiteSpace(configured) ? "Data Source=pse_signals.db" : configured;
    var connectionBuilder = new SqliteConnectionStringBuilder(value);

    if (string.IsNullOrWhiteSpace(connectionBuilder.DataSource) ||
        connectionBuilder.DataSource.Equals(":memory:", StringComparison.OrdinalIgnoreCase) ||
        Path.IsPathRooted(connectionBuilder.DataSource))
    {
        return value;
    }

    connectionBuilder.DataSource = Path.Combine(contentRootPath, connectionBuilder.DataSource);
    return connectionBuilder.ToString();
}

// A fixed one-hour window per policy, partitioned by policy name: every caller shares the same
// desk budget, which is what a single-operator desk wants and what a licensed deployment documents.
static RateLimitPartition<string> FixedWindowPartition(string policyName, int permitLimit) =>
    RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: policyName,
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromHours(1),
            QueueLimit = 0,
            AutoReplenishment = true
        });

