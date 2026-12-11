using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PseSignalDesk.Application.Analytics;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Research;
using PseSignalDesk.Application.Signals;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.Infrastructure.Diagnostics;
using PseSignalDesk.Infrastructure.MarketData.PseEdge;
using PseSignalDesk.Infrastructure.Scheduling;

namespace PseSignalDesk.Infrastructure.MarketData;

/// <summary>
/// PSE Edge disclosures (market-wide and per company), fundamentals, Form 13-1 insiders,
/// excerpt extraction and headline attribution.
/// </summary>
public sealed partial class PseMarketDataProvider
{
    /// <summary>
    /// Reads each screened name's disclosures from the exchange's <b>per-company</b> listing, so
    /// the attribution is the exchange's own <c>cmpy_id</c> rather than a headline match.
    /// <para>
    /// The market-wide page prints subject, date and form numbers with no company column, which
    /// leaves a template like "Mergers and Consolidations" attributable to nobody and the
    /// structural trap screen silently unenforced. This pass closes that gap for the names that
    /// could actually reach the book — at most
    /// <see cref="MarketDataOptions.DisclosureCompanyFanoutLimit"/> of them — and costs one GET
    /// each, eight at a time. Every name that comes back empty keeps whatever the market-wide
    /// scrape attributed, so the two paths compose instead of replacing one another.
    /// </para>
    /// </summary>
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<StockDisclosure>>> FetchCompanyDisclosuresAsync(
        IReadOnlyList<string> tickers,
        DateOnly sessionDate,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, IReadOnlyList<StockDisclosure>>(StringComparer.OrdinalIgnoreCase);
        var limit = Math.Max(0, _options.DisclosureCompanyFanoutLimit);

        // A limit of zero is the documented rollback: the run keeps the market-wide scrape alone.
        var targets = limit == 0
            ? new List<string>()
            : MarketDataOptions.DistinctNonBlank(tickers).Take(limit).ToList();

        if (targets.Count == 0)
        {
            return result;
        }

        await Parallel.ForEachAsync(
            targets,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = CompanyDisclosureConcurrency,
                CancellationToken = cancellationToken
            },
            async (ticker, token) =>
            {
                var filings = await _companyDisclosures.FetchAsync(ticker, sessionDate, token);

                if (filings.Count == 0)
                {
                    return;
                }

                // A fan-out writes from eight threads; the dictionary is the only shared state.
                lock (result)
                {
                    result[ticker] = filings;
                }
            });

        if (result.Count > 0)
        {
            _feedHealth.RecordSuccess(
                FeedSource.PseEdgeDisclosures,
                $"{sessionDate:yyyy-MM-dd}: {result.Count} of {targets.Count} screened name(s) filed " +
                "through their own Edge page.",
                result.Count);
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<string, Domain.Entities.StockFundamentalSnapshot>> FetchCompanyFundamentalsAsync(
        IReadOnlyList<string> tickers,
        DateOnly sessionDate,
        decimal usdPhp,
        IReadOnlyDictionary<string, decimal> closePricesByTicker,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, Domain.Entities.StockFundamentalSnapshot>(StringComparer.OrdinalIgnoreCase);
        if (_edgeFundamentals is null)
        {
            return result;
        }

        var targets = MarketDataOptions.DistinctNonBlank(tickers);
        if (targets.Count == 0)
        {
            return result;
        }

        await Parallel.ForEachAsync(
            targets,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = CompanyDisclosureConcurrency,
                CancellationToken = cancellationToken
            },
            async (ticker, token) =>
            {
                var raw = await _edgeFundamentals.FetchAsync(ticker, token);
                if (raw is null)
                {
                    return;
                }

                closePricesByTicker.TryGetValue(ticker, out var closePrice);
                var snapshot = FundamentalValuationCalculator.BuildSnapshot(
                    ticker,
                    sessionDate,
                    closePrice,
                    usdPhp,
                    raw.Value.StockData,
                    raw.Value.Financials);

                lock (result)
                {
                    result[ticker] = snapshot;
                }
            });

        return result;
    }

    public async Task<IReadOnlyList<Domain.Entities.InsiderTransaction>> FetchInsiderTransactionsAsync(
        string ticker,
        IReadOnlyList<StockDisclosure> disclosures,
        DateOnly sessionDate,
        IReadOnlySet<string> knownEdgeNos,
        CancellationToken cancellationToken = default)
    {
        if (_edgeInsiders is null)
        {
            return Array.Empty<Domain.Entities.InsiderTransaction>();
        }

        return await _edgeInsiders.FetchAsync(
            ticker,
            disclosures,
            sessionDate,
            knownEdgeNos,
            cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<DisclosureExcerptDto>>> FetchDisclosureExcerptsAsync(
        IReadOnlyDictionary<string, IReadOnlyList<StockDisclosure>> disclosuresByTicker,
        DateOnly sessionDate,
        CancellationToken cancellationToken = default)
    {
        if (_edgeDisclosureBodies is null)
        {
            return new Dictionary<string, IReadOnlyList<DisclosureExcerptDto>>(StringComparer.OrdinalIgnoreCase);
        }

        return await _edgeDisclosureBodies.FetchAsync(disclosuresByTicker, sessionDate, cancellationToken);
    }

    /// <summary>
    /// Scrapes PSE Edge announcements across the configured pages and both listings. The first
    /// announcement page is the live contract: a transport error, timeout, non-2xx status or an
    /// empty page is fatal (503). Extra pages and the company-disclosure listing are best-effort,
    /// because one successful page with no matching headline already means "no filing today".
    /// </summary>
    private async Task<IReadOnlyDictionary<string, IReadOnlyList<StockDisclosure>>> FetchDisclosuresAsync(
        DateOnly sessionDate,
        Task<IReadOnlyList<PseTickerInfo>> universeTask,
        CancellationToken cancellationToken)
    {
        var filings = await FetchFilingsAsync(sessionDate, cancellationToken);
        var result = new Dictionary<string, IReadOnlyList<StockDisclosure>>(StringComparer.OrdinalIgnoreCase);

        if (filings.Count == 0)
        {
            // PSE Edge answers 200 with a "no records found" page, so this is not a transport
            // failure — it is the silent state that leaves the trap screen unenforced. Recording
            // it as degraded is what makes the desk report it instead of looking healthy.
            _feedHealth.RecordDegraded(
                FeedSource.PseEdgeDisclosures,
                $"{sessionDate:yyyy-MM-dd}: PSE Edge answered with no filing rows.");
            return result;
        }

        // Attribution runs against the session's live universe, not the curated catalog, so a
        // filing about a name the catalog never carried still reaches that name's trap screen and
        // thesis. A directory the run already failed on surfaces here as the run's own 503.
        var attributed = AttributeFilings(filings, await universeTask);

        foreach (var (ticker, tickerFilings) in attributed)
        {
            var matches = tickerFilings
                .GroupBy(filing => filing.Headline, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.OrderByDescending(filing => filing.Date).First())
                .OrderByDescending(filing => filing.Date)
                .Take(3)
                .Select(filing => new StockDisclosure(filing.Date, filing.Headline, "Disclosure"))
                .ToList();

            if (matches.Count > 0)
            {
                result[ticker] = matches;
            }
        }

        if (result.Count == 0)
        {
            _feedHealth.RecordDegraded(
                FeedSource.PseEdgeDisclosures,
                $"{sessionDate:yyyy-MM-dd}: {filings.Count} filing(s) read, none attributable to a tracked ticker.");
        }
        else
        {
            _feedHealth.RecordSuccess(
                FeedSource.PseEdgeDisclosures,
                $"{sessionDate:yyyy-MM-dd}: {filings.Count} filing(s) across {result.Count} tracked name(s).",
                filings.Count);
        }

        return result;
    }

    /// <summary>
    /// Attributes every filing to the one listed name it belongs to. A headline is scored against
    /// the whole live universe and only the strongest candidates keep it, so a phrase match
    /// ("SM Prime Holdings…") beats a bare ticker token ("SM"), and two names that only share a
    /// generic word never both claim the same disclosure.
    /// </summary>
    /// <remarks>
    /// <c>internal</c> rather than <c>private</c> so the attribution rules — the part a live run
    /// cannot survive getting wrong — are pinned by <c>DisclosureAttributionTests</c>.
    /// </remarks>
    internal static Dictionary<string, List<RawFiling>> AttributeFilings(
        IReadOnlyList<RawFiling> filings,
        IReadOnlyList<PseTickerInfo> universe)
    {
        var byTicker = new Dictionary<string, List<RawFiling>>(StringComparer.OrdinalIgnoreCase);

        foreach (var filing in filings)
        {
            var scored = new List<(PseTickerInfo Info, CompanyMatch Match)>();

            foreach (var info in universe)
            {
                var match = MatchStrength(filing.Headline, info);

                if (match.Tier > 0)
                {
                    scored.Add((info, match));
                }
            }

            if (scored.Count == 0)
            {
                continue;
            }

            // <see cref="CompanyMatch"/> is a value record, not an <see cref="IComparable"/>, so the
            // winner is taken one axis at a time: the strongest tier first, then the longest phrase
            // inside that tier. Comparing the record itself threw
            // "At least one object must implement IComparable" the moment a headline matched two
            // names — which, against the whole 283-name directory, is the ordinary case rather than
            // the exception, so every live run that reached a shared headline died here.
            var bestTier = scored.Max(entry => entry.Match.Tier);
            var bestLength = scored
                .Where(entry => entry.Match.Tier == bestTier)
                .Max(entry => entry.Match.Length);

            foreach (var (info, _) in scored.Where(
                         entry => entry.Match.Tier == bestTier && entry.Match.Length == bestLength))
            {
                if (!byTicker.TryGetValue(info.Ticker, out var tickerFilings))
                {
                    tickerFilings = new List<RawFiling>();
                    byTicker[info.Ticker] = tickerFilings;
                }

                tickerFilings.Add(filing);
            }
        }

        return byTicker;
    }

    private async Task<IReadOnlyList<RawFiling>> FetchFilingsAsync(
        DateOnly sessionDate,
        CancellationToken cancellationToken)
    {
        var filings = new List<RawFiling>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pages = Math.Max(1, _options.DisclosurePagesToScan);

        var firstPage = await FetchDisclosureHtmlAsync(_options.PseEdgeAnnouncementsUrl, cancellationToken);
        AddFilings(filings, seen, ExtractFilings(firstPage, sessionDate));

        for (var page = 2; page <= pages; page++)
        {
            var html = await TryFetchDisclosureHtmlAsync(BuildPagedUrl(_options.PseEdgeAnnouncementsUrl, page), cancellationToken);
            if (html is null)
            {
                break;
            }

            var pageFilings = ExtractFilings(html, sessionDate);
            if (pageFilings.Count == 0)
            {
                break;
            }

            AddFilings(filings, seen, pageFilings);
        }

        if (!string.IsNullOrWhiteSpace(_options.PseEdgeCompanyDisclosuresUrl))
        {
            for (var page = 1; page <= pages; page++)
            {
                var html = await TryFetchDisclosureHtmlAsync(
                    BuildPagedUrl(_options.PseEdgeCompanyDisclosuresUrl, page),
                    cancellationToken);

                if (html is null)
                {
                    break;
                }

                var pageFilings = ExtractFilings(html, sessionDate);
                if (pageFilings.Count == 0)
                {
                    break;
                }

                AddFilings(filings, seen, pageFilings);
            }
        }

        return filings;
    }

    private static void AddFilings(
        ICollection<RawFiling> filings,
        ISet<string> seen,
        IReadOnlyList<RawFiling> incoming)
    {
        foreach (var filing in incoming)
        {
            if (seen.Add(filing.Headline))
            {
                filings.Add(filing);
            }
        }
    }

    private static string BuildPagedUrl(string baseUrl, int page) =>
        page <= 1
            ? baseUrl
            : $"{baseUrl}{(baseUrl.Contains('?') ? '&' : '?')}pageNo={page}";

    /// <summary>
    /// Fetches an extra Edge page. The page is served from the cache when it was already
    /// downloaded inside the TTL; an unavailable page is logged and reported as null so the
    /// caller stops paging instead of failing the whole disclosure scan.
    /// </summary>
    private async Task<string?> TryFetchDisclosureHtmlAsync(string url, CancellationToken cancellationToken)
    {
        try
        {
            return await FetchDisclosureHtmlAsync(url, cancellationToken);
        }
        catch (MarketDataUnavailableException ex)
        {
            _logger.LogWarning(ex, "Additional PSE Edge disclosure page unavailable: {Url}", url);
            return null;
        }
    }

    private Task<string> FetchDisclosureHtmlAsync(CancellationToken cancellationToken) =>
        FetchDisclosureHtmlAsync(_options.PseEdgeAnnouncementsUrl, cancellationToken);

    /// <summary>
    /// One Edge page, cached per URL for <see cref="DisclosureCacheTimeToLive"/>. Only a downloaded
    /// page is cached: <see cref="DownloadDisclosureHtmlAsync"/> throws on every failure, and the
    /// cache drops a failed entry before the exception reaches the caller, so a transient 5xx is
    /// retried by the next run rather than remembered as an empty page.
    /// </summary>
    private Task<string> FetchDisclosureHtmlAsync(string url, CancellationToken cancellationToken) =>
        _cache.GetOrAddAsync(
            $"edge:{url}",
            DisclosureCacheTimeToLive,
            // The shared download outlives this caller; DownloadDisclosureHtmlAsync still applies
            // the configured per-request timeout on its own.
            () => DownloadDisclosureHtmlAsync(url, CancellationToken.None),
            cancellationToken);

    /// <summary>
    /// The actual GET. Every failure is raised as <see cref="MarketDataUnavailableException"/> so
    /// the cache never stores a non-page; the caller decides whether that is fatal.
    /// </summary>
    private async Task<string> DownloadDisclosureHtmlAsync(string url, CancellationToken cancellationToken)
    {
        using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        requestTimeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.RequestTimeoutSeconds)));

        string? html = null;

        try
        {
            using var response = await _httpClient.GetAsync(url, requestTimeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                throw new MarketDataUnavailableException(
                    $"PSE Edge returned HTTP {(int)response.StatusCode} for {url}. Disclosures are " +
                    "part of the live signal contract, so the run fails.");
            }

            html = await response.Content.ReadAsStringAsync(requestTimeout.Token);
        }
        catch (MarketDataUnavailableException)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            throw new MarketDataUnavailableException(
                $"PSE Edge did not answer within {_options.RequestTimeoutSeconds}s.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new MarketDataUnavailableException("Could not reach PSE Edge for disclosures.", ex);
        }

        if (string.IsNullOrWhiteSpace(html))
        {
            throw new MarketDataUnavailableException("PSE Edge returned an empty announcements page.");
        }

        return html;
    }

    /// <summary>
    /// Extracts filings from an Edge result page. Each table row is read cell by cell, so the
    /// company cell and its subject cell stay together: the old anchor-per-row reading produced a
    /// bare company name and a bare subject as two unrelated filings, which is why a disclosure
    /// could be attributed to the wrong issuer. Rows without a link, the date cell, page furniture
    /// and short fragments are dropped. When the response is not a table (or a test fixture), the
    /// anchor/title text is used with the session date as the filing date.
    /// </summary>
    private static IReadOnlyList<RawFiling> ExtractFilings(string html, DateOnly fallbackDate)
    {
        var filings = new List<RawFiling>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match rowMatch in TableRowRegex.Matches(html))
        {
            var row = rowMatch.Groups["row"].Value;

            // A real result row links to the filing; header and spacer rows do not.
            if (!row.Contains("<a", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var texts = ExtractRowTexts(row);

            if (texts.Count == 0)
            {
                continue;
            }

            var date = ParseFilingDate(row) ?? fallbackDate;

            if (texts.Count == 1)
            {
                if (seen.Add(texts[0]))
                {
                    filings.Add(new RawFiling(date, texts[0]));
                }

                continue;
            }

            // One filing per subject: the company leads, every further cell is a subject the row
            // belongs to.
            foreach (var subject in texts.Skip(1))
            {
                var headline = $"{texts[0]} — {subject}";

                if (seen.Add(headline))
                {
                    filings.Add(new RawFiling(date, headline));
                }
            }
        }

        if (filings.Count > 0)
        {
            return filings;
        }

        return ExtractHeadlines(html)
            .Select(headline => new RawFiling(fallbackDate, headline))
            .ToList();
    }

    /// <summary>
    /// The meaningful text of each cell in one table row, in document order: the anchor text when
    /// the cell is a link (Edge links the company and the subject), otherwise the cell's own text.
    /// </summary>
    private static List<string> ExtractRowTexts(string row)
    {
        var texts = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match cellMatch in TableCellRegex.Matches(row))
        {
            var cell = cellMatch.Groups["cell"].Value;
            var anchors = AnchorTextRegex.Matches(cell)
                .Select(match => CleanText(match.Groups["text"].Value))
                .Where(text => text.Length > 0)
                .ToList();

            var candidates = anchors.Count > 0
                ? anchors
                : new List<string> { CleanText(cell) };

            foreach (var candidate in candidates)
            {
                if (candidate.Length < 3 || NoiseTextRegex.IsMatch(candidate))
                {
                    continue;
                }

                // The filing timestamp is already parsed from the row.
                if (candidate.Length <= 24 && ParseFilingDate(candidate) is not null)
                {
                    continue;
                }

                // The PSE form and report numbers that follow the subject on the live disclosure
                // table are identifiers, not subjects: read as headlines they turned one filing
                // into three and pushed "— C08413-2026" into the prompt.
                if (candidate.Length <= 20 && FilingIdentifierRegex.IsMatch(candidate))
                {
                    continue;
                }

                if (seen.Add(candidate))
                {
                    texts.Add(candidate);
                }
            }
        }

        return texts;
    }

    private static DateOnly? ParseFilingDate(string text)
    {
        var numeric = FilingDateRegex.Match(text);

        if (numeric.Success)
        {
            return BuildDate(
                int.Parse(numeric.Groups["m"].Value, CultureInfo.InvariantCulture),
                int.Parse(numeric.Groups["d"].Value, CultureInfo.InvariantCulture),
                int.Parse(numeric.Groups["y"].Value, CultureInfo.InvariantCulture));
        }

        var spelled = AnnounceDateRegex.Match(text);

        if (!spelled.Success)
        {
            return null;
        }

        var month = Array.FindIndex(
            MonthAbbreviations,
            name => name.Equals(spelled.Groups["mon"].Value, StringComparison.OrdinalIgnoreCase)) + 1;

        return month == 0
            ? null
            : BuildDate(
                month,
                int.Parse(spelled.Groups["d"].Value, CultureInfo.InvariantCulture),
                int.Parse(spelled.Groups["y"].Value, CultureInfo.InvariantCulture));
    }

    private static DateOnly? BuildDate(int month, int day, int year) =>
        month is < 1 or > 12 ||
        day < 1 ||
        day > DateTime.DaysInMonth(year, month)
            ? null
            : new DateOnly(year, month, day);

    private static string FormatNumber(decimal value, string format) =>
        value.ToString(format, CultureInfo.InvariantCulture);

    private static List<string> ExtractHeadlines(string html)
    {
        var headlines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match match in AnchorTextRegex.Matches(html))
        {
            AddHeadline(headlines, match.Groups["text"].Value);
        }

        foreach (Match match in TitleAttributeRegex.Matches(html))
        {
            AddHeadline(headlines, match.Groups["text"].Value);
        }

        return headlines.ToList();
    }

    private static void AddHeadline(ISet<string> headlines, string raw)
    {
        var text = CleanText(raw);

        if (text.Length >= 15)
        {
            headlines.Add(text);
        }
    }

    /// <summary>Strips markup, decodes entities and collapses whitespace.</summary>
    private static string CleanText(string raw)
    {
        var text = Regex.Replace(raw ?? string.Empty, "<.*?>", " ");
        text = WebUtility.HtmlDecode(text);
        text = Regex.Replace(text, "\\s+", " ").Trim();

        return text;
    }

    /// <summary>
    /// How strongly a headline belongs to one catalog name. <see cref="CompanyMatch.Tier"/> is 2
    /// for a bare ticker token and 3 for an explicit company phrase or alias, and
    /// <see cref="CompanyMatch.Length"/> ranks equally tiered matches by how much of the name they
    /// cover, so "San Miguel Food and Beverage" beats the shorter "San Miguel" of its parent.
    /// Tickers shorter than three characters are never token-matched: as substrings they live
    /// inside ordinary words, and as tokens they are prefixes of other listings.
    /// </summary>
    private static CompanyMatch MatchStrength(string headline, PseTickerInfo info)
    {
        if (string.IsNullOrWhiteSpace(headline))
        {
            return default;
        }

        var normalizedHeadline = NormalizeForMatch(headline);

        foreach (var phrase in EnumeratePhrases(info))
        {
            if (phrase.Length >= 4 && ContainsPhrase(normalizedHeadline, phrase))
            {
                return new CompanyMatch(3, phrase.Length);
            }
        }

        return info.Ticker.Length >= 3 && ContainsToken(headline, info.Ticker)
            ? new CompanyMatch(2, info.Ticker.Length)
            : default;
    }

    private static IEnumerable<string> EnumeratePhrases(PseTickerInfo info)
    {
        yield return NormalizeForMatch(info.CompanyName);
        yield return NormalizeForMatch(StripTrailingLegalWords(info.CompanyName));

        foreach (var alias in info.SearchAliases ?? Array.Empty<string>())
        {
            yield return NormalizeForMatch(alias);
        }

        foreach (var pattern in info.DisclosurePatterns ?? Array.Empty<string>())
        {
            yield return NormalizeForMatch(pattern);
        }
    }

    /// <summary>
    /// The company name without its trailing entity words, which a headline usually abbreviates
    /// ("…, Inc." / "… Corp."). At least two words are kept, so the result stays a name.
    /// </summary>
    private static string StripTrailingLegalWords(string companyName)
    {
        var words = (companyName ?? string.Empty)
            .Split(new[] { ' ', ',', '.', '(', ')', '&' }, StringSplitOptions.RemoveEmptyEntries)
            .ToList();

        while (words.Count > 2 && LegalSuffixWords.Contains(words[^1]))
        {
            words.RemoveAt(words.Count - 1);
        }

        return string.Join(' ', words);
    }

    private static string NormalizeForMatch(string value)
    {
        var builder = new StringBuilder(value?.Length ?? 0);
        var previousWasSpace = true;

        foreach (var character in (value ?? string.Empty).ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(character);
                previousWasSpace = false;
            }
            else if (!previousWasSpace)
            {
                builder.Append(' ');
                previousWasSpace = true;
            }
        }

        return builder.ToString().Trim();
    }

    /// <summary>
    /// Whole-phrase containment on the normalized text, so "sm prime" never matches "sm primex"
    /// and a dash or bracket between words does not break the match.
    /// </summary>
    private static bool ContainsPhrase(string normalizedHeadline, string phrase) =>
        ($" {normalizedHeadline} ").Contains($" {phrase} ", StringComparison.Ordinal);

    /// <summary>
    /// Whether the ticker appears as a standalone alphanumeric token. As a substring it would also
    /// match inside ordinary words ("DITO" in "auditor", "PLUS" in "surplus").
    /// </summary>
    private static bool ContainsToken(string headline, string ticker)
    {
        var index = 0;

        while (index < headline.Length)
        {
            var found = headline.IndexOf(ticker, index, StringComparison.OrdinalIgnoreCase);

            if (found < 0)
            {
                return false;
            }

            var startsAtBoundary = found == 0 || !char.IsLetterOrDigit(headline[found - 1]);
            var afterIndex = found + ticker.Length;
            var endsAtBoundary = afterIndex >= headline.Length || !char.IsLetterOrDigit(headline[afterIndex]);

            if (startsAtBoundary && endsAtBoundary)
            {
                return true;
            }

            index = afterIndex;
        }

        return false;
    }

    private readonly record struct CompanyMatch(int Tier, int Length);

    /// <summary>One scraped Edge filing with the date the exchange published it.</summary>
    internal sealed record RawFiling(DateOnly Date, string Headline);
}
