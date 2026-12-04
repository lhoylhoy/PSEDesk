using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.Infrastructure.MarketData;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Infrastructure.MarketData.PseEdge;

namespace PseSignalDesk.Tests.Infrastructure;

public sealed class PseEdgeDisclosureBodySourceTests
{
    [Fact]
    public void ExtractPlainTextExcerpt_strips_scripts_styles_tags_and_decodes_entities()
    {
        var html = """
            <html>
            <head>
              <style>.hdr { color: red; }</style>
              <script>alert('ignore me');</script>
            </head>
            <body>
              <div>Q3 2026 Consolidated Net Income &amp; Revenue</div>
              <table><tr><td>Revenue USD 680M (+11% YoY)</td><td>EBITDA margin 64.2%</td></tr></table>
              <p>Terminal throughput rose across Asia &amp; Americas.</p>
            </body>
            </html>
            """;

        var excerpt = PseEdgeDisclosureBodySource.ExtractPlainTextExcerpt(html, 500);

        Assert.DoesNotContain("alert(", excerpt, StringComparison.Ordinal);
        Assert.DoesNotContain(".hdr", excerpt, StringComparison.Ordinal);
        Assert.Contains("Q3 2026 Consolidated Net Income & Revenue", excerpt, StringComparison.Ordinal);
        Assert.Contains("Revenue USD 680M (+11% YoY)", excerpt, StringComparison.Ordinal);
        Assert.Contains("EBITDA margin 64.2%", excerpt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FetchAsync_fetches_material_filings_skips_form_13_1_and_caps_total_downloads()
    {
        var sessionDate = new DateOnly(2026, 11, 28);
        var requestedUrls = new List<string>();
        var handler = new StubHandler(url =>
        {
            requestedUrls.Add(url);
            if (url.Contains("openDiscViewer.do", StringComparison.Ordinal))
            {
                var edge = url.Split("edge_no=")[1];
                if (edge == "EDGE-NOFILE")
                {
                    return "<html><body>No HTML attachment</body></html>";
                }

                var fileId = edge == "EDGE-17Q" ? "901" : "902";
                return $"<html><body><iframe src=\"/downloadHtml.do?file_id={fileId}\"></iframe></body></html>";
            }

            if (url.Contains("file_id=901", StringComparison.Ordinal))
            {
                return "<html><body><p>Consolidated net income rose 14.5% YoY on port volume growth.</p></body></html>";
            }

            return "<html><body><p>Cash dividend of PHP 1.25 per common share declared.</p></body></html>";
        });

        var options = new MarketDataOptions
        {
            EnablePseEdgeDisclosureBodies = true,
            MaxDisclosureBodiesPerRun = 2,
            MaxDisclosureBodyExcerptsPerTicker = 2,
            RequestTimeoutSeconds = 5
        };

        var source = new PseEdgeDisclosureBodySource(
            new HttpClient(handler),
            options,
            new MarketDataCache(),
            NullLogger.Instance);

        var input = new Dictionary<string, IReadOnlyList<StockDisclosure>>(StringComparer.OrdinalIgnoreCase)
        {
            ["ICT"] = new[]
            {
                new StockDisclosure(sessionDate, "Quarterly Report (17-Q)", "Earnings", "edge", EdgeNo: "EDGE-17Q"),
                new StockDisclosure(sessionDate.AddDays(-1), "Change in Shareholdings of Directors (13-1)", "Ownership", "edge", EdgeNo: "EDGE-13-1")
            },
            ["BDO"] = new[]
            {
                new StockDisclosure(sessionDate.AddDays(-2), "Declaration of Cash Dividends", "Dividend", "edge", EdgeNo: "EDGE-DIV")
            },
            ["MER"] = new[]
            {
                new StockDisclosure(sessionDate.AddDays(-5), "Annual Report (17-A)", "Filing", "edge", EdgeNo: "EDGE-SKIPPED-CAP")
            }
        };

        var excerpts = await source.FetchAsync(input, sessionDate, CancellationToken.None);

        Assert.Equal(2, excerpts.Count);
        Assert.True(excerpts.TryGetValue("ICT", out var ictExcerpts));
        var ict = Assert.Single(ictExcerpts!);
        Assert.Equal("FORM_17Q", ict.Category);
        Assert.Contains("14.5% YoY", ict.Excerpt, StringComparison.Ordinal);

        Assert.True(excerpts.TryGetValue("BDO", out var bdoExcerpts));
        Assert.Equal("DIVIDEND", Assert.Single(bdoExcerpts!).Category);

        Assert.DoesNotContain(requestedUrls, u => u.Contains("EDGE-13-1", StringComparison.Ordinal));
        Assert.DoesNotContain(requestedUrls, u => u.Contains("EDGE-SKIPPED-CAP", StringComparison.Ordinal));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<string, string> _responder;

        public StubHandler(Func<string, string> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var html = _responder(request.RequestUri?.ToString() ?? string.Empty);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(html, Encoding.UTF8, "text/html")
            });
        }
    }
}
