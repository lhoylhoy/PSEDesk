namespace PseSignalDesk.WebApi.Middleware;

/// <summary>
/// The browser-side hardening a JSON API can still get wrong: MIME sniffing (<c>nosniff</c>),
/// referrer leakage, framing and feature access. The desk serves no HTML and sets no cookies, so
/// the risk today is close to zero — but <c>Compliance:DeploymentMode=LicensedCommercial</c> puts
/// this API on a real host name, and these five headers cost nothing to ship.
/// <para>
/// They are written from <see cref="HttpResponse.OnStarting"/> rather than by assigning
/// <c>Response.Headers</c> on the way in: the problem-details handler, the compliance guard and the
/// rate limiter all call <c>Response.Clear()</c> before answering, which drops headers that were
/// already set but not the <c>OnStarting</c> callbacks. Registering the callback therefore keeps
/// the headers on the <c>400</c>, <c>403</c>, <c>429</c> and <c>503</c> paths too.
/// </para>
/// <para>
/// The policy is <c>default-src 'none'</c> because there is nothing for a document to load: a
/// browser that navigates to an endpoint gets JSON and must not be allowed to fetch, script or
/// frame anything from it.
/// </para>
/// </summary>
public sealed class SecurityHeadersMiddleware
{
    /// <summary>Nothing is allowed to load, so a leaked URL cannot be turned into an execution context.</summary>
    private const string ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'";

    /// <summary>No feature this API could ever need, so a framed page cannot ask for one on the desk's behalf.</summary>
    private const string PermissionsPolicy =
        "accelerometer=(), camera=(), geolocation=(), microphone=(), payment=(), usb=()";

    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next) => _next = next;

    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Response.OnStarting(static state =>
        {
            var response = ((HttpContext)state).Response;

            // TryAdd, not assignment: a value an operator or a future middleware set deliberately
            // stays, and this middleware remains a floor rather than an override.
            response.Headers.TryAdd("X-Content-Type-Options", "nosniff");
            response.Headers.TryAdd("Referrer-Policy", "no-referrer");
            response.Headers.TryAdd("X-Frame-Options", "DENY");
            response.Headers.TryAdd("Permissions-Policy", PermissionsPolicy);
            response.Headers.TryAdd("Content-Security-Policy", ContentSecurityPolicy);

            return Task.CompletedTask;
        }, context);

        return _next(context);
    }
}
