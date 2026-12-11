namespace PseSignalDesk.WebApi.Middleware;

/// <summary>
/// The browser-side hardening a JSON API can still get wrong: MIME sniffing (<c>nosniff</c>),
/// referrer leakage, framing and feature access.
/// <para>
/// Two content policies are shipped. A JSON answer keeps <c>default-src 'none'</c> — there is
/// nothing for a document to load, so a leaked URL cannot be turned into an execution context.
/// The built terminal (served by this process from <c>wwwroot</c>) is a real document and gets
/// <see cref="DocumentContentSecurityPolicy"/>, which grants exactly what the bundle needs. The
/// switch is the response's own content type, read at <c>OnStarting</c> time when the answer has
/// been chosen but not yet written.
/// </para>
/// <para>
/// They are written from <see cref="HttpResponse.OnStarting"/> rather than by assigning
/// <c>Response.Headers</c> on the way in: the problem-details handler, the compliance guard and the
/// rate limiter all call <c>Response.Clear()</c> before answering, which drops headers that were
/// already set but not the <c>OnStarting</c> callbacks. Registering the callback therefore keeps
/// the headers on the <c>400</c>, <c>403</c>, <c>429</c> and <c>503</c> paths too.
/// </para>
/// </summary>
public sealed class SecurityHeadersMiddleware
{
    /// <summary>Nothing is allowed to load, so a leaked URL cannot be turned into an execution context.</summary>
    internal const string ApiContentSecurityPolicy =
        "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    /// <summary>
    /// The installed terminal's policy: same-origin everything, and nothing else.
    /// <list type="bullet">
    /// <item><c>script-src 'self'</c> — the bundle, and the small classic `boot-theme.js`. There is
    /// no inline script in the shell on purpose, because a hash in this header would have to be
    /// recomputed from `index.html` at boot.</item>
    /// <item><c>style-src 'unsafe-inline'</c> — Radix positions its overlays with inline `style`
    /// attributes, which no nonce can cover.</item>
    /// <item><c>connect-src 'self'</c> — the app is served by the API it talks to, so a build has
    /// no cross-origin base. <c>worker-src</c> and <c>manifest-src</c> cover the two files that
    /// make it installable.</item>
    /// </list>
    /// </summary>
    internal const string DocumentContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data:; font-src 'self'; connect-src 'self'; manifest-src 'self'; " +
        "worker-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; " +
        "frame-ancestors 'none'";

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

            // The terminal's own document needs a policy that lets its bundle load; a JSON answer
            // needs none at all. Decided here because the file result or the static-file
            // middleware has set the content type by the time the response starts.
            var isDocument = response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true;

            response.Headers.TryAdd(
                "Content-Security-Policy",
                isDocument ? DocumentContentSecurityPolicy : ApiContentSecurityPolicy);

            return Task.CompletedTask;
        }, context);

        return _next(context);
    }
}
