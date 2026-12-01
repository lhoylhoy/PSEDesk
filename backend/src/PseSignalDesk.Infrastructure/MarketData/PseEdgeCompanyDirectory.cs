using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PseSignalDesk.Application.Interfaces;
using PseSignalDesk.Application.Models;
using PseSignalDesk.Application.Services;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.Infrastructure.Diagnostics;

namespace PseSignalDesk.Infrastructure.MarketData;

/// <summary>
/// One row of PSE Edge's company directory, exactly as the exchange prints it:
/// <c>Company Name | Stock Symbol | Sector | Subsector | Listing Date</c>.
/// <para>
/// The sector and subsector are the exchange's own vocabulary (<c>Industrial</c>,
/// <c>Mining and Oil</c>, <c>Services</c> …), not the desk's, so the desk's sector buckets are
/// derived from them by <see cref="PseEdgeCompanyDirectory.NormalizeSector"/> rather than written
/// into the row. Nothing here carries a price, a turnover figure or an opinion.
/// </para>
/// </summary>
internal sealed record ExchangeListing(string Symbol, string CompanyName, string Sector, string Subsector);

/// <summary>
/// The exchange's own list of listed companies — the desk's traded universe, discovered live.
/// <para>
/// Before this source existed the universe was <see cref="PseTickerCatalog"/>, a 64-name list
/// compiled into the binary. That list decided which names could ever appear in a Top 10, which
/// made the screen's output depend on an edit rather than on the tape. The directory endpoint
/// (<c>companyDirectory/search.ax</c>, observed 2026-12-01: <b>284 companies</b> over six pages of
/// fifty) answers every listing the exchange publishes, with its sector and subsector, so the
/// screen now starts from the whole market and the PHP 5,000,000 liquidity floor — not a literal
/// in a source file — decides who survives it.
/// </para>
/// <para>
/// The catalog is still used, but only as <b>metadata</b>: company-name aliases, disclosure
/// attribution patterns and a curated sector for the names it knows. It is no longer the
/// universe, and a name absent from it is fetched, scored and ranked exactly like any other.
/// </para>
/// <para>
/// This source never decides what a missing directory means; the caller does. A <b>run</b> refuses
/// to rank without it (the desk will not substitute a curated list for the market), while a search
/// box keeps answering from <see cref="LastKnown"/>. Reporting the failure through
/// <c>FeedSource.PseEdgeDirectory</c> is what makes an operator see it.
/// </para>
/// </summary>
internal sealed class PseEdgeCompanyDirectory
{
    /// <summary>Listing status changes a few times a year, so the directory outlives a session.</summary>
    internal const int DefaultCacheMinutes = 720;

    /// <summary>The cache key the whole directory is stored under.</summary>
    internal const string CacheKey = "edge-company-directory";

    /// <summary>The bucket for a listing whose industry the exchange does not print (its SME board).</summary>
    internal const string Unclassified = "Unclassified";

    /// <summary>The exchange's sector label for an exchange-traded fund, excluded from an equity screen.</summary>
    private const string EtfSector = "ETF";

    private static readonly Regex TableRowRegex = new(
        "<tr[^>]*>(?<row>.*?)</tr>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex TableCellRegex = new(
        "<t[dh][^>]*>(?<cell>.*?)</t[dh]>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

    private readonly HttpClient _client;
    private readonly MarketDataOptions _options;
    private readonly MarketDataCache _cache;
    private readonly ILogger _logger;
    private readonly IFeedHealthRegistry _feedHealth;

    /// <summary>
    /// The last directory read, served from the shared cache so every provider instance sees it: the
    /// typed HTTP client is transient, and sync callers that cannot await a fetch — the terminal's
    /// name search, the research name resolver — read this instead of a compiled list. Empty until
    /// the first successful read, which is the honest answer: "no directory yet".
    /// </summary>
    internal IReadOnlyList<ExchangeListing> LastKnown =>
        _cache.TryPeek<IReadOnlyList<ExchangeListing>>(CacheKey, CacheTimeToLive, out var listings)
            ? listings
            : Array.Empty<ExchangeListing>();

    public PseEdgeCompanyDirectory(
        HttpClient httpClient,
        MarketDataOptions options,
        MarketDataCache cache,
        ILogger logger,
        IFeedHealthRegistry? feedHealth = null)
    {
        _client = httpClient;
        _options = options;
        _cache = cache;
        _logger = logger;
        _feedHealth = feedHealth ?? new FeedHealthRegistry();
    }

    private TimeSpan CacheTimeToLive =>
        TimeSpan.FromMinutes(
            _options.PseEdgeCompanyDirectoryCacheMinutes > 0
                ? _options.PseEdgeCompanyDirectoryCacheMinutes
                : DefaultCacheMinutes);

    private int MaxPages => _options.PseEdgeCompanyDirectoryMaxPages > 0
        ? _options.PseEdgeCompanyDirectoryMaxPages
        : 12;

    /// <summary>
    /// Every equity the exchange lists, de-duplicated by symbol and ordered as the directory
    /// prints it. An empty list means the directory could not be read — never "the exchange lists
    /// nothing" — and the caller decides what that means: a run fails, a search falls back.
    /// </summary>
    public async Task<IReadOnlyList<ExchangeListing>> FetchAsync(CancellationToken cancellationToken)
    {
        try
        {
            var listings = await _cache.GetOrAddAsync<IReadOnlyList<ExchangeListing>>(
                CacheKey,
                CacheTimeToLive,
                DownloadAsync,
                cancellationToken);

            if (listings.Count == 0)
            {
                _feedHealth.RecordSkipped(
                    FeedSource.PseEdgeDirectory,
                    "the directory answered but printed no parseable listing row.");

                return Array.Empty<ExchangeListing>();
            }

            _feedHealth.RecordSuccess(
                FeedSource.PseEdgeDirectory,
                $"{listings.Count} listed equity symbol(s) discovered from the exchange directory.",
                listings.Count);

            return listings;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A caller abort (tab closed, horizon switch) is never a feed failure.
            throw;
        }
        catch (MarketDataUnavailableException ex)
        {
            // The caller decides what a missing directory means: a run refuses to rank (it will not
            // substitute a curated list), while a search box falls back to the last known rows.
            _logger.LogWarning(
                "PSE Edge company directory unavailable ({Reason}); there is no live universe to rank " +
                "until the exchange answers again.",
                ex.Message);

            _feedHealth.RecordFailure(FeedSource.PseEdgeDirectory, ex.Message);

            return Array.Empty<ExchangeListing>();
        }
    }

    /// <summary>
    /// Walks the directory's pages until one prints no new row. The pager answers a fixed fifty
    /// rows per page and reports its own total (<c>[Total 284]</c>), so a page that adds nothing is
    /// the reliable end-of-list signal — more reliable than trusting a configured page count.
    /// </summary>
    private async Task<IReadOnlyList<ExchangeListing>> DownloadAsync()
    {
        var bySymbol = new Dictionary<string, ExchangeListing>(StringComparer.OrdinalIgnoreCase);
        var ordered = new List<ExchangeListing>();

        for (var page = 1; page <= MaxPages; page++)
        {
            IReadOnlyList<ExchangeListing> rows;

            try
            {
                var html = await DownloadPageAsync(page);
                rows = ParsePage(html);
            }
            catch (MarketDataUnavailableException ex) when (page > 1)
            {
                // The first page is the contract; a later page is best-effort, exactly like the
                // disclosure pager. Losing page five must not discard pages one to four.
                _logger.LogWarning(
                    "PSE Edge company directory page {Page} failed ({Reason}); keeping the {Count} " +
                    "listing(s) already read.",
                    page,
                    ex.Message,
                    ordered.Count);
                break;
            }

            var added = 0;

            foreach (var row in rows)
            {
                if (bySymbol.TryAdd(row.Symbol, row))
                {
                    ordered.Add(row);
                    added++;
                }
            }

            if (added == 0)
            {
                break;
            }
        }

        if (ordered.Count > 0)
        {
            _logger.LogInformation(
                "PSE Edge company directory: {Count} listed equity symbol(s) discovered live.",
                ordered.Count);
        }

        return ordered;
    }

    private Task<string> DownloadPageAsync(int page)
    {
        var separator = _options.PseEdgeCompanyDirectoryUrl.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        var url = $"{_options.PseEdgeCompanyDirectoryUrl}{separator}pageNo={page.ToString(CultureInfo.InvariantCulture)}";

        return SendAsync(
            new HttpRequestMessage(HttpMethod.Get, url),
            $"company directory page {page}");
    }

    /// <summary>
    /// Reads one directory page. A row is kept only when it prints the five cells the table
    /// declares and a non-blank symbol; the header row, the pager and the exchange-traded fund are
    /// dropped here rather than by every caller.
    /// </summary>
    internal static IReadOnlyList<ExchangeListing> ParsePage(string? html)
    {
        var rows = new List<ExchangeListing>();

        foreach (Match rowMatch in TableRowRegex.Matches(html ?? string.Empty))
        {
            var cells = TableCellRegex.Matches(rowMatch.Groups["row"].Value)
                .Select(cell => CleanText(cell.Groups["cell"].Value))
                .ToList();

            if (cells.Count != 5)
            {
                continue;
            }

            var companyName = cells[0];
            var symbol = cells[1].Trim().ToUpperInvariant();
            var sector = cells[2];
            var subsector = cells[3];

            if (companyName.Length == 0 || symbol.Length == 0 || symbol.Length > 10)
            {
                continue;
            }

            if (string.Equals(symbol, "Stock Symbol", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // An ETF is a fund, not an issuer: no fundamentals, no board lot the desk publishes
            // and no place in a Top 10 of stocks.
            if (sector.StartsWith(EtfSector, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            rows.Add(new ExchangeListing(symbol, companyName, sector, subsector));
        }

        return rows;
    }

    /// <summary>
    /// The desk's sector bucket for one exchange row. Sector rotation, peer valuation and the
    /// desk's own sector caps all group on a small vocabulary while the exchange prints a
    /// different one, so the mapping is explicit and total: every row lands in a bucket, and a row
    /// the map does not know is reported as <c>Unclassified</c> instead of being invented into an
    /// industry it may not belong to.
    /// </summary>
    internal static string NormalizeSector(string? sector, string? subsector)
    {
        var sectorText = (sector ?? string.Empty).Trim();
        var subsectorText = (subsector ?? string.Empty).Trim();

        if (sectorText.Length == 0)
        {
            return Unclassified;
        }

        if (sectorText.StartsWith("Financials", StringComparison.OrdinalIgnoreCase))
        {
            return "Financials";
        }

        if (sectorText.StartsWith("Holding Firms", StringComparison.OrdinalIgnoreCase))
        {
            return "Holding Firms";
        }

        if (sectorText.StartsWith("Property", StringComparison.OrdinalIgnoreCase))
        {
            return "Property";
        }

        if (sectorText.StartsWith("Mining and Oil", StringComparison.OrdinalIgnoreCase))
        {
            // The exchange files crude refiners with the miners; the desk files them with the
            // industrials, which is where the curated catalog already puts Petron.
            return subsectorText.StartsWith("Oil", StringComparison.OrdinalIgnoreCase)
                ? "Industrials"
                : "Mining";
        }

        if (sectorText.StartsWith("Industrial", StringComparison.OrdinalIgnoreCase))
        {
            if (subsectorText.Contains("Electricity", StringComparison.OrdinalIgnoreCase) ||
                subsectorText.Contains("Power", StringComparison.OrdinalIgnoreCase))
            {
                return "Utilities";
            }

            return subsectorText.Contains("Food", StringComparison.OrdinalIgnoreCase)
                ? "Consumer"
                : "Industrials";
        }

        if (sectorText.StartsWith("Services", StringComparison.OrdinalIgnoreCase))
        {
            if (subsectorText.StartsWith("Telecommunications", StringComparison.OrdinalIgnoreCase))
            {
                return "Telecommunications";
            }

            return subsectorText.StartsWith("Retail", StringComparison.OrdinalIgnoreCase)
                ? "Consumer"
                : "Services";
        }

        return Unclassified;
    }

    /// <summary>
    /// The request itself. Every failure is raised as
    /// <see cref="MarketDataUnavailableException"/> so the cache never stores a non-page.
    /// </summary>
    private async Task<string> SendAsync(HttpRequestMessage request, string description)
    {
        using (request)
        {
            using var requestTimeout = new CancellationTokenSource();
            requestTimeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.RequestTimeoutSeconds)));

            try
            {
                using var response = await _client.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    requestTimeout.Token);

                if (!response.IsSuccessStatusCode)
                {
                    throw new MarketDataUnavailableException(
                        $"HTTP {(int)response.StatusCode} from PSE Edge for {description}");
                }

                var body = await response.Content.ReadAsStringAsync(requestTimeout.Token);

                if (string.IsNullOrWhiteSpace(body))
                {
                    throw new MarketDataUnavailableException($"PSE Edge returned an empty body for {description}");
                }

                return body;
            }
            catch (OperationCanceledException ex)
            {
                throw new MarketDataUnavailableException(
                    $"PSE Edge did not answer for {description} within {_options.RequestTimeoutSeconds}s",
                    ex);
            }
            catch (HttpRequestException ex)
            {
                throw new MarketDataUnavailableException($"Could not reach PSE Edge for {description}", ex);
            }
        }
    }

    /// <summary>Strips markup, decodes entities and collapses whitespace.</summary>
    private static string CleanText(string raw)
    {
        var text = Regex.Replace(raw ?? string.Empty, "<.*?>", " ");
        text = WebUtility.HtmlDecode(text);

        return Regex.Replace(text, "\\s+", " ").Trim();
    }
}
