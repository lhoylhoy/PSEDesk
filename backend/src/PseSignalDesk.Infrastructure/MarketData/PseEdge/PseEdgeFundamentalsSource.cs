using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.Infrastructure.Diagnostics;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Research;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Infrastructure.MarketData.PseEdge;

/// <summary>
/// Reads PSE Edge per-company corporate profile (<c>stockData.do</c>) and standardized
/// financial statements (<c>financial_reports_view.do</c>). Reuses the <c>edge-symbol:{ticker}</c>
/// and <c>edge-company:{cmpy_id}</c> cache entries already populated by <see cref="PseEdgeHistorySource"/>.
/// Every failure is soft and ledgered under <see cref="FeedSource.PseEdgeFundamentals"/>.
/// </summary>
internal sealed class PseEdgeFundamentalsSource
{
    private const int DefaultCacheMinutes = 720;
    private static readonly TimeSpan SymbolAndCompanyCacheTtl = TimeSpan.FromMinutes(10);

    private static readonly Regex TableRegex = new(
        "<table[^>]*>(?<table>.*?)</table>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex TableRowRegex = new(
        "<tr[^>]*>(?<row>.*?)</tr>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex TableCellRegex = new(
        "<t[dh][^>]*>(?<cell>.*?)</t[dh]>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex FiscalYearEndedRegex = new(
        @"For\s+the\s+fiscal\s+year\s+ended\s*:\s*(?<date>[A-Za-z]+\s+\d{1,2},\s*\d{4})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex PeriodEndedRegex = new(
        @"For\s+the\s+period\s+ended\s*:\s*(?<date>[A-Za-z]+\s+\d{1,2},\s*\d{4})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex CurrencyRegex = new(
        @"Currency(?:\s*\([^)]*\))?\s*:\s*(?<val>[^<\r\n]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly string[] DateFormats =
    {
        "MMM d, yyyy",
        "MMM dd, yyyy",
        "MMMM d, yyyy",
        "MMMM dd, yyyy",
        "M/d/yyyy"
    };

    private readonly HttpClient _client;
    private readonly MarketDataOptions _options;
    private readonly MarketDataCache _cache;
    private readonly ILogger _logger;
    private readonly IFeedHealthRegistry _feedHealth;

    public PseEdgeFundamentalsSource(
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

    private TimeSpan ReportsCacheTtl =>
        TimeSpan.FromMinutes(
            _options.PseEdgeFundamentalsCacheMinutes > 0
                ? _options.PseEdgeFundamentalsCacheMinutes
                : DefaultCacheMinutes);

    public async Task<(RawEdgeStockData? StockData, RawEdgeFinancialReport? Financials)?> FetchAsync(
        string ticker,
        CancellationToken cancellationToken)
    {
        var symbol = (ticker ?? string.Empty).Trim().ToUpperInvariant();
        if (symbol.Length == 0)
        {
            _feedHealth.RecordSkipped(FeedSource.PseEdgeFundamentals, "no ticker to resolve");
            return null;
        }

        try
        {
            var searchUrl = $"{_options.PseEdgeSymbolSearchUrl}?term={Uri.EscapeDataString(symbol)}";
            var searchJson = await _cache.GetOrAddAsync(
                $"edge-symbol:{symbol}",
                SymbolAndCompanyCacheTtl,
                () => DownloadAsync(searchUrl, $"the {symbol} symbol search"),
                cancellationToken);

            var companyId = EdgeSymbolSearch.ReadCompanyId(searchJson, symbol);
            if (companyId is null)
            {
                _feedHealth.RecordSkipped(FeedSource.PseEdgeFundamentals, $"{symbol}: PSE Edge lists no company page");
                return null;
            }

            var stockUrl = $"{_options.PseEdgeCompanyPageUrl}?cmpy_id={Uri.EscapeDataString(companyId)}";
            var finUrl = $"{_options.PseEdgeFinancialReportsUrl}?cmpy_id={Uri.EscapeDataString(companyId)}";

            var stockTask = _cache.GetOrAddAsync(
                $"edge-company:{companyId}",
                SymbolAndCompanyCacheTtl,
                () => DownloadAsync(stockUrl, $"the {symbol} stockData page"),
                cancellationToken);

            var finTask = _cache.GetOrAddAsync(
                $"edge-fundamentals:{companyId}",
                ReportsCacheTtl,
                () => DownloadAsync(finUrl, $"the {symbol} financial reports page"),
                cancellationToken);

            await Task.WhenAll(stockTask, finTask);

            var stockData = ParseStockDataHtml(await stockTask);
            var financials = ParseFinancialReportsHtml(await finTask);

            if (stockData is null && financials is null)
            {
                _feedHealth.RecordSkipped(
                    FeedSource.PseEdgeFundamentals,
                    $"{symbol}: financial tables contained no readable figures.");
                return null;
            }

            _feedHealth.RecordSuccess(
                FeedSource.PseEdgeFundamentals,
                $"{symbol}: fundamentals parsed ({financials?.ReportingCurrency ?? "stockData"}).",
                1);

            return (stockData, financials);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (MarketDataUnavailableException ex)
        {
            _logger.LogWarning("PSE Edge fundamentals unavailable for {Ticker}: {Reason}", symbol, ex.Message);
            _feedHealth.RecordFailure(FeedSource.PseEdgeFundamentals, $"{symbol}: {ex.Message}");
            return null;
        }
        catch (JsonException)
        {
            _feedHealth.RecordFailure(
                FeedSource.PseEdgeFundamentals,
                $"{symbol}: PSE Edge returned unreadable JSON for symbol search.");
            return null;
        }
    }

    internal static RawEdgeStockData? ParseStockDataHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        decimal? marketCap = null;
        long? outstanding = null;
        decimal? freeFloat = null;
        decimal? foreignLimit = null;

        foreach (Match rowMatch in TableRowRegex.Matches(html))
        {
            var cells = ReadCells(rowMatch.Groups["row"].Value);
            for (var i = 0; i + 1 < cells.Count; i += 2)
            {
                var label = cells[i];
                var value = cells[i + 1];

                if (label.Contains("Market Capitalization", StringComparison.OrdinalIgnoreCase))
                {
                    marketCap ??= ParseDecimal(value);
                }
                else if (label.Contains("Outstanding Shares", StringComparison.OrdinalIgnoreCase))
                {
                    outstanding ??= ParseLong(value);
                }
                else if (label.Contains("Free Float Level", StringComparison.OrdinalIgnoreCase))
                {
                    freeFloat ??= ParseDecimal(value);
                }
                else if (label.Contains("Foreign Ownership Limit", StringComparison.OrdinalIgnoreCase))
                {
                    foreignLimit ??= ParseDecimal(value);
                }
            }
        }

        if (marketCap is null && outstanding is null && freeFloat is null && foreignLimit is null)
        {
            return null;
        }

        return new RawEdgeStockData(marketCap, outstanding, freeFloat, foreignLimit);
    }

    internal static RawEdgeFinancialReport? ParseFinancialReportsHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(html) ||
            html.Contains("no data.", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var cleanPage = CleanText(html);
        var annualEnd = ParseMatchDate(FiscalYearEndedRegex.Match(cleanPage));
        var quarterlyEnd = ParseMatchDate(PeriodEndedRegex.Match(cleanPage));
        var (currency, annualUnitScale, quarterlyUnitScale) = ParseCurrenciesAndScales(html);
        var unitScale = quarterlyUnitScale;

        decimal? annualRev = null, priorAnnualRev = null;
        decimal? annualNiParent = null, priorAnnualNiParent = null;
        decimal? annualNiAfterTax = null, priorAnnualNiAfterTax = null;
        decimal? annualEpsBasic = null, annualEpsDiluted = null;

        decimal? q3mRev = null, priorQ3mRev = null, ytdRev = null, priorYtdRev = null;
        decimal? q3mNiParent = null, priorQ3mNiParent = null, ytdNiParent = null, priorYtdNiParent = null;
        decimal? q3mNiAfterTax = null, priorQ3mNiAfterTax = null, ytdNiAfterTax = null, priorYtdNiAfterTax = null;
        decimal? ytdEpsBasic = null, priorYtdEpsBasic = null, ytdEpsDiluted = null, priorYtdEpsDiluted = null;

        decimal? annualAssets = null, annualLiab = null, annualEqParent = null, annualEq = null, annualBvps = null;
        decimal? qAssets = null, qLiab = null, qEqParent = null, qEq = null, qBvps = null;

        var anyTableRead = false;

        foreach (Match tableMatch in TableRegex.Matches(html))
        {
            var rows = TableRowRegex.Matches(tableMatch.Groups["table"].Value)
                .Select(m => ReadCells(m.Groups["row"].Value))
                .Where(c => c.Count >= 2)
                .ToList();

            if (rows.Count < 2)
            {
                continue;
            }

            var header = rows[0];
            var body = rows.Skip(1).ToList();
            var isQuarterlyIncome = header.Count >= 5 &&
                header[1].Contains("3 Months", StringComparison.OrdinalIgnoreCase);
            var isQuarterlyBalance = !isQuarterlyIncome &&
                header.Any(h => h.Contains("Period Ended", StringComparison.OrdinalIgnoreCase));

            var looksLikeIncome = body.Any(r =>
                r[0].Contains("Gross Revenue", StringComparison.OrdinalIgnoreCase) ||
                r[0].Contains("Earnings/(Loss) Per Share", StringComparison.OrdinalIgnoreCase));

            var looksLikeBalance = body.Any(r =>
                r[0].Contains("Total Assets", StringComparison.OrdinalIgnoreCase) ||
                r[0].Contains("Stockholders' Equity", StringComparison.OrdinalIgnoreCase));

            if (isQuarterlyIncome)
            {
                anyTableRead = true;
                foreach (var row in body)
                {
                    var label = row[0];
                    if (label.Equals("Gross Revenue", StringComparison.OrdinalIgnoreCase))
                    {
                        q3mRev = Scale(ParseDecimal(Cell(row, 1)), quarterlyUnitScale);
                        priorQ3mRev = Scale(ParseDecimal(Cell(row, 2)), quarterlyUnitScale);
                        ytdRev = Scale(ParseDecimal(Cell(row, 3)), quarterlyUnitScale);
                        priorYtdRev = Scale(ParseDecimal(Cell(row, 4)), quarterlyUnitScale);
                    }
                    else if (label.Contains("Attributable to Parent", StringComparison.OrdinalIgnoreCase))
                    {
                        q3mNiParent = Scale(ParseDecimal(Cell(row, 1)), quarterlyUnitScale);
                        priorQ3mNiParent = Scale(ParseDecimal(Cell(row, 2)), quarterlyUnitScale);
                        ytdNiParent = Scale(ParseDecimal(Cell(row, 3)), quarterlyUnitScale);
                        priorYtdNiParent = Scale(ParseDecimal(Cell(row, 4)), quarterlyUnitScale);
                    }
                    else if (label.Contains("After Tax", StringComparison.OrdinalIgnoreCase))
                    {
                        q3mNiAfterTax = Scale(ParseDecimal(Cell(row, 1)), quarterlyUnitScale);
                        priorQ3mNiAfterTax = Scale(ParseDecimal(Cell(row, 2)), quarterlyUnitScale);
                        ytdNiAfterTax = Scale(ParseDecimal(Cell(row, 3)), quarterlyUnitScale);
                        priorYtdNiAfterTax = Scale(ParseDecimal(Cell(row, 4)), quarterlyUnitScale);
                    }
                    else if (label.Contains("Per Share (Basic)", StringComparison.OrdinalIgnoreCase))
                    {
                        ytdEpsBasic = ParseDecimal(Cell(row, 3));
                        priorYtdEpsBasic = ParseDecimal(Cell(row, 4));
                    }
                    else if (label.Contains("Per Share (Diluted)", StringComparison.OrdinalIgnoreCase))
                    {
                        ytdEpsDiluted = ParseDecimal(Cell(row, 3));
                        priorYtdEpsDiluted = ParseDecimal(Cell(row, 4));
                    }
                }
            }
            else if (isQuarterlyBalance)
            {
                anyTableRead = true;
                foreach (var row in body)
                {
                    var label = row[0];
                    if (label.Equals("Total Assets", StringComparison.OrdinalIgnoreCase))
                    {
                        qAssets = Scale(ParseDecimal(Cell(row, 1)), quarterlyUnitScale);
                    }
                    else if (label.Equals("Total Liabilities", StringComparison.OrdinalIgnoreCase))
                    {
                        qLiab = Scale(ParseDecimal(Cell(row, 1)), quarterlyUnitScale);
                    }
                    else if (label.Contains("Equity - Parent", StringComparison.OrdinalIgnoreCase))
                    {
                        qEqParent = Scale(ParseDecimal(Cell(row, 1)), quarterlyUnitScale);
                    }
                    else if (label.Equals("Stockholders' Equity", StringComparison.OrdinalIgnoreCase))
                    {
                        qEq = Scale(ParseDecimal(Cell(row, 1)), quarterlyUnitScale);
                    }
                    else if (label.Contains("Book Value Per Share", StringComparison.OrdinalIgnoreCase))
                    {
                        qBvps = ParseDecimal(Cell(row, 1));
                    }
                }
            }
            else if (looksLikeIncome)
            {
                anyTableRead = true;
                foreach (var row in body)
                {
                    var label = row[0];
                    if (label.Equals("Gross Revenue", StringComparison.OrdinalIgnoreCase))
                    {
                        annualRev = Scale(ParseDecimal(Cell(row, 1)), annualUnitScale);
                        priorAnnualRev = Scale(ParseDecimal(Cell(row, 2)), annualUnitScale);
                    }
                    else if (label.Contains("Attributable to Parent", StringComparison.OrdinalIgnoreCase))
                    {
                        annualNiParent = Scale(ParseDecimal(Cell(row, 1)), annualUnitScale);
                        priorAnnualNiParent = Scale(ParseDecimal(Cell(row, 2)), annualUnitScale);
                    }
                    else if (label.Contains("After Tax", StringComparison.OrdinalIgnoreCase))
                    {
                        annualNiAfterTax = Scale(ParseDecimal(Cell(row, 1)), annualUnitScale);
                        priorAnnualNiAfterTax = Scale(ParseDecimal(Cell(row, 2)), annualUnitScale);
                    }
                    else if (label.Contains("Per Share (Basic)", StringComparison.OrdinalIgnoreCase))
                    {
                        annualEpsBasic = ParseDecimal(Cell(row, 1));
                    }
                    else if (label.Contains("Per Share (Diluted)", StringComparison.OrdinalIgnoreCase))
                    {
                        annualEpsDiluted = ParseDecimal(Cell(row, 1));
                    }
                }
            }
            else if (looksLikeBalance)
            {
                anyTableRead = true;
                foreach (var row in body)
                {
                    var label = row[0];
                    if (label.Equals("Total Assets", StringComparison.OrdinalIgnoreCase))
                    {
                        annualAssets = Scale(ParseDecimal(Cell(row, 1)), annualUnitScale);
                    }
                    else if (label.Equals("Total Liabilities", StringComparison.OrdinalIgnoreCase))
                    {
                        annualLiab = Scale(ParseDecimal(Cell(row, 1)), annualUnitScale);
                    }
                    else if (label.Contains("Equity - Parent", StringComparison.OrdinalIgnoreCase))
                    {
                        annualEqParent = Scale(ParseDecimal(Cell(row, 1)), annualUnitScale);
                    }
                    else if (label.Equals("Stockholders' Equity", StringComparison.OrdinalIgnoreCase))
                    {
                        annualEq = Scale(ParseDecimal(Cell(row, 1)), annualUnitScale);
                    }
                    else if (label.Contains("Book Value Per Share", StringComparison.OrdinalIgnoreCase))
                    {
                        annualBvps = ParseDecimal(Cell(row, 1));
                    }
                }
            }
        }

        if (!anyTableRead)
        {
            return null;
        }

        return new RawEdgeFinancialReport(
            currency,
            unitScale,
            annualEnd,
            quarterlyEnd,
            annualRev,
            priorAnnualRev,
            annualNiParent ?? annualNiAfterTax,
            priorAnnualNiParent ?? priorAnnualNiAfterTax,
            annualEpsBasic,
            annualEpsDiluted,
            q3mRev,
            priorQ3mRev,
            ytdRev,
            priorYtdRev,
            q3mNiParent ?? q3mNiAfterTax,
            priorQ3mNiParent ?? priorQ3mNiAfterTax,
            ytdNiParent ?? ytdNiAfterTax,
            priorYtdNiParent ?? priorYtdNiAfterTax,
            ytdEpsBasic,
            priorYtdEpsBasic,
            ytdEpsDiluted,
            priorYtdEpsDiluted,
            qAssets ?? annualAssets,
            qLiab ?? annualLiab,
            qEqParent ?? qEq ?? annualEqParent ?? annualEq,
            qBvps ?? annualBvps);
    }

    private static (string Currency, decimal AnnualScale, decimal QuarterlyScale) ParseCurrenciesAndScales(string rawHtml)
    {
        var matches = CurrencyRegex.Matches(rawHtml);
        if (matches.Count == 0)
        {
            return ("PHP", 1m, 1m);
        }

        var (annualCurrency, annualScale) = ParseOneCurrencyAndScale(CleanText(matches[0].Groups["val"].Value));
        if (matches.Count == 1)
        {
            return (annualCurrency, annualScale, annualScale);
        }

        var (quarterlyCurrency, quarterlyScale) = ParseOneCurrencyAndScale(CleanText(matches[1].Groups["val"].Value));
        var currency = !string.IsNullOrEmpty(quarterlyCurrency) ? quarterlyCurrency : annualCurrency;
        return (currency, annualScale, quarterlyScale);
    }

    private static (string Currency, decimal Scale) ParseOneCurrencyAndScale(string text)
    {
        var currency = text.Contains("USD", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("US$", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("US Dollar", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("U.S. Dollar", StringComparison.OrdinalIgnoreCase)
            ? "USD"
            : text.Contains("PHP", StringComparison.OrdinalIgnoreCase) ||
              text.Contains("Peso", StringComparison.OrdinalIgnoreCase) ||
              text.Contains("₱", StringComparison.Ordinal)
                ? "PHP"
                : string.Empty;

        var scale = 1m;
        if (text.Contains("Billion", StringComparison.OrdinalIgnoreCase))
        {
            scale = 1_000_000_000m;
        }
        else if (text.Contains("Million", StringComparison.OrdinalIgnoreCase))
        {
            scale = 1_000_000m;
        }
        else if (text.Contains("Thousand", StringComparison.OrdinalIgnoreCase))
        {
            scale = 1_000m;
        }

        return (currency, scale);
    }

    private static DateOnly? ParseMatchDate(Match match)
    {
        if (!match.Success)
        {
            return null;
        }

        var raw = Regex.Replace(match.Groups["date"].Value.Trim(), @"\s+", " ");
        return DateOnly.TryParseExact(
            raw,
            DateFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var date)
            ? date
            : null;
    }

    private static string Cell(IReadOnlyList<string> row, int index) =>
        index >= 0 && index < row.Count ? row[index] : string.Empty;

    private static decimal? Scale(decimal? value, decimal unitScale) =>
        value.HasValue ? value.Value * unitScale : null;

    private static List<string> ReadCells(string rowHtml)
    {
        var cells = new List<string>();
        foreach (Match cellMatch in TableCellRegex.Matches(rowHtml))
        {
            cells.Add(CleanText(cellMatch.Groups["cell"].Value));
        }

        return cells;
    }

    private static decimal? ParseDecimal(string raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (text.Length == 0 || text is "-" or "--" or "N/A" or "n/a")
        {
            return null;
        }

        var negative = false;
        if (text.StartsWith('(') && text.EndsWith(')') && text.Length > 2)
        {
            negative = true;
            text = text[1..^1].Trim();
        }

        text = text.Replace("%", string.Empty, StringComparison.Ordinal)
            .Replace(",", string.Empty, StringComparison.Ordinal)
            .Replace("PHP", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("PhP", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("Php", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("₱", string.Empty, StringComparison.Ordinal)
            .Trim();

        if (!decimal.TryParse(text, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed))
        {
            return null;
        }

        return negative ? -Math.Abs(parsed) : parsed;
    }

    private static long? ParseLong(string raw)
    {
        var text = (raw ?? string.Empty).Replace(",", string.Empty, StringComparison.Ordinal).Trim();
        return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    private static string CleanText(string raw)
    {
        var text = Regex.Replace(raw ?? string.Empty, "<.*?>", " ");
        text = WebUtility.HtmlDecode(text);
        return Regex.Replace(text, "\\s+", " ").Trim();
    }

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
