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
/// The official PSE Daily Quotation Report: URL templates, download and the foreign-flow
/// overlay applied to a session.
/// </summary>
public sealed partial class PseMarketDataProvider
{
    /// <summary>
    /// Tries each configured date-addressed DQR source in order. This is best-effort in every
    /// direction: no templates configured, a 404, a non-2xx status, an unparseable file or a
    /// timeout all leave foreign flow unreported (null), and the live tape still runs.
    /// </summary>
    private async Task<ParsedDailyQuotationReport?> TryFetchQuotationReportAsync(
        DateOnly sessionDate,
        Task<IReadOnlyList<PseTickerInfo>> universeTask,
        CancellationToken cancellationToken)
    {
        if (_options.PseDailyQuotationUrlTemplates.Count == 0)
        {
            return null;
        }

        // The report prints companies, not only tickers, so the parser needs the session's symbol
        // vocabulary to find the ticker column. That vocabulary is the live universe — the same one
        // the screen ranks — never a compiled list: with a literal, every name outside it would be
        // silently dropped from the foreign-flow import.
        IReadOnlySet<string> listedSymbols;

        try
        {
            var universe = await universeTask;
            listedSymbols = universe
                .Select(info => info.Ticker)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (MarketDataUnavailableException ex)
        {
            // The stock fan-out raises the same failure; the report is simply not read for a
            // session that cannot be ranked.
            _logger.LogWarning(
                "PSE Daily Quotation Report skipped: no live universe to recognize its symbols ({Reason}).",
                ex.Message);

            return null;
        }

        foreach (var template in _options.PseDailyQuotationUrlTemplates)
        {
            if (string.IsNullOrWhiteSpace(template))
            {
                continue;
            }

            var expanded = ExpandQuotationReportUrl(template, sessionDate);

            if (!Uri.TryCreate(expanded, UriKind.Absolute, out var uri))
            {
                _logger.LogWarning("Ignoring malformed PSE DQR template: {Template}", template);
                continue;
            }

            try
            {
                using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                requestTimeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.RequestTimeoutSeconds)));

                using var response = await _httpClient.GetAsync(uri, requestTimeout.Token);

                if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                {
                    _feedHealth.RecordSkipped(
                        FeedSource.QuotationReport,
                        $"{sessionDate:yyyy-MM-dd}: no report published at {(int)response.StatusCode} for the configured template.");

                    _logger.LogInformation(
                        "No PSE Daily Quotation Report at {Url} (HTTP {Status}).",
                        uri,
                        (int)response.StatusCode);
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                {
                    _feedHealth.RecordFailure(
                        FeedSource.QuotationReport,
                        $"{sessionDate:yyyy-MM-dd}: HTTP {(int)response.StatusCode}.");

                    _logger.LogWarning(
                        "PSE Daily Quotation Report at {Url} returned HTTP {Status}; foreign flow stays unreported.",
                        uri,
                        (int)response.StatusCode);
                    continue;
                }

                var content = await response.Content.ReadAsByteArrayAsync(requestTimeout.Token);
                var report = _quotationParser.Parse(uri.AbsolutePath, content, listedSymbols);

                if (!report.HasData)
                {
                    _feedHealth.RecordDegraded(
                        FeedSource.QuotationReport,
                        $"{sessionDate:yyyy-MM-dd}: the report answered but contained no recognizable foreign-flow rows.");

                    _logger.LogWarning(
                        "PSE Daily Quotation Report at {Url} contained no recognizable foreign-flow rows.",
                        uri);
                    continue;
                }

                _feedHealth.RecordSuccess(
                    FeedSource.QuotationReport,
                    $"{sessionDate:yyyy-MM-dd}: market net foreign {(report.MarketNetForeignFlowPhp is decimal flow ? flow.ToString("0.##", CultureInfo.InvariantCulture) : "unreported")}, {report.ByTicker.Count} ticker(s).",
                    report.ByTicker.Count);

                _logger.LogInformation(
                    "Parsed the official PSE Daily Quotation Report for {Date}: market net foreign {Flow}, " +
                    "{Tickers} tickers, {Suspended} suspended.",
                    sessionDate,
                    report.MarketNetForeignFlowPhp?.ToString("0.##") ?? "unreported",
                    report.ByTicker.Count,
                    report.SuspendedTickers.Count);

                return report;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _feedHealth.RecordFailure(
                    FeedSource.QuotationReport,
                    $"{sessionDate:yyyy-MM-dd}: {ex.GetType().Name} while reading the report.");

                _logger.LogWarning(ex, "PSE Daily Quotation Report fetch failed for {Url}.", uri);
            }
        }

        return null;
    }

    private static string ExpandQuotationReportUrl(string template, DateOnly sessionDate) =>
        template
            .Replace("{yyyy}", sessionDate.ToString("yyyy", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{MMddyyyy}", sessionDate.ToString("MMddyyyy", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{MMddyy}", sessionDate.ToString("MMddyy", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Overlays the official report onto the fetched stocks: per-ticker net foreign flow plus a
    /// synthetic halt disclosure for suspended names. A ticker the report does not mention keeps
    /// its previous value, which is null (unreported) in the live path.
    /// </summary>
    private static IReadOnlyList<StockMarketData> ApplyQuotationReport(
        IReadOnlyList<StockMarketData> stocks,
        ParsedDailyQuotationReport? report,
        DateOnly sessionDate)
    {
        if (report is null)
        {
            return stocks;
        }

        var suspended = new HashSet<string>(report.SuspendedTickers, StringComparer.OrdinalIgnoreCase);
        var updated = new List<StockMarketData>(stocks.Count);

        foreach (var stock in stocks)
        {
            var changed = false;
            var netForeign = stock.NetForeignTodayPhp;

            if (report.ByTicker.TryGetValue(stock.Ticker, out var quote))
            {
                netForeign = decimal.Round(quote.NetForeignPhp, 2, MidpointRounding.AwayFromZero);
                changed = netForeign != stock.NetForeignTodayPhp;
            }

            var disclosures = stock.Disclosures;

            if (suspended.Contains(stock.Ticker))
            {
                var alreadyRecorded = disclosures.Any(disclosure =>
                    disclosure.Date == sessionDate &&
                    PseDisclosureClassifier.Classify(disclosure.Headline).Category == DisclosureCategory.TRADING_HALT);

                if (!alreadyRecorded)
                {
                    disclosures = disclosures
                        .Concat(new[]
                        {
                            new StockDisclosure(
                                sessionDate,
                                $"{stock.Ticker} was listed as suspended in the official PSE Daily Quotation Report",
                                "Disclosure",
                                "PSE DQR")
                        })
                        .ToList();

                    changed = true;
                }
            }

            updated.Add(changed
                ? stock with { NetForeignTodayPhp = netForeign, Disclosures = disclosures }
                : stock);
        }

        return updated;
    }
}
