using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using PseSignalDesk.WebApi.Middleware;

namespace PseSignalDesk.Tests.WebApi;

/// <summary>
/// audit A-02. The desk serves JSON on loopback and sets no cookies, so these headers are not
/// load-bearing today — but they must be present on every answer, including the problem-details
/// responses the guard, the limiter and the exception handler write, and they must never overwrite
/// a value someone set on purpose.
/// </summary>
public sealed class SecurityHeadersMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_adds_the_browser_hardening_headers()
    {
        var feature = new StartingResponseFeature();
        var context = CreateContext(feature);
        var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);
        await feature.StartAsync();

        Assert.Equal("nosniff", context.Response.Headers["X-Content-Type-Options"].ToString());
        Assert.Equal("no-referrer", context.Response.Headers["Referrer-Policy"].ToString());
        Assert.Equal("DENY", context.Response.Headers["X-Frame-Options"].ToString());

        var policy = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("default-src 'none'", policy, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", policy, StringComparison.Ordinal);

        Assert.Contains("camera=()", context.Response.Headers["Permissions-Policy"].ToString(), StringComparison.Ordinal);
        Assert.Contains("geolocation=()", context.Response.Headers["Permissions-Policy"].ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_keeps_the_headers_when_a_later_middleware_clears_the_response()
    {
        // Every refusal in this API is written after Response.Clear(): the compliance guard, the rate
        // limiter and the problem-details handler all reset the response before answering.
        var feature = new StartingResponseFeature();
        var context = CreateContext(feature);
        var middleware = new SecurityHeadersMiddleware(ctx =>
        {
            ctx.Response.Clear();
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;

            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);
        await feature.StartAsync();

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.Equal("nosniff", context.Response.Headers["X-Content-Type-Options"].ToString());
        Assert.Equal("DENY", context.Response.Headers["X-Frame-Options"].ToString());
    }

    [Fact]
    public async Task InvokeAsync_does_not_overwrite_a_header_a_caller_already_set()
    {
        var feature = new StartingResponseFeature();
        var context = CreateContext(feature);
        context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";

        var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);
        await feature.StartAsync();

        Assert.Equal("SAMEORIGIN", context.Response.Headers["X-Frame-Options"].ToString());
        Assert.Equal("nosniff", context.Response.Headers["X-Content-Type-Options"].ToString());
    }

    [Fact]
    public async Task InvokeAsync_gives_the_terminal_document_a_policy_its_bundle_can_load_under()
    {
        // The packaged app is served by this API, so the shell's document must be allowed to load
        // its own script, style, font and manifest — and still nothing cross-origin.
        var feature = new StartingResponseFeature();
        var context = CreateContext(feature);
        var middleware = new SecurityHeadersMiddleware(ctx =>
        {
            ctx.Response.ContentType = "text/html; charset=utf-8";

            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);
        await feature.StartAsync();

        var policy = context.Response.Headers["Content-Security-Policy"].ToString();

        Assert.Contains("script-src 'self'", policy, StringComparison.Ordinal);
        Assert.Contains("connect-src 'self'", policy, StringComparison.Ordinal);
        Assert.Contains("manifest-src 'self'", policy, StringComparison.Ordinal);
        Assert.Contains("worker-src 'self'", policy, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", policy, StringComparison.Ordinal);
        Assert.DoesNotContain("default-src 'none'", policy, StringComparison.Ordinal);
        // No cross-origin fetch is granted: the installed app talks to the API that served it.
        Assert.DoesNotContain("connect-src *", policy, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_keeps_the_json_policy_for_a_json_answer()
    {
        var feature = new StartingResponseFeature();
        var context = CreateContext(feature);
        var middleware = new SecurityHeadersMiddleware(ctx =>
        {
            ctx.Response.ContentType = "application/problem+json";

            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);
        await feature.StartAsync();

        Assert.Equal(
            SecurityHeadersMiddleware.ApiContentSecurityPolicy,
            context.Response.Headers["Content-Security-Policy"].ToString());
        Assert.Contains("default-src 'none'", context.Response.Headers["Content-Security-Policy"].ToString(), StringComparison.Ordinal);
    }

    private static DefaultHttpContext CreateContext(StartingResponseFeature feature)
    {
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(feature);
        context.Response.Body = new MemoryStream();

        return context;
    }

    /// <summary>
    /// <see cref="DefaultHttpContext"/> stores <c>OnStarting</c> callbacks but never runs them — its
    /// in-memory body feature just flips a flag — so the middleware's real hook would be untestable.
    /// This feature behaves like Kestrel's: the callbacks run when the response starts.
    /// </summary>
    private sealed class StartingResponseFeature : IHttpResponseFeature
    {
        private readonly List<(Func<object, Task> Callback, object State)> _callbacks = new();

        public int StatusCode { get; set; } = StatusCodes.Status200OK;

        public string? ReasonPhrase { get; set; }

        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();

        public Stream Body { get; set; } = Stream.Null;

        public bool HasStarted { get; private set; }

        public void OnStarting(Func<object, Task> callback, object state) =>
            _callbacks.Add((callback, state));

        public void OnCompleted(Func<object, Task> callback, object state)
        {
        }

        public async Task StartAsync()
        {
            if (HasStarted)
            {
                return;
            }

            HasStarted = true;

            foreach (var (callback, state) in _callbacks)
            {
                await callback(state);
            }
        }
    }
}
