using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.WebApi.Middleware;
using PseSignalDesk.WebApi.Services;

namespace PseSignalDesk.Tests.WebApi;

/// <summary>
/// The compliance guard is the deployment-level answer to two risks this desk cannot fix in code
/// alone: the scraped Yahoo Finance / PSE Edge feed may not be redistributed off the operator's
/// machine, and a multi-user deployment must not accept unauthenticated writes.
/// </summary>
public sealed class ComplianceGuardMiddlewareTests
{
    private static readonly IPAddress LoopbackV4 = IPAddress.Loopback;
    private static readonly IPAddress RemoteV4 = IPAddress.Parse("203.0.113.7");

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task InvokeAsync_refuses_a_non_loopback_caller_in_personal_local_mode(string method)
    {
        var called = false;
        var context = CreateContext(method, RemoteV4);
        var middleware = CreateMiddleware(PersonalLocal(), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.False(called);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        var body = await ReadBodyAsync(context);
        Assert.Contains("PersonalLocal", body, StringComparison.Ordinal);
        Assert.Contains("redistribut", body, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("::1")]
    [InlineData("127.0.0.1")]
    public async Task InvokeAsync_allows_a_loopback_caller_in_personal_local_mode(string address)
    {
        var called = false;
        var context = CreateContext("GET", IPAddress.Parse(address));
        var middleware = CreateMiddleware(PersonalLocal(), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.True(called);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_treats_a_null_remote_address_as_local()
    {
        // The in-memory test host never opens a socket, so there is no address to judge.
        var called = false;
        var context = CreateContext("GET", remoteAddress: null);
        var middleware = CreateMiddleware(PersonalLocal(), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.True(called);
    }

    [Fact]
    public async Task InvokeAsync_lets_health_probes_through_from_any_address()
    {
        var called = false;
        var context = CreateContext("GET", RemoteV4, path: "/health");
        var middleware = CreateMiddleware(PersonalLocal(), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.True(called);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_allows_a_remote_caller_when_the_loopback_rule_is_off()
    {
        var called = false;
        var options = PersonalLocal();
        options.EnforceLoopbackInPersonalMode = false;

        var context = CreateContext("GET", RemoteV4);
        var middleware = CreateMiddleware(options, _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.True(called);
    }

    [Fact]
    public async Task InvokeAsync_never_keys_a_cors_preflight()
    {
        // A browser preflight carries no custom header, so keying OPTIONS would break the keyed
        // deployment's own terminal before it could send the real request.
        var called = false;
        var context = CreateContext("OPTIONS", RemoteV4);
        var middleware = CreateMiddleware(LicensedWithKey("s3cret-key"), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.True(called);
    }

    [Theory]
    [InlineData("s3cret-key", 0)]
    [InlineData("wrong", StatusCodes.Status401Unauthorized)]
    [InlineData(null, StatusCodes.Status401Unauthorized)]
    public async Task InvokeAsync_keys_a_licensed_read(string? key, int expectedStatus)
    {
        // audit A-03: LicensedCommercial used to leave every GET open, so "licensed" silently meant
        // "public read API over scraped market data". Reads are keyed by default in that mode now.
        var called = false;
        var context = CreateContext("GET", RemoteV4);

        if (key is not null)
        {
            context.Request.Headers[ComplianceOptions.OperatorKeyHeaderName] = key;
        }

        var middleware = CreateMiddleware(LicensedWithKey("s3cret-key"), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.Equal(expectedStatus == 0, called);

        if (expectedStatus != 0)
        {
            Assert.Equal(expectedStatus, context.Response.StatusCode);
            Assert.Contains(
                "RequireOperatorKeyOnReads",
                await ReadBodyAsync(context),
                StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task InvokeAsync_allows_anonymous_licensed_reads_when_the_operator_opts_out()
    {
        // A licensed deployment that terminates its own per-user authentication in front of the API
        // can reopen reads explicitly; the desk stops pretending the bundle key is a login.
        var called = false;
        var options = LicensedWithKey("s3cret-key");
        options.RequireOperatorKeyOnReads = false;

        var context = CreateContext("GET", RemoteV4);
        var middleware = CreateMiddleware(options, _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.True(called);
    }

    [Fact]
    public async Task InvokeAsync_keys_personal_reads_when_the_operator_asks_for_it()
    {
        var called = false;
        var options = PersonalLocal();
        options.OperatorApiKey = "s3cret-key";
        options.RequireOperatorKeyOnReads = true;

        var context = CreateContext("GET", LoopbackV4);
        var middleware = CreateMiddleware(options, _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.False(called);
        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_does_not_key_personal_local_reads_by_default()
    {
        var called = false;
        var options = PersonalLocal();
        options.OperatorApiKey = "s3cret-key";

        var context = CreateContext("GET", LoopbackV4);
        var middleware = CreateMiddleware(options, _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.True(called);
    }

    [Fact]
    public async Task InvokeAsync_answers_503_for_a_licensed_read_when_no_key_is_configured()
    {
        // Fails closed on both legs: an unconfigured licensed deployment serves neither writes nor
        // reads, because neither can be authenticated.
        var called = false;
        var options = new ComplianceOptions
        {
            DeploymentMode = ComplianceOptions.LicensedCommercialMode,
            EnforceLoopbackInPersonalMode = false,
            OperatorApiKey = "   "
        };

        var context = CreateContext("GET", RemoteV4);
        var middleware = CreateMiddleware(options, _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.False(called);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        Assert.Contains("reads are", await ReadBodyAsync(context), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task InvokeAsync_answers_401_when_a_write_lacks_the_operator_key(string method)
    {
        var called = false;
        var context = CreateContext(method, RemoteV4);
        var middleware = CreateMiddleware(LicensedWithKey("s3cret-key"), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.False(called);
        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_answers_401_when_the_operator_key_is_wrong()
    {
        var called = false;
        var context = CreateContext("POST", RemoteV4);
        context.Request.Headers[ComplianceOptions.OperatorKeyHeaderName] = "s3cret-kex";
        var middleware = CreateMiddleware(LicensedWithKey("s3cret-key"), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.False(called);
        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_accepts_a_write_that_presents_the_matching_operator_key()
    {
        var called = false;
        var context = CreateContext("POST", RemoteV4);
        context.Request.Headers[ComplianceOptions.OperatorKeyHeaderName] = "  s3cret-key  ";
        var middleware = CreateMiddleware(LicensedWithKey("s3cret-key"), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.True(called);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_answers_503_when_a_licensed_deployment_has_no_key_at_all()
    {
        // Failing closed: an unconfigured multi-user deployment must not silently expose writes.
        var called = false;
        var options = new ComplianceOptions
        {
            DeploymentMode = ComplianceOptions.LicensedCommercialMode,
            EnforceLoopbackInPersonalMode = false,
            OperatorApiKey = "   "
        };

        var context = CreateContext("POST", RemoteV4);
        var middleware = CreateMiddleware(options, _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.False(called);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        Assert.Contains("PSEDESK_OPERATOR_API_KEY", await ReadBodyAsync(context), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_keeps_personal_mode_writes_working_without_a_key_on_loopback()
    {
        // The single-user desk has no login: on the operator's own machine writes stay open.
        var called = false;
        var context = CreateContext("POST", LoopbackV4);
        var middleware = CreateMiddleware(PersonalLocal(), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.True(called);
    }

    [Theory]
    [InlineData("http://evil.example")]
    [InlineData("https://desk.attacker.test:8443")]
    [InlineData("null")]
    public async Task InvokeAsync_refuses_a_write_from_an_unknown_browser_origin(string origin)
    {
        var called = false;
        var context = CreateContext("POST", LoopbackV4);
        context.Request.Headers["Origin"] = origin;
        var middleware = CreateMiddleware(PersonalLocal(), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.False(called);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.Contains("Cross-site", await ReadBodyAsync(context), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_allows_a_write_from_the_configured_frontend_origin()
    {
        // The shipped terminal is served by Vite on :5173 while the API listens on :5411.
        var called = false;
        var context = CreateContext("POST", LoopbackV4);
        context.Request.Headers["Origin"] = FrontendCorsOptions.DefaultOrigin;
        context.Request.Headers["Sec-Fetch-Site"] = "same-site";
        var middleware = CreateMiddleware(PersonalLocal(), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.True(called);
    }

    [Fact]
    public async Task InvokeAsync_allows_a_write_from_the_apis_own_origin()
    {
        var called = false;
        var context = CreateContext("POST", LoopbackV4);
        context.Request.Host = new HostString("localhost", 5411);
        context.Request.Headers["Origin"] = "http://localhost:5411";
        var middleware = CreateMiddleware(PersonalLocal(), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.True(called);
    }

    [Fact]
    public async Task InvokeAsync_refuses_a_write_that_browsers_mark_as_cross_site_without_an_origin()
    {
        var called = false;
        var context = CreateContext("POST", LoopbackV4);
        context.Request.Headers["Sec-Fetch-Site"] = "cross-site";
        var middleware = CreateMiddleware(PersonalLocal(), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.False(called);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_does_not_apply_the_origin_rule_to_reads()
    {
        // A cross-origin <img> or fetch can still issue a GET, but a GET changes nothing; the
        // response stays unreadable because the CORS policy does not allow the origin.
        var called = false;
        var context = CreateContext("GET", LoopbackV4);
        context.Request.Headers["Origin"] = "http://evil.example";
        var middleware = CreateMiddleware(PersonalLocal(), _ => called = true);

        await middleware.InvokeAsync(context);

        Assert.True(called);
    }

    [Fact]
    public async Task InvokeAsync_locks_out_a_caller_after_repeated_invalid_operator_keys()
    {
        var throttle = new OperatorKeyThrottle();
        var middleware = CreateMiddleware(LicensedWithKey("s3cret-key"), _ => { }, throttle: throttle);

        for (var attempt = 1; attempt < OperatorKeyThrottle.MaxFailuresPerWindow; attempt++)
        {
            var context = CreateContext("POST", RemoteV4);
            context.Request.Headers[ComplianceOptions.OperatorKeyHeaderName] = "wrong";

            await middleware.InvokeAsync(context);

            Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        }

        var lockout = CreateContext("POST", RemoteV4);
        lockout.Request.Headers[ComplianceOptions.OperatorKeyHeaderName] = "wrong";

        await middleware.InvokeAsync(lockout);

        Assert.Equal(StatusCodes.Status429TooManyRequests, lockout.Response.StatusCode);
        Assert.True(int.TryParse(lockout.Response.Headers.RetryAfter.ToString(), out var retryAfter));
        Assert.InRange(retryAfter, 1, (int)OperatorKeyThrottle.FailureWindow.TotalSeconds);

        var afterwards = CreateContext("POST", RemoteV4);
        afterwards.Request.Headers[ComplianceOptions.OperatorKeyHeaderName] = "s3cret-key";

        await middleware.InvokeAsync(afterwards);

        Assert.Equal(StatusCodes.Status429TooManyRequests, afterwards.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_forgets_failures_after_a_correct_operator_key()
    {
        var throttle = new OperatorKeyThrottle();
        var called = false;
        var middleware = CreateMiddleware(LicensedWithKey("s3cret-key"), _ => called = true, throttle: throttle);

        for (var attempt = 1; attempt < OperatorKeyThrottle.MaxFailuresPerWindow; attempt++)
        {
            var wrong = CreateContext("POST", RemoteV4);
            wrong.Request.Headers[ComplianceOptions.OperatorKeyHeaderName] = "wrong";

            await middleware.InvokeAsync(wrong);
        }

        var correct = CreateContext("POST", RemoteV4);
        correct.Request.Headers[ComplianceOptions.OperatorKeyHeaderName] = "s3cret-key";

        await middleware.InvokeAsync(correct);

        Assert.True(called);

        var afterReset = CreateContext("POST", RemoteV4);
        afterReset.Request.Headers[ComplianceOptions.OperatorKeyHeaderName] = "wrong";

        await middleware.InvokeAsync(afterReset);

        Assert.Equal(StatusCodes.Status401Unauthorized, afterReset.Response.StatusCode);
    }

    private static ComplianceOptions PersonalLocal() => new()
    {
        DeploymentMode = ComplianceOptions.PersonalLocalMode,
        EnforceLoopbackInPersonalMode = true,
        OperatorApiKey = string.Empty
    };

    private static ComplianceOptions LicensedWithKey(string key) => new()
    {
        DeploymentMode = ComplianceOptions.LicensedCommercialMode,
        EnforceLoopbackInPersonalMode = false,
        OperatorApiKey = key
    };

    private static ComplianceGuardMiddleware CreateMiddleware(
        ComplianceOptions options,
        Action<HttpContext> next,
        FrontendCorsOptions? cors = null,
        OperatorKeyThrottle? throttle = null) =>
        new(
            context =>
            {
                next(context);
                return Task.CompletedTask;
            },
            Options.Create(options),
            Options.Create(cors ?? new FrontendCorsOptions()),
            throttle ?? new OperatorKeyThrottle(),
            NullLogger<ComplianceGuardMiddleware>.Instance);

    private static DefaultHttpContext CreateContext(
        string method,
        IPAddress? remoteAddress,
        string path = "/api/signals/latest")
    {
        var context = new DefaultHttpContext
        {
            Request =
            {
                Method = method,
                Path = path
            }
        };

        context.Response.Body = new MemoryStream();
        context.Connection.RemoteIpAddress = remoteAddress;
        context.Connection.RemotePort = remoteAddress is null ? 0 : 51_234;

        return context;
    }

    private static async Task<string> ReadBodyAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, Encoding.UTF8, leaveOpen: true);

        return await reader.ReadToEndAsync();
    }
}
