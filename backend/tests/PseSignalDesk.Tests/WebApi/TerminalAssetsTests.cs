using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using PseSignalDesk.WebApi.Startup;

namespace PseSignalDesk.Tests.WebApi;

/// <summary>
/// The terminal is the other half of the app: `npm run package` publishes the Vite bundle into the
/// API's wwwroot so one origin serves both. These cases pin where that folder is looked for, and
/// the one thing the single-page fallback must never do — answer an API path with a document.
/// </summary>
public sealed class TerminalAssetsTests
{
    [Fact]
    public void Resolve_returns_the_web_root_when_it_holds_the_shell()
    {
        using var root = new TemporaryFolder();

        var webRoot = root.CreateFolder("wwwroot");
        root.WriteFile("wwwroot", "index.html", "<!doctype html>");

        var resolved = TerminalAssets.Resolve(new FakeHostEnvironment(root.Path, webRoot));

        Assert.Equal(Path.GetFullPath(webRoot), resolved);
    }

    [Fact]
    public void Resolve_falls_back_to_a_wwwroot_beside_the_content_root()
    {
        using var root = new TemporaryFolder();

        // A web root the host computed before the bundle was staged: no shell in it.
        var emptyWebRoot = root.CreateFolder("public");
        root.CreateFolder("wwwroot");
        root.WriteFile("wwwroot", "index.html", "<!doctype html>");

        var resolved = TerminalAssets.Resolve(new FakeHostEnvironment(root.Path, emptyWebRoot));

        Assert.Equal(Path.GetFullPath(Path.Combine(root.Path, "wwwroot")), resolved);
    }

    [Fact]
    public void Resolve_returns_null_when_no_terminal_was_built()
    {
        using var root = new TemporaryFolder();
        var webRoot = root.CreateFolder("public");

        // A dev desk: the Vite server is the terminal and this API answers JSON only.
        Assert.Null(TerminalAssets.Resolve(new FakeHostEnvironment(root.Path, webRoot)));
    }

    [Fact]
    public void Resolve_ignores_an_empty_web_root_and_walks_on()
    {
        using var root = new TemporaryFolder();

        root.CreateFolder("wwwroot");
        root.WriteFile("wwwroot", "index.html", "<!doctype html>");

        Assert.Equal(
            Path.GetFullPath(Path.Combine(root.Path, "wwwroot")),
            TerminalAssets.Resolve(new FakeHostEnvironment(root.Path, string.Empty)));
    }

    [Theory]
    [InlineData("/api")]
    [InlineData("/api/signals/latest")]
    [InlineData("/API/signals/latest")]
    [InlineData("/health")]
    [InlineData("/openapi/v1.json")]
    public void IsReservedPath_claims_the_api_namespaces(string path) =>
        Assert.True(TerminalAssets.IsReservedPath(new PathString(path)));

    [Theory]
    [InlineData("/")]
    [InlineData("/index.html")]
    [InlineData("/assets/index-4f2c.js")]
    [InlineData("/apifoo")]
    [InlineData("/healthcheck")]
    public void IsReservedPath_leaves_the_terminal_and_its_lookalikes_alone(string path) =>
        Assert.False(TerminalAssets.IsReservedPath(new PathString(path)));

    [Theory]
    [InlineData("/assets/index-4f2c.js", TerminalAssets.ImmutableCacheControl)]
    [InlineData("/assets/vendor-radix-BlqUIqrB.js", TerminalAssets.ImmutableCacheControl)]
    [InlineData("/ASSETS/index-4f2c.js", TerminalAssets.ImmutableCacheControl)]
    [InlineData("/", TerminalAssets.RevalidateCacheControl)]
    [InlineData("/index.html", TerminalAssets.RevalidateCacheControl)]
    [InlineData("/sw.js", TerminalAssets.RevalidateCacheControl)]
    [InlineData("/manifest.webmanifest", TerminalAssets.RevalidateCacheControl)]
    [InlineData("/some/deep/link", TerminalAssets.RevalidateCacheControl)]
    public void CacheControlFor_pins_hashed_bundles_and_revalidates_the_shell(
        string path,
        string expected) =>
        Assert.Equal(expected, TerminalAssets.CacheControlFor(new PathString(path)));

    private sealed class FakeHostEnvironment : IWebHostEnvironment
    {
        public FakeHostEnvironment(string contentRootPath, string webRootPath)
        {
            ContentRootPath = contentRootPath;
            WebRootPath = webRootPath;
        }

        public string EnvironmentName { get; set; } = "Development";

        public string ApplicationName { get; set; } = "PseSignalDesk.Tests";

        public string ContentRootPath { get; set; }

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        public string WebRootPath { get; set; }

        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    /// <summary>A throwaway directory tree that is deleted even when an assertion fails.</summary>
    private sealed class TemporaryFolder : IDisposable
    {
        public TemporaryFolder() =>
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"psedesk-terminal-{Guid.NewGuid():N}");

        public string Path { get; }

        public string CreateFolder(string relativePath)
        {
            var folder = System.IO.Path.Combine(Path, relativePath);
            Directory.CreateDirectory(folder);

            return folder;
        }

        public void WriteFile(string folder, string fileName, string content)
        {
            Directory.CreateDirectory(System.IO.Path.Combine(Path, folder));
            File.WriteAllText(System.IO.Path.Combine(Path, folder, fileName), content);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                {
                    Directory.Delete(Path, recursive: true);
                }
            }
            catch (IOException)
            {
                // A leftover temp folder is not worth failing a green test over.
            }
        }
    }
}
