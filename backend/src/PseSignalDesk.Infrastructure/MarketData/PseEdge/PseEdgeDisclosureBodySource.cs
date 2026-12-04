using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Research;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Infrastructure.MarketData.PseEdge;

/// <summary>
/// Fetches compact plain-text body excerpts from material PSE Edge disclosure attachments
/// (<c>openDiscViewer.do?edge_no=...</c> -&gt; <c>downloadHtml.do?file_id=...</c>) for
/// top-screened candidates. Reuses the same <see cref="MarketDataCache"/> keys as
/// <see cref="PseEdgeInsiderSource"/> and soft-fails so upstream issues never block a run.
/// </summary>
internal sealed class PseEdgeDisclosureBodySource
{
    private const int DefaultCacheMinutes = 1440;
    private const int MaterialLookbackDays = 14;
    private const int MaxExcerptChars = 700;

    // These five run over remote HTML, so they are compiled as non-backtracking automata: a match
    // is linear in the input instead of exponential in a pathological one, and because the engine
    // cannot backtrack there is no timeout to tune. The `Singleline` lazy `.*?` in StripBlockRegex
    // was the only quadratic candidate (many unclosed openers in one body); NonBacktracking removes
    // that class of risk rather than capping it.
    private static readonly Regex FileIdRegex = new(
        @"downloadHtml\.do\?file_id=(?<id>\d+)",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    private static readonly Regex StripBlockRegex = new(
        @"<(?:script|style|head|noscript)\b[^>]*>.*?</(?:script|style|head|noscript)>",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking | RegexOptions.Singleline);

    private static readonly Regex BlockBreakRegex = new(
        @"<(?:/?(?:p|div|tr|li|h[1-6])|br\b[^>]*)>",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    private static readonly Regex HtmlTagRegex = new(
        "<[^>]+>",
        RegexOptions.NonBacktracking | RegexOptions.Singleline);

    private static readonly Regex WhitespaceRegex = new(
        @"\s+",
        RegexOptions.NonBacktracking);

    private readonly HttpClient _client;
    private readonly MarketDataOptions _options;
    private readonly MarketDataCache _cache;
    private readonly ILogger _logger;

    public PseEdgeDisclosureBodySource(
        HttpClient httpClient,
        MarketDataOptions options,
        MarketDataCache cache,
        ILogger logger)
    {
        _client = httpClient;
        _options = options;
        _cache = cache;
        _logger = logger;
    }

    private TimeSpan CacheTtl =>
        TimeSpan.FromMinutes(
            _options.PseEdgeDisclosureBodyCacheMinutes > 0
                ? _options.PseEdgeDisclosureBodyCacheMinutes
                : DefaultCacheMinutes);

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<DisclosureExcerptDto>>> FetchAsync(
        IReadOnlyDictionary<string, IReadOnlyList<StockDisclosure>> disclosuresByTicker,
        DateOnly sessionDate,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, IReadOnlyList<DisclosureExcerptDto>>(StringComparer.OrdinalIgnoreCase);

        if (!_options.EnablePseEdgeDisclosureBodies ||
            disclosuresByTicker.Count == 0 ||
            _options.MaxDisclosureBodiesPerRun <= 0 ||
            _options.MaxDisclosureBodyExcerptsPerTicker <= 0)
        {
            return result;
        }

        var cutoff = sessionDate.AddDays(-MaterialLookbackDays);
        var perTickerCap = _options.MaxDisclosureBodyExcerptsPerTicker;
        var runCap = _options.MaxDisclosureBodiesPerRun;

        var queue = new List<(string Ticker, DisclosureCategory Category, int Priority, StockDisclosure Filing)>();

        foreach (var (ticker, disclosures) in disclosuresByTicker)
        {
            if (string.IsNullOrWhiteSpace(ticker) || disclosures.Count == 0)
            {
                continue;
            }

            var perTicker = disclosures
                .Where(d => !string.IsNullOrWhiteSpace(d.EdgeNo) &&
                            d.Date <= sessionDate &&
                            d.Date >= cutoff)
                .GroupBy(d => d.EdgeNo!, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderByDescending(d => d.Date).First())
                .Select(d =>
                {
                    var classified = PseDisclosureClassifier.Classify(d.Headline);
                    return (Disclosure: d, classified.Category, Priority: PriorityFor(classified.Category));
                })
                .Where(item => item.Priority > 0)
                .OrderByDescending(item => item.Disclosure.Date)
                .ThenBy(item => item.Priority)
                .Take(perTickerCap);

            foreach (var item in perTicker)
            {
                queue.Add((ticker.Trim().ToUpperInvariant(), item.Category, item.Priority, item.Disclosure));
            }
        }

        var selected = queue
            .OrderByDescending(q => q.Filing.Date)
            .ThenBy(q => q.Priority)
            .ThenBy(q => q.Ticker, StringComparer.OrdinalIgnoreCase)
            .Take(runCap)
            .ToList();

        if (selected.Count == 0)
        {
            return result;
        }

        var collected = new List<(string Ticker, DisclosureExcerptDto Excerpt)>();

        await Parallel.ForEachAsync(
            selected,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = 5,
                CancellationToken = cancellationToken
            },
            async (item, token) =>
            {
                var edgeNo = item.Filing.EdgeNo!.Trim();

                try
                {
                    var viewerUrl = $"{_options.PseEdgeDisclosureViewerUrl}?edge_no={Uri.EscapeDataString(edgeNo)}";
                    var viewerHtml = await _cache.GetOrAddAsync(
                        $"edge-disc-viewer:{edgeNo}",
                        CacheTtl,
                        () => DownloadAsync(viewerUrl, $"Disclosure viewer {edgeNo}"),
                        token);

                    var match = FileIdRegex.Match(viewerHtml);
                    if (!match.Success)
                    {
                        return;
                    }

                    var fileId = match.Groups["id"].Value;
                    var bodyUrl = $"{_options.PseEdgeDownloadHtmlUrl}?file_id={Uri.EscapeDataString(fileId)}";
                    var bodyHtml = await _cache.GetOrAddAsync(
                        $"edge-disc-html:{fileId}",
                        CacheTtl,
                        () => DownloadAsync(bodyUrl, $"Disclosure body {fileId}"),
                        token);

                    var excerpt = ExtractPlainTextExcerpt(bodyHtml, MaxExcerptChars);
                    if (string.IsNullOrWhiteSpace(excerpt))
                    {
                        return;
                    }

                    var dto = new DisclosureExcerptDto(
                        item.Filing.Date,
                        item.Category.ToString(),
                        item.Filing.Headline,
                        excerpt);

                    lock (collected)
                    {
                        collected.Add((item.Ticker, dto));
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(
                        ex,
                        "Skipped PSE Edge filing body extraction for {Ticker} ({EdgeNo}).",
                        item.Ticker,
                        edgeNo);
                }
            });

        foreach (var group in collected.GroupBy(c => c.Ticker, StringComparer.OrdinalIgnoreCase))
        {
            result[group.Key] = group
                .Select(g => g.Excerpt)
                .OrderByDescending(e => e.Date)
                .ToList();
        }

        return result;
    }

    internal static int PriorityFor(DisclosureCategory category) => category switch
    {
        DisclosureCategory.FORM_17Q => 1,
        DisclosureCategory.FORM_17A => 1,
        DisclosureCategory.FORM_17C => 2,
        DisclosureCategory.DIVIDEND => 2,
        DisclosureCategory.SHARE_BUYBACK => 3,
        DisclosureCategory.SRO => 3,
        DisclosureCategory.FOO => 3,
        DisclosureCategory.TENDER_OFFER => 3,
        DisclosureCategory.INDEX_REBALANCE => 3,
        _ => 0
    };

    internal static string ExtractPlainTextExcerpt(string? html, int maxChars = MaxExcerptChars)
    {
        if (string.IsNullOrWhiteSpace(html) || maxChars <= 0)
        {
            return string.Empty;
        }

        var cleaned = StripBlockRegex.Replace(html, " ");
        cleaned = BlockBreakRegex.Replace(cleaned, " | ");
        cleaned = HtmlTagRegex.Replace(cleaned, " ");
        cleaned = WebUtility.HtmlDecode(cleaned);
        cleaned = WhitespaceRegex.Replace(cleaned, " ").Trim();

        // Trim redundant vertical separators produced by nested empty layout tags.
        while (cleaned.Contains("| |", StringComparison.Ordinal))
        {
            cleaned = cleaned.Replace("| |", "|", StringComparison.Ordinal);
        }

        cleaned = cleaned.Trim(' ', '|');
        if (cleaned.Length == 0)
        {
            return string.Empty;
        }

        if (cleaned.Length <= maxChars)
        {
            return cleaned;
        }

        var cut = cleaned[..maxChars];
        var lastSpace = cut.LastIndexOf(' ');
        if (lastSpace > maxChars / 2)
        {
            cut = cut[..lastSpace];
        }

        return cut.TrimEnd(' ', '|', ',', ';') + "...";
    }

    private async Task<string> DownloadAsync(string url, string description)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var timeout = new CancellationTokenSource();
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.RequestTimeoutSeconds)));

        using var response = await _client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            timeout.Token);

        if (!response.IsSuccessStatusCode)
        {
            throw new MarketDataUnavailableException(
                $"HTTP {(int)response.StatusCode} from PSE Edge for {description}");
        }

        var body = await response.Content.ReadAsStringAsync(timeout.Token);
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new MarketDataUnavailableException($"PSE Edge returned an empty body for {description}");
        }

        return body;
    }
}
