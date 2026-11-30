using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PseSignalDesk.Application.Interfaces;
using PseSignalDesk.Application.Models;
using PseSignalDesk.Application.Services;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.Infrastructure.Diagnostics;

namespace PseSignalDesk.Infrastructure.MarketData;

/// <summary>
/// Parses PSE Edge Form 13-1 (<c>Change in Shareholdings of Directors and Principal Officers</c>)
/// filings via <c>openDiscViewer.do?edge_no=...</c> -> <c>downloadHtml.do?file_id=...</c>.
/// Keeps common-share transactions only (excluding preferred series) and skips any <c>EdgeNo</c>
/// already persisted in SQLite. Soft-fails and records to <see cref="FeedSource.PseEdgeInsiders"/>.
/// </summary>
internal sealed class PseEdgeInsiderSource
{
    private const int DefaultCacheMinutes = 1440;
    private const int InsiderLookbackDays = 90;

    private static readonly Regex FileIdRegex = new(
        @"downloadHtml\.do\?file_id=(?<id>\d+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TableRowRegex = new(
        "<tr[^>]*>(?<row>.*?)</tr>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex TableCellRegex = new(
        "<t[dh][^>]*>(?<cell>.*?)</t[dh]>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly string[] TransactionDateFormats =
    {
        "MMM d, yyyy",
        "MMM dd, yyyy",
        "MMMM d, yyyy",
        "MMMM dd, yyyy",
        "M/d/yyyy",
        "MM/dd/yyyy",
        "yyyy-MM-dd"
    };

    private readonly HttpClient _client;
    private readonly MarketDataOptions _options;
    private readonly MarketDataCache _cache;
    private readonly ILogger _logger;
    private readonly IFeedHealthRegistry _feedHealth;

    public PseEdgeInsiderSource(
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

    private TimeSpan CacheTtl =>
        TimeSpan.FromMinutes(
            _options.PseEdgeInsidersCacheMinutes > 0
                ? _options.PseEdgeInsidersCacheMinutes
                : DefaultCacheMinutes);

    public async Task<IReadOnlyList<InsiderTransaction>> FetchAsync(
        string ticker,
        IReadOnlyList<StockDisclosure> disclosures,
        DateOnly sessionDate,
        IReadOnlySet<string> knownEdgeNos,
        CancellationToken cancellationToken)
    {
        var symbol = (ticker ?? string.Empty).Trim().ToUpperInvariant();
        if (symbol.Length == 0 || disclosures.Count == 0)
        {
            return Array.Empty<InsiderTransaction>();
        }

        var cutoff = sessionDate.AddDays(-InsiderLookbackDays);
        var maxFilings = Math.Max(0, _options.MaxInsiderFilingsPerTicker);
        if (maxFilings == 0)
        {
            return Array.Empty<InsiderTransaction>();
        }

        var candidates = disclosures
            .Where(d => !string.IsNullOrWhiteSpace(d.EdgeNo) &&
                        d.Date <= sessionDate &&
                        d.Date >= cutoff &&
                        PseDisclosureClassifier.Classify(d.Headline).Category == DisclosureCategory.FORM_13_1)
            .GroupBy(d => d.EdgeNo!, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(d => d.Date).First())
            .Where(d => !knownEdgeNos.Contains(d.EdgeNo!))
            .OrderByDescending(d => d.Date)
            .Take(maxFilings)
            .ToList();

        if (candidates.Count == 0)
        {
            return Array.Empty<InsiderTransaction>();
        }

        var parsed = new List<InsiderTransaction>();

        await Parallel.ForEachAsync(
            candidates,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = 5,
                CancellationToken = cancellationToken
            },
            async (filing, token) =>
            {
                var edgeNo = filing.EdgeNo!.Trim();

                try
                {
                    var viewerUrl = $"{_options.PseEdgeDisclosureViewerUrl}?edge_no={Uri.EscapeDataString(edgeNo)}";
                    var viewerHtml = await _cache.GetOrAddAsync(
                        $"edge-disc-viewer:{edgeNo}",
                        CacheTtl,
                        () => DownloadAsync(viewerUrl, $"Form 13-1 viewer {edgeNo}"),
                        token);

                    var fileId = ExtractDownloadHtmlFileId(viewerHtml);
                    if (fileId is null)
                    {
                        _feedHealth.RecordSkipped(
                            FeedSource.PseEdgeInsiders,
                            $"{symbol} ({edgeNo}): viewer had no HTML filing attachment.");
                        return;
                    }

                    var bodyUrl = $"{_options.PseEdgeDownloadHtmlUrl}?file_id={Uri.EscapeDataString(fileId)}";
                    var bodyHtml = await _cache.GetOrAddAsync(
                        $"edge-disc-html:{fileId}",
                        CacheTtl,
                        () => DownloadAsync(bodyUrl, $"Form 13-1 body {fileId}"),
                        token);

                    var rows = ParseForm13_1Html(bodyHtml, symbol, edgeNo, filing.Date);
                    if (rows.Count > 0)
                    {
                        lock (parsed)
                        {
                            parsed.AddRange(rows);
                        }

                        _feedHealth.RecordSuccess(
                            FeedSource.PseEdgeInsiders,
                            $"{symbol} ({edgeNo}): {rows.Count} insider trade(s).",
                            rows.Count);
                    }
                    else
                    {
                        _feedHealth.RecordSkipped(
                            FeedSource.PseEdgeInsiders,
                            $"{symbol} ({edgeNo}): no common-share buy/sell rows.");
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (MarketDataUnavailableException ex)
                {
                    _logger.LogWarning(
                        "PSE Edge Form 13-1 unavailable for {Ticker} ({EdgeNo}): {Reason}",
                        symbol,
                        edgeNo,
                        ex.Message);
                    _feedHealth.RecordFailure(FeedSource.PseEdgeInsiders, $"{symbol} ({edgeNo}): {ex.Message}");
                }
            });

        return parsed
            .OrderByDescending(t => t.AnnouncedDate)
            .ThenBy(t => t.RowOrdinal)
            .ToList();
    }

    internal static string? ExtractDownloadHtmlFileId(string viewerHtml)
    {
        if (string.IsNullOrWhiteSpace(viewerHtml))
        {
            return null;
        }

        var match = FileIdRegex.Match(viewerHtml);
        return match.Success ? match.Groups["id"].Value : null;
    }

    internal static IReadOnlyList<InsiderTransaction> ParseForm13_1Html(
        string html,
        string ticker,
        string edgeNo,
        DateOnly announcedDate)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return Array.Empty<InsiderTransaction>();
        }

        var symbol = (ticker ?? string.Empty).Trim().ToUpperInvariant();
        var insiderName = string.Empty;
        var insiderRole = string.Empty;
        var results = new List<InsiderTransaction>();
        var ordinal = 0;

        foreach (Match rowMatch in TableRowRegex.Matches(html))
        {
            var cells = ReadCells(rowMatch.Groups["row"].Value);
            if (cells.Count < 2)
            {
                continue;
            }

            if (cells.Count == 2)
            {
                if (cells[0].Contains("Name of Person", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(cells[1]))
                {
                    insiderName = Truncate(cells[1], 200);
                    continue;
                }

                if (cells[0].Contains("Position/Designation", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(cells[1]))
                {
                    insiderRole = Truncate(cells[1], 120);
                    continue;
                }
            }

            if (cells.Count < 4)
            {
                continue;
            }

            var security = cells[0];
            if (!IsCommonSecurity(security, symbol))
            {
                continue;
            }

            if (!TryParseDirection(cells[3], out var direction))
            {
                continue;
            }

            if (!TryParseShares(cells[2], out var shares) || shares <= 0)
            {
                continue;
            }

            var txDate = TryParseDate(cells[1]);
            var price = cells.Count > 4 ? ParseDecimal(cells[4]) : null;
            if (price is <= 0m)
            {
                price = null;
            }

            var ownershipForm = cells.Count > 5 ? NormalizeOwnershipForm(cells[5]) : string.Empty;
            var totalValue = price.HasValue
                ? decimal.Round(shares * price.Value, 2, MidpointRounding.AwayFromZero)
                : (decimal?)null;

            ordinal++;
            results.Add(new InsiderTransaction
            {
                Ticker = symbol,
                EdgeNo = edgeNo,
                RowOrdinal = ordinal,
                AnnouncedDate = announcedDate,
                TransactionDate = txDate,
                InsiderName = insiderName,
                InsiderRole = insiderRole,
                SecurityType = Truncate(security, 64),
                Direction = direction,
                Shares = shares,
                PricePerSharePhp = price,
                TotalValuePhp = totalValue,
                OwnershipForm = ownershipForm
            });
        }

        return results;
    }

    private static bool IsCommonSecurity(string security, string symbol)
    {
        if (string.IsNullOrWhiteSpace(security))
        {
            return false;
        }

        if (security.Contains("Preferred", StringComparison.OrdinalIgnoreCase) ||
            security.Contains("Pref.", StringComparison.OrdinalIgnoreCase) ||
            security.Contains("Warrant", StringComparison.OrdinalIgnoreCase) ||
            security.Contains("Bond", StringComparison.OrdinalIgnoreCase) ||
            security.Contains("Note", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return security.Contains("Common", StringComparison.OrdinalIgnoreCase) ||
               security.Equals(symbol, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseDirection(string raw, out InsiderTransactionDirection direction)
    {
        var token = (raw ?? string.Empty).Trim().ToUpperInvariant();
        if (token is "A" or "ACQUIRED" or "BUY")
        {
            direction = InsiderTransactionDirection.ACQUIRED;
            return true;
        }

        if (token is "D" or "DISPOSED" or "SELL")
        {
            direction = InsiderTransactionDirection.DISPOSED;
            return true;
        }

        direction = default;
        return false;
    }

    private static string NormalizeOwnershipForm(string raw)
    {
        var token = (raw ?? string.Empty).Trim().ToUpperInvariant();
        return token switch
        {
            "D" or "DIRECT" => "DIRECT",
            "I" or "INDIRECT" => "INDIRECT",
            _ => string.Empty
        };
    }

    private static bool TryParseShares(string raw, out long shares)
    {
        var cleaned = (raw ?? string.Empty).Replace(",", string.Empty, StringComparison.Ordinal).Trim();
        if (long.TryParse(cleaned, NumberStyles.Integer, CultureInfo.InvariantCulture, out shares))
        {
            return true;
        }

        if (decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var dec) && dec > 0m)
        {
            shares = (long)decimal.Truncate(dec);
            return shares > 0;
        }

        shares = 0;
        return false;
    }

    private static DateOnly? TryParseDate(string raw)
    {
        var cleaned = Regex.Replace((raw ?? string.Empty).Trim(), @"\s+", " ");
        return DateOnly.TryParseExact(
            cleaned,
            TransactionDateFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed)
            ? parsed
            : null;
    }

    private static decimal? ParseDecimal(string raw)
    {
        var text = (raw ?? string.Empty)
            .Replace(",", string.Empty, StringComparison.Ordinal)
            .Replace("PHP", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("PhP", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("Php", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("₱", string.Empty, StringComparison.Ordinal)
            .Trim();

        return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    private static List<string> ReadCells(string rowHtml)
    {
        var cells = new List<string>();
        foreach (Match cellMatch in TableCellRegex.Matches(rowHtml))
        {
            cells.Add(CleanText(cellMatch.Groups["cell"].Value));
        }

        return cells;
    }

    private static string CleanText(string raw)
    {
        var text = Regex.Replace(raw ?? string.Empty, "<.*?>", " ");
        text = WebUtility.HtmlDecode(text);
        return Regex.Replace(text, "\\s+", " ").Trim();
    }

    private static string Truncate(string value, int maxLen) =>
        value.Length <= maxLen ? value : value[..maxLen];

    private Task<string> DownloadAsync(string url, string description) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Get, url), description);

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
}
