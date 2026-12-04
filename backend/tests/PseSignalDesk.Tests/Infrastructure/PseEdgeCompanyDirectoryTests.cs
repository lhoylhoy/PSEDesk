using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.Infrastructure.Diagnostics;
using PseSignalDesk.Infrastructure.MarketData;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Infrastructure.MarketData.PseEdge;

namespace PseSignalDesk.Tests.Infrastructure;

/// <summary>
/// The traded universe is the exchange's own company directory, not a compiled list. These cases
/// pin the three things that decide whether the screen starts from the whole market: the page
/// parser, the sector mapping the rest of the desk groups on, and the honest behaviour when the
/// directory cannot be read at all.
/// </summary>
public sealed class PseEdgeCompanyDirectoryTests
{
    /// <summary>The directory's real row shape: five cells, header included, entities encoded.</summary>
    private static string DirectoryPage(params string[] rows) =>
        "<html><body><span class=\"count\">[1 / 6] [Total 284]</span><table><tbody>" +
        "<tr><th>Company Name</th><th>Stock Symbol</th><th>Sector</th><th>Subsector</th><th>Listing Date</th></tr>" +
        string.Concat(rows) +
        "</tbody></table></body></html>";

    private static string Row(string company, string symbol, string sector, string subsector) =>
        $"<tr><td>{company}</td><td>{symbol}</td><td>{sector}</td><td>{subsector}</td><td>Jan 08, 1948</td></tr>";

    [Fact]
    public void A_page_reads_the_five_printed_columns_and_drops_the_header()
    {
        var page = DirectoryPage(
            Row("Ayala Corporation", "AC", "Holding Firms", "Holding Firms"),
            Row("Semirara Mining and Power Corporation", "SCC", "Mining and Oil", "Mining"),
            Row("Bloomberry Resorts Corporation", "BLOOM", "Services", "Casinos &amp; Gaming"));

        var listings = PseEdgeCompanyDirectory.ParsePage(page);

        Assert.Equal(3, listings.Count);
        Assert.Equal(new[] { "AC", "SCC", "BLOOM" }, listings.Select(listing => listing.Symbol));

        // The symbol is normalised for lookups; the entity in the subsector cell is decoded so the
        // sector map sees text rather than markup.
        var bloom = listings[2];
        Assert.Equal("Bloomberry Resorts Corporation", bloom.CompanyName);
        Assert.Equal("Casinos & Gaming", bloom.Subsector);
    }

    [Fact]
    public void An_exchange_traded_fund_is_not_part_of_an_equity_screen()
    {
        var page = DirectoryPage(
            Row("Ayala Corporation", "AC", "Holding Firms", "Holding Firms"),
            Row("ATR FAMI Philippine Equity Exchange Traded Fund, Inc.", "AETF", "ETF", "ETF-Equity"));

        var listings = PseEdgeCompanyDirectory.ParsePage(page);

        Assert.Equal("AC", Assert.Single(listings).Symbol);
    }

    [Theory]
    [InlineData("Financials", "Banks", "Financials")]
    [InlineData("Financials", "Other Financial Institutions", "Financials")]
    [InlineData("Holding Firms", "Holding Firms", "Holding Firms")]
    [InlineData("PROPERTY", "PROPERTY", "Property")]
    [InlineData("Mining and Oil", "Mining", "Mining")]
    [InlineData("Mining and Oil", "Oil", "Industrials")]
    [InlineData("Industrial", "Electricity, Energy, Power & Water", "Utilities")]
    [InlineData("Industrial", "Food, Beverage & Tobacco", "Consumer")]
    [InlineData("Industrial", "Chemicals", "Industrials")]
    [InlineData("Services", "Telecommunications", "Telecommunications")]
    [InlineData("Services", "Retail", "Consumer")]
    [InlineData("Services", "Media", "Services")]
    [InlineData("Small, Medium & Emerging Board", "Small, Medium & Emerging Board", "Unclassified")]
    [InlineData("", "", "Unclassified")]
    public void The_exchange_vocabulary_maps_into_the_desks_sector_buckets(
        string sector,
        string subsector,
        string expected) =>
        Assert.Equal(expected, PseEdgeCompanyDirectory.NormalizeSector(sector, subsector));

    [Fact]
    public async Task The_directory_walks_pages_until_one_adds_no_row_and_is_then_cached()
    {
        var handler = new DirectoryHandler();
        var directory = CreateDirectory(handler);

        var listings = await directory.FetchAsync(CancellationToken.None);

        // Page one prints two names, page two one new name, page three nothing: the walk stops
        // there instead of trusting a configured page count.
        Assert.Equal(new[] { "AC", "SCC", "XYZ" }, listings.Select(listing => listing.Symbol));
        Assert.Equal(3, handler.PageRequests.Count);

        var again = await directory.FetchAsync(CancellationToken.None);

        Assert.Equal(3, again.Count);
        Assert.Equal(3, handler.PageRequests.Count);
    }

    [Fact]
    public async Task An_unreadable_directory_returns_no_listing_and_reports_a_failure()
    {
        var registry = new FeedHealthRegistry();
        var directory = CreateDirectory(new FailingHandler(), registry);

        var listings = await directory.FetchAsync(CancellationToken.None);

        Assert.Empty(listings);

        var feed = registry.Snapshot().Single(source => source.Source == FeedSource.PseEdgeDirectory);

        Assert.Equal(FeedStatus.Failed, feed.Status);
        Assert.Equal(1, feed.Failures);
    }

    private static PseEdgeCompanyDirectory CreateDirectory(
        HttpMessageHandler handler,
        IFeedHealthRegistry? feedHealth = null) =>
        new(
            new HttpClient(handler),
            new MarketDataOptions { RequestTimeoutSeconds = 5 },
            new MarketDataCache(),
            NullLogger<PseEdgeCompanyDirectory>.Instance,
            feedHealth);

    /// <summary>Three pages: two rows, one new row, then an empty page.</summary>
    private sealed class DirectoryHandler : HttpMessageHandler
    {
        public List<int> PageRequests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var uri = request.RequestUri?.ToString() ?? string.Empty;
            var page = uri.Contains("pageNo=2", StringComparison.Ordinal)
                ? 2
                : uri.Contains("pageNo=3", StringComparison.Ordinal) ? 3 : 1;

            PageRequests.Add(page);

            var html = page switch
            {
                1 => DirectoryPage(
                    Row("Ayala Corporation", "AC", "Holding Firms", "Holding Firms"),
                    Row("Semirara Mining and Power Corporation", "SCC", "Mining and Oil", "Mining")),
                2 => DirectoryPage(Row("XYZ Holdings, Inc.", "XYZ", "Services", "Media")),
                _ => DirectoryPage()
            };

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(html, Encoding.UTF8, "text/html")
            });
        }
    }

    private sealed class FailingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
    }
}
