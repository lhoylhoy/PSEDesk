using PseSignalDesk.Application.Models;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;

namespace PseSignalDesk.Application.Services;

/// <summary>
/// Pure, point-in-time calculator for PSE Edge corporate fundamentals, Form 13-1 insider
/// aggregation and trailing 20-day foreign-flow streaks. Enforces strict fiscal-year and
/// currency guards so stale annual reports or USD statements never fabricate PHP multiples.
/// </summary>
public static class FundamentalValuationCalculator
{
    private const int MaxAnnualAgeDays = 550;
    private const int MaxRoeAnnualAgeDays = 730;
    private const decimal MinMeaningfulValuePhp = 1m;

    public static StockFundamentalSnapshot BuildSnapshot(
        string ticker,
        DateOnly asOfDate,
        decimal closePrice,
        decimal usdPhp,
        RawEdgeStockData? stockData,
        RawEdgeFinancialReport? financials,
        DateTime? fetchedAtUtc = null)
    {
        var symbol = (ticker ?? string.Empty).Trim().ToUpperInvariant();
        var currency = NormalizeCurrency(financials?.ReportingCurrency);
        var perShareToPhp = ResolveCurrencyMultiplier(currency, usdPhp);

        decimal? ttmEpsRaw = ComputeTtmEpsRaw(asOfDate, financials);
        decimal? ttmEpsPhp = ttmEpsRaw.HasValue && perShareToPhp.HasValue
            ? Round4(ttmEpsRaw.Value * perShareToPhp.Value)
            : null;

        decimal? bvpsPhp = financials?.BookValuePerShare is decimal bvps && bvps > 0m && perShareToPhp.HasValue
            ? Round4(bvps * perShareToPhp.Value)
            : null;

        decimal? peRatio = closePrice > 0m && ttmEpsPhp is decimal eps && eps > 0.0001m
            ? Round2(closePrice / eps)
            : null;

        decimal? pbRatio = closePrice > 0m && bvpsPhp is decimal book && book > 0.0001m
            ? Round2(closePrice / book)
            : null;

        decimal? roePct = ComputeRoePct(asOfDate, financials);
        decimal? netMarginPct = ComputeNetMarginPct(financials);
        decimal? liabilitiesToEquity = financials is not null &&
            financials.TotalLiabilities.HasValue &&
            financials.StockholdersEquityParent is decimal eq &&
            eq > 0m
            ? Round2(financials.TotalLiabilities.Value / eq)
            : null;

        decimal? revGrowthPct = ComputeGrowthYoY(
            financials?.YtdRevenue,
            financials?.PriorYtdRevenue,
            financials?.AnnualRevenue,
            financials?.PriorAnnualRevenue);

        decimal? niGrowthPct = ComputeGrowthYoY(
            financials?.YtdNetIncomeParent,
            financials?.PriorYtdNetIncomeParent,
            financials?.AnnualNetIncomeParent,
            financials?.PriorAnnualNetIncomeParent);

        return new StockFundamentalSnapshot
        {
            Ticker = symbol,
            AsOfDate = asOfDate,
            FetchedAtUtc = fetchedAtUtc ?? DateTime.UtcNow,
            MarketCapPhp = stockData?.MarketCapPhp,
            OutstandingShares = stockData?.OutstandingShares,
            FreeFloatPct = stockData?.FreeFloatPct,
            ForeignOwnershipLimitPct = stockData?.ForeignOwnershipLimitPct,
            ReportingCurrency = currency,
            ReportingUnitScale = financials?.ReportingUnitScale ?? 1m,
            AnnualPeriodEnd = financials?.AnnualPeriodEnd,
            QuarterlyPeriodEnd = financials?.QuarterlyPeriodEnd,
            AnnualRevenue = financials?.AnnualRevenue,
            PriorAnnualRevenue = financials?.PriorAnnualRevenue,
            AnnualNetIncomeParent = financials?.AnnualNetIncomeParent,
            PriorAnnualNetIncomeParent = financials?.PriorAnnualNetIncomeParent,
            AnnualEpsBasic = financials?.AnnualEpsBasic,
            AnnualEpsDiluted = financials?.AnnualEpsDiluted,
            QuarterlyRevenue3m = financials?.QuarterlyRevenue3m,
            PriorQuarterlyRevenue3m = financials?.PriorQuarterlyRevenue3m,
            YtdRevenue = financials?.YtdRevenue,
            PriorYtdRevenue = financials?.PriorYtdRevenue,
            QuarterlyNetIncomeParent3m = financials?.QuarterlyNetIncomeParent3m,
            PriorQuarterlyNetIncomeParent3m = financials?.PriorQuarterlyNetIncomeParent3m,
            YtdNetIncomeParent = financials?.YtdNetIncomeParent,
            PriorYtdNetIncomeParent = financials?.PriorYtdNetIncomeParent,
            YtdEpsBasic = financials?.YtdEpsBasic,
            PriorYtdEpsBasic = financials?.PriorYtdEpsBasic,
            YtdEpsDiluted = financials?.YtdEpsDiluted,
            PriorYtdEpsDiluted = financials?.PriorYtdEpsDiluted,
            TotalAssets = financials?.TotalAssets,
            TotalLiabilities = financials?.TotalLiabilities,
            StockholdersEquityParent = financials?.StockholdersEquityParent,
            BookValuePerShare = financials?.BookValuePerShare,
            TtmEpsPhp = ttmEpsPhp,
            BookValuePerSharePhp = bvpsPhp,
            PeRatio = peRatio,
            PbRatio = pbRatio,
            RoePct = roePct,
            NetMarginPct = netMarginPct,
            LiabilitiesToEquity = liabilitiesToEquity,
            RevenueGrowthYoYPct = revGrowthPct,
            NetIncomeGrowthYoYPct = niGrowthPct
        };
    }

    /// <summary>
    /// Computes TTM EPS only when Annual and Quarterly belong to consecutive fiscal years
    /// (so a lagging 2023 Annual is never added to a 2026 Q3 YTD figure). Falls back to
    /// Annual EPS alone when the Annual period ended within the last 550 days.
    /// </summary>
    private static decimal? ComputeTtmEpsRaw(DateOnly asOfDate, RawEdgeFinancialReport? financials)
    {
        if (financials is null)
        {
            return null;
        }

        var annualEps = financials.AnnualEpsDiluted ?? financials.AnnualEpsBasic;
        var ytdEps = financials.YtdEpsDiluted ?? financials.YtdEpsBasic;
        var priorYtdEps = financials.PriorYtdEpsDiluted ?? financials.PriorYtdEpsBasic;

        if (annualEps.HasValue &&
            ytdEps.HasValue &&
            priorYtdEps.HasValue &&
            financials.AnnualPeriodEnd is DateOnly annualEnd &&
            financials.QuarterlyPeriodEnd is DateOnly quarterEnd &&
            quarterEnd.Year == annualEnd.Year + 1 &&
            quarterEnd.Month is 3 or 6 or 9)
        {
            return annualEps.Value + ytdEps.Value - priorYtdEps.Value;
        }

        if (annualEps.HasValue &&
            financials.AnnualPeriodEnd is DateOnly freshAnnual &&
            asOfDate.DayNumber - freshAnnual.DayNumber <= MaxAnnualAgeDays)
        {
            return annualEps.Value;
        }

        return null;
    }

    private static decimal? ComputeRoePct(DateOnly asOfDate, RawEdgeFinancialReport? financials)
    {
        if (financials is null ||
            !financials.AnnualNetIncomeParent.HasValue ||
            financials.StockholdersEquityParent is not decimal equity ||
            equity <= 0m)
        {
            return null;
        }

        if (financials.AnnualPeriodEnd is DateOnly annualEnd &&
            asOfDate.DayNumber - annualEnd.DayNumber > MaxRoeAnnualAgeDays)
        {
            return null;
        }

        return Round2((financials.AnnualNetIncomeParent.Value / equity) * 100m);
    }

    private static decimal? ComputeNetMarginPct(RawEdgeFinancialReport? financials)
    {
        if (financials is null)
        {
            return null;
        }

        if (financials.YtdNetIncomeParent.HasValue &&
            financials.YtdRevenue is decimal ytdRev &&
            ytdRev > 0m)
        {
            return Round2((financials.YtdNetIncomeParent.Value / ytdRev) * 100m);
        }

        if (financials.AnnualNetIncomeParent.HasValue &&
            financials.AnnualRevenue is decimal annRev &&
            annRev > 0m)
        {
            return Round2((financials.AnnualNetIncomeParent.Value / annRev) * 100m);
        }

        return null;
    }

    private static decimal? ComputeGrowthYoY(
        decimal? ytdCurrent,
        decimal? ytdPrior,
        decimal? annualCurrent,
        decimal? annualPrior)
    {
        if (ytdCurrent.HasValue && ytdPrior is decimal yp && yp > 0m)
        {
            return Round2(((ytdCurrent.Value - yp) / yp) * 100m);
        }

        if (annualCurrent.HasValue && annualPrior is decimal ap && ap > 0m)
        {
            return Round2(((annualCurrent.Value - ap) / ap) * 100m);
        }

        return null;
    }

    public static StockFundamentalsDto ToDto(StockFundamentalSnapshot snapshot) => new(
        snapshot.AsOfDate,
        snapshot.MarketCapPhp,
        snapshot.OutstandingShares,
        snapshot.FreeFloatPct,
        snapshot.ForeignOwnershipLimitPct,
        snapshot.ReportingCurrency,
        snapshot.AnnualPeriodEnd,
        snapshot.QuarterlyPeriodEnd,
        snapshot.TtmEpsPhp,
        snapshot.BookValuePerSharePhp,
        snapshot.PeRatio,
        snapshot.PbRatio,
        snapshot.RoePct,
        snapshot.NetMarginPct,
        snapshot.LiabilitiesToEquity,
        snapshot.RevenueGrowthYoYPct,
        snapshot.NetIncomeGrowthYoYPct);

    /// <summary>
    /// Aggregates point-in-time insider activity strictly up to <paramref name="asOfDate"/>.
    /// </summary>
    public static InsiderActivitySummaryDto SummarizeInsiders(
        IReadOnlyList<InsiderTransaction>? transactions,
        DateOnly asOfDate)
    {
        if (transactions is null || transactions.Count == 0)
        {
            return new InsiderActivitySummaryDto(0m, 0m, 0, 0, 0, 0, "NONE", Array.Empty<InsiderTransactionDto>());
        }

        var cutoff90 = asOfDate.AddDays(-90);
        var cutoff30 = asOfDate.AddDays(-30);

        var scoped90 = transactions
            .Where(t => t.AnnouncedDate <= asOfDate && t.AnnouncedDate >= cutoff90)
            .OrderByDescending(t => t.AnnouncedDate)
            .ThenByDescending(t => t.TransactionDate ?? t.AnnouncedDate)
            .ToList();

        if (scoped90.Count == 0)
        {
            return new InsiderActivitySummaryDto(0m, 0m, 0, 0, 0, 0, "NONE", Array.Empty<InsiderTransactionDto>());
        }

        var scoped30 = scoped90.Where(t => t.AnnouncedDate >= cutoff30).ToList();

        decimal NetSignedValue(IEnumerable<InsiderTransaction> rows) =>
            rows.Sum(t =>
            {
                var value = t.TotalValuePhp ?? (t.PricePerSharePhp.HasValue ? t.Shares * t.PricePerSharePhp.Value : 0m);
                return t.Direction == InsiderTransactionDirection.ACQUIRED ? value : -value;
            });

        var net30 = decimal.Round(NetSignedValue(scoped30), 2, MidpointRounding.AwayFromZero);
        var net90 = decimal.Round(NetSignedValue(scoped90), 2, MidpointRounding.AwayFromZero);

        var buys30 = scoped30.Where(t => t.Direction == InsiderTransactionDirection.ACQUIRED).ToList();
        var sells30 = scoped30.Where(t => t.Direction == InsiderTransactionDirection.DISPOSED).ToList();

        var distinctBuyers30 = buys30
            .Select(t => t.InsiderName.Trim())
            .Where(n => n.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        var distinctSellers30 = sells30
            .Select(t => t.InsiderName.Trim())
            .Where(n => n.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        var totalBuyValue90 = scoped90
            .Where(t => t.Direction == InsiderTransactionDirection.ACQUIRED)
            .Sum(t => t.TotalValuePhp ?? 0m);
        var totalSellValue90 = scoped90
            .Where(t => t.Direction == InsiderTransactionDirection.DISPOSED)
            .Sum(t => t.TotalValuePhp ?? 0m);

        var signal = ResolveInsiderSignal(buys30.Count, sells30.Count, net30, net90, totalBuyValue90, totalSellValue90);

        var recent = scoped90
            .Take(5)
            .Select(t => new InsiderTransactionDto(
                t.AnnouncedDate,
                t.TransactionDate,
                t.InsiderName,
                t.InsiderRole,
                t.Direction.ToString(),
                t.Shares,
                t.PricePerSharePhp,
                t.TotalValuePhp,
                t.OwnershipForm))
            .ToList();

        return new InsiderActivitySummaryDto(
            net30,
            net90,
            buys30.Count,
            sells30.Count,
            distinctBuyers30,
            distinctSellers30,
            signal,
            recent);
    }

    private static string ResolveInsiderSignal(
        int buys30,
        int sells30,
        decimal net30,
        decimal net90,
        decimal totalBuy90,
        decimal totalSell90)
    {
        if (buys30 > 0 && sells30 > 0)
        {
            if (net30 > MinMeaningfulValuePhp && totalBuy90 >= totalSell90 * 1.5m)
            {
                return "NET_BUYING";
            }

            if (net30 < -MinMeaningfulValuePhp && totalSell90 >= totalBuy90 * 1.5m)
            {
                return "NET_SELLING";
            }

            return "MIXED";
        }

        if (net30 > MinMeaningfulValuePhp || (buys30 > 0 && sells30 == 0))
        {
            return "NET_BUYING";
        }

        if (net30 < -MinMeaningfulValuePhp || (sells30 > 0 && buys30 == 0))
        {
            return "NET_SELLING";
        }

        if (net90 > MinMeaningfulValuePhp)
        {
            return "NET_BUYING";
        }

        if (net90 < -MinMeaningfulValuePhp)
        {
            return "NET_SELLING";
        }

        return totalBuy90 > 0m || totalSell90 > 0m ? "MIXED" : "NONE";
    }

    /// <summary>
    /// Builds a 5D/20D foreign-flow accumulation/distribution streak from stored daily metrics
    /// (newest-first). Returns null when zero sessions in the 20-day window reported DQR flow.
    /// </summary>
    public static ForeignFlowStreakDto? ComputeForeignFlowStreak(IReadOnlyList<StockDailyMetric>? trailingMetrics)
    {
        if (trailingMetrics is null || trailingMetrics.Count == 0)
        {
            return null;
        }

        var ordered = trailingMetrics
            .OrderByDescending(m => m.TradeDate)
            .Take(20)
            .ToList();

        var reported = ordered.Where(m => m.NetForeignTodayPhp.HasValue).ToList();
        if (reported.Count == 0)
        {
            return null;
        }

        var latest = ordered[0];
        var todayPhp = latest.NetForeignTodayPhp;
        var cum5 = ordered.Take(5).Where(m => m.NetForeignTodayPhp.HasValue).Sum(m => m.NetForeignTodayPhp!.Value);
        var cum20 = reported.Sum(m => m.NetForeignTodayPhp!.Value);

        var streak = 0;
        var streakSign = 0;

        foreach (var row in ordered)
        {
            if (!row.NetForeignTodayPhp.HasValue)
            {
                break;
            }

            var value = row.NetForeignTodayPhp.Value;
            if (value == 0m)
            {
                break;
            }

            var sign = value > 0m ? 1 : -1;
            if (streakSign == 0)
            {
                streakSign = sign;
                streak = sign;
            }
            else if (sign == streakSign)
            {
                streak += sign;
            }
            else
            {
                break;
            }
        }

        decimal? flowPctOfTurnover = latest.AvgTurnover20dPhp > 0m && reported.Count > 0
            ? Round2((cum20 / (latest.AvgTurnover20dPhp * reported.Count)) * 100m)
            : null;

        return new ForeignFlowStreakDto(
            todayPhp,
            decimal.Round(cum5, 2, MidpointRounding.AwayFromZero),
            decimal.Round(cum20, 2, MidpointRounding.AwayFromZero),
            streak,
            reported.Count,
            flowPctOfTurnover);
    }

    public static IReadOnlyDictionary<string, InsiderActivitySummaryDto> SummarizeInsidersByTicker(
        IReadOnlyList<InsiderTransaction>? transactions,
        DateOnly asOfDate)
    {
        var map = new Dictionary<string, InsiderActivitySummaryDto>(StringComparer.OrdinalIgnoreCase);
        if (transactions is null || transactions.Count == 0)
        {
            return map;
        }

        foreach (var group in transactions.GroupBy(t => t.Ticker, StringComparer.OrdinalIgnoreCase))
        {
            var summary = SummarizeInsiders(group.ToList(), asOfDate);
            if (!string.Equals(summary.Signal, "NONE", StringComparison.OrdinalIgnoreCase) ||
                summary.RecentTransactions.Count > 0)
            {
                map[group.Key] = summary;
            }
        }

        return map;
    }

    public static IReadOnlyDictionary<string, ForeignFlowStreakDto> ComputeForeignFlowStreaksByTicker(
        IReadOnlyList<StockDailyMetric>? trailingMetrics,
        DateOnly upToDate)
    {
        var map = new Dictionary<string, ForeignFlowStreakDto>(StringComparer.OrdinalIgnoreCase);
        if (trailingMetrics is null || trailingMetrics.Count == 0)
        {
            return map;
        }

        foreach (var group in trailingMetrics
            .Where(m => m.TradeDate <= upToDate)
            .GroupBy(m => m.Ticker, StringComparer.OrdinalIgnoreCase))
        {
            var streak = ComputeForeignFlowStreak(group.ToList());
            if (streak is not null)
            {
                map[group.Key] = streak;
            }
        }

        return map;
    }

    public static IReadOnlyList<MacroCalendarEventDto> ToMacroEventDtos(
        IReadOnlyList<MacroCalendarEvent>? events,
        DateOnly referenceDate)
    {
        if (events is null || events.Count == 0)
        {
            return Array.Empty<MacroCalendarEventDto>();
        }

        return events
            .OrderBy(e => e.EventDate)
            .ThenBy(e => e.Category)
            .ThenBy(e => e.Title, StringComparer.Ordinal)
            .Select(e => new MacroCalendarEventDto(
                e.Id,
                e.EventDate,
                e.Category.ToString(),
                e.Title,
                e.Impact,
                e.EventDate.DayNumber - referenceDate.DayNumber,
                e.Notes,
                e.Source))
            .ToList();
    }

    public static TickerResearchNoteDto ToNoteDto(TickerResearchNote note) => new(
        note.Id,
        note.Ticker,
        note.AsOfDate,
        note.Category.ToString(),
        note.Conviction.ToString(),
        note.Title,
        note.Body,
        note.KpiSummary,
        note.SourceAttribution,
        note.CreatedAtUtc,
        note.UpdatedAtUtc);

    /// <summary>
    /// Aggregates point-in-time Ticker Research Vault notes strictly on or before
    /// <paramref name="asOfDate"/> so backdated/historical views stay leak-free.
    /// </summary>
    public static TickerResearchNoteSummaryDto? SummarizeResearchNotes(
        IReadOnlyList<TickerResearchNote>? notes,
        DateOnly asOfDate,
        int maxRecent = 3)
    {
        if (notes is null || notes.Count == 0)
        {
            return null;
        }

        var scoped = notes
            .Where(n => n.AsOfDate <= asOfDate)
            .OrderByDescending(n => n.AsOfDate)
            .ThenByDescending(n => n.Id)
            .ToList();

        if (scoped.Count == 0)
        {
            return null;
        }

        var bullish = scoped.Count(n => n.Conviction == ResearchNoteConviction.BULLISH);
        var bearish = scoped.Count(n => n.Conviction == ResearchNoteConviction.BEARISH);
        var neutral = scoped.Count(n => n.Conviction == ResearchNoteConviction.NEUTRAL);
        var recent = scoped.Take(Math.Max(0, maxRecent)).Select(ToNoteDto).ToList();

        return new TickerResearchNoteSummaryDto(scoped.Count, bullish, bearish, neutral, recent);
    }

    public static IReadOnlyDictionary<string, TickerResearchNoteSummaryDto> SummarizeResearchNotesByTicker(
        IReadOnlyList<TickerResearchNote>? notes,
        DateOnly asOfDate,
        int maxRecent = 3)
    {
        var map = new Dictionary<string, TickerResearchNoteSummaryDto>(StringComparer.OrdinalIgnoreCase);
        if (notes is null || notes.Count == 0)
        {
            return map;
        }

        foreach (var group in notes
            .Where(n => n.AsOfDate <= asOfDate)
            .GroupBy(n => n.Ticker, StringComparer.OrdinalIgnoreCase))
        {
            var summary = SummarizeResearchNotes(group.ToList(), asOfDate, maxRecent);
            if (summary is not null)
            {
                map[group.Key] = summary;
            }
        }

        return map;
    }

    /// <summary>
    /// Computes the statistical median of non-empty values, rounded to 2 decimal places.
    /// </summary>
    public static decimal? ComputeMedian(IEnumerable<decimal> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        if (sorted.Count == 0)
        {
            return null;
        }

        var mid = sorted.Count / 2;
        var median = (sorted.Count % 2) == 1
            ? sorted[mid]
            : (sorted[mid - 1] + sorted[mid]) / 2m;

        return Round2(median);
    }

    public static decimal? ComputeRelativeDeltaPct(decimal? stockMultiple, decimal? sectorMedian)
    {
        if (stockMultiple is not decimal value ||
            sectorMedian is not decimal median ||
            value <= 0m ||
            median <= 0m)
        {
            return null;
        }

        return decimal.Round(((value - median) / median) * 100m, 1, MidpointRounding.AwayFromZero);
    }

    public static string ResolveRelativeValuationTag(decimal? peDeltaPct, decimal? pbDeltaPct)
    {
        var primaryDelta = peDeltaPct ?? pbDeltaPct;
        if (primaryDelta is null)
        {
            return "UNREPORTED";
        }

        if (primaryDelta <= -15m)
        {
            return "DISCOUNT";
        }

        if (primaryDelta >= 15m)
        {
            return "PREMIUM";
        }

        return "INLINE";
    }

    /// <summary>
    /// Computes peer-relative P/E, P/B, and ROE comparisons for every stock in
    /// <paramref name="universeMetrics"/> that has a fundamental snapshot, benchmarked against
    /// same-sector peers (excluding null/non-positive multiples from medians).
    /// </summary>
    public static IReadOnlyDictionary<string, PeerValuationContextDto> ComputePeerValuationByTicker(
        IReadOnlyList<StockDailyMetric>? universeMetrics,
        IReadOnlyDictionary<string, StockFundamentalsDto>? fundamentalsByTicker)
    {
        var result = new Dictionary<string, PeerValuationContextDto>(StringComparer.OrdinalIgnoreCase);
        if (universeMetrics is null || universeMetrics.Count == 0 ||
            fundamentalsByTicker is null || fundamentalsByTicker.Count == 0)
        {
            return result;
        }

        var mediansBySector = new Dictionary<string, (decimal? Pe, decimal? Pb, decimal? Roe)>(StringComparer.OrdinalIgnoreCase);

        foreach (var group in universeMetrics.GroupBy(m => m.Sector, StringComparer.OrdinalIgnoreCase))
        {
            var peValues = new List<decimal>();
            var pbValues = new List<decimal>();
            var roeValues = new List<decimal>();

            foreach (var metric in group)
            {
                if (!fundamentalsByTicker.TryGetValue(metric.Ticker, out var f))
                {
                    continue;
                }

                if (f.PeRatio is decimal pe && pe > 0m)
                {
                    peValues.Add(pe);
                }

                if (f.PbRatio is decimal pb && pb > 0m)
                {
                    pbValues.Add(pb);
                }

                if (f.RoePct is decimal roe)
                {
                    roeValues.Add(roe);
                }
            }

            mediansBySector[group.Key] = (
                ComputeMedian(peValues),
                ComputeMedian(pbValues),
                ComputeMedian(roeValues));
        }

        foreach (var metric in universeMetrics)
        {
            if (!fundamentalsByTicker.TryGetValue(metric.Ticker, out var f) ||
                !mediansBySector.TryGetValue(metric.Sector, out var med))
            {
                continue;
            }

            var peDelta = ComputeRelativeDeltaPct(f.PeRatio, med.Pe);
            var pbDelta = ComputeRelativeDeltaPct(f.PbRatio, med.Pb);
            var tag = ResolveRelativeValuationTag(peDelta, pbDelta);

            result[metric.Ticker] = new PeerValuationContextDto(
                med.Pe,
                med.Pb,
                med.Roe,
                peDelta,
                pbDelta,
                tag);
        }

        return result;
    }

    private static string NormalizeCurrency(string? currency)
    {
        var trimmed = (currency ?? string.Empty).Trim().ToUpperInvariant();
        if (trimmed is "PHP" or "USD")
        {
            return trimmed;
        }

        return string.Empty;
    }

    private static decimal? ResolveCurrencyMultiplier(string currency, decimal usdPhp) => currency switch
    {
        "PHP" => 1m,
        "USD" when usdPhp > 0m => usdPhp,
        _ => null
    };

    private static decimal Round2(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    private static decimal Round4(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero);
}
