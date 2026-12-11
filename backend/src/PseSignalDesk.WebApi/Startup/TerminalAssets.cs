namespace PseSignalDesk.WebApi.Startup;

/// <summary>
/// Where the built terminal lives, and which requests may never be answered with it.
/// <para>
/// The desk ships as two halves that are one app: the Vite bundle and the .NET API. The package
/// script publishes both together — the bundle lands in the API's <c>wwwroot</c> — so a single
/// process serves the terminal on the same origin that answers its <c>/api</c>. That is what makes
/// the terminal installable: a manifest, a service worker and a same-origin <c>fetch</c> are the
/// three things a browser needs before it offers *Install*.
/// </para>
/// <para>
/// A dev desk has no <c>wwwroot</c>: the terminal is the Vite server on <c>:5173</c> and this API
/// answers JSON only. Resolution failing is therefore a normal state, not an error.
/// </para>
/// </summary>
internal static class TerminalAssets
{
    internal const string IndexFileName = "index.html";

    /// <summary>
    /// Vite writes a content hash into every bundle filename, so one build's <c>assets/</c> can be
    /// cached for as long as the browser likes.
    /// </summary>
    internal const string ImmutableCacheControl = "public, max-age=31536000, immutable";

    /// <summary>
    /// Everything else is the shell's update path: an installed app picks up a new build by
    /// revalidating <c>sw.js</c> and <c>index.html</c>, so a long cache on either would pin the app
    /// to a stale build until the cache expired.
    /// </summary>
    internal const string RevalidateCacheControl = "no-cache";

    /// <summary>
    /// The cache policy for one terminal response, shared by the static-file pipeline and the
    /// single-page fallback so the documents that arrive by a deep link are as fresh as the ones
    /// that arrive as a file.
    /// </summary>
    internal static string CacheControlFor(PathString path) =>
        path.StartsWithSegments("/assets", StringComparison.OrdinalIgnoreCase)
            ? ImmutableCacheControl
            : RevalidateCacheControl;

    /// <summary>
    /// The folder holding a built terminal (<c>index.html</c> plus Vite's <c>assets/</c>), or
    /// <c>null</c> when there is none. The web root is checked first because ASP.NET sets it to
    /// exactly this folder in a published app; the content-root copy covers a bundle staged by
    /// hand next to the project.
    /// </summary>
    internal static string? Resolve(IWebHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);

        foreach (var candidate in Candidates(environment))
        {
            if (!string.IsNullOrWhiteSpace(candidate) &&
                File.Exists(Path.Combine(candidate, IndexFileName)))
            {
                return Path.GetFullPath(candidate);
            }
        }

        return null;
    }

    /// <summary>The one document every terminal request is answered with.</summary>
    internal static string IndexPath(string terminalRoot) => Path.Combine(terminalRoot, IndexFileName);

    /// <summary>
    /// True for a path that belongs to the API, not to the terminal. An unknown endpoint must
    /// answer <c>404</c> rather than a <c>200</c> full of HTML — otherwise the typed client would
    /// try to parse a document as JSON and report a parse failure instead of "not found".
    /// </summary>
    internal static bool IsReservedPath(PathString path) =>
        path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWithSegments("/openapi", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string?> Candidates(IWebHostEnvironment environment)
    {
        yield return environment.WebRootPath;
        yield return Path.Combine(AppContext.BaseDirectory, "wwwroot");

        if (!string.IsNullOrWhiteSpace(environment.ContentRootPath))
        {
            yield return Path.Combine(environment.ContentRootPath, "wwwroot");
        }
    }
}
