using PseSignalDesk.Application.Models;
using PseSignalDesk.Application.Services;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;

namespace PseSignalDesk.Tests.Application;

public sealed class FundamentalValuationCalculatorTests
{
    [Fact]
    public void BuildSnapshot_blocks_ttm_eps_when_annual_lags_quarterly_by_multiple_years()
    {
        // Live JFC case: Annual = 2023, Quarterly = 2026 Q3. Mixing them would fabricate TTM EPS.
        var financials = new RawEdgeFinancialReport(
            ReportingCurrency: "PHP",
            ReportingUnitScale: 1_000m,
            AnnualPeriodEnd: new DateOnly(2023, 12, 31),
            QuarterlyPeriodEnd: new DateOnly(2026, 9, 30),
            AnnualRevenue: 308_012_332_000m,
            PriorAnnualRevenue: 272_051_854_000m,
            AnnualNetIncomeParent: 10_871_634_000m,
            PriorAnnualNetIncomeParent: 10_316_529_000m,
            AnnualEpsBasic: 9.39m,
            AnnualEpsDiluted: 9.36m,
            QuarterlyRevenue3m: 88_941_339_000m,
            PriorQuarterlyRevenue3m: 77_378_002_000m,
            YtdRevenue: 252_559_660_000m,
            PriorYtdRevenue: 226_273_495_000m,
            QuarterlyNetIncomeParent3m: 3_259_015_000m,
            PriorQuarterlyNetIncomeParent3m: 3_033_564_000m,
            YtdNetIncomeParent: 8_126_290_000m,
            PriorYtdNetIncomeParent: 8_650_192_000m,
            YtdEpsBasic: 7.01m,
            PriorYtdEpsBasic: 7.48m,
            YtdEpsDiluted: 7.01m,
            PriorYtdEpsDiluted: 7.46m,
            TotalAssets: 294_945_947_000m,
            TotalLiabilities: 209_100_813_000m,
            StockholdersEquityParent: 85_385_275_000m,
            BookValuePerShare: 68.57m);

        var snap = FundamentalValuationCalculator.BuildSnapshot(
            "JFC",
            new DateOnly(2026, 11, 27),
            closePrice: 147.00m,
            usdPhp: 58.50m,
            stockData: new RawEdgeStockData(159_139_491_448m, 1_120_700_644L, 45.65m, 100m),
            financials: financials);

        Assert.Null(snap.TtmEpsPhp);
        Assert.Null(snap.PeRatio);
        Assert.Null(snap.RoePct); // Annual is > 730 days old
        Assert.Equal(68.57m, snap.BookValuePerSharePhp);
        Assert.Equal(2.14m, snap.PbRatio);
        Assert.Equal(11.62m, snap.RevenueGrowthYoYPct);
        Assert.Equal(-6.06m, snap.NetIncomeGrowthYoYPct);
    }

    [Fact]
    public void BuildSnapshot_computes_ttm_eps_and_converts_usd_statements()
    {
        var financials = new RawEdgeFinancialReport(
            ReportingCurrency: "USD",
            ReportingUnitScale: 1_000_000m,
            AnnualPeriodEnd: new DateOnly(2025, 12, 31),
            QuarterlyPeriodEnd: new DateOnly(2026, 9, 30),
            AnnualRevenue: 2_500_000_000m,
            PriorAnnualRevenue: 2_200_000_000m,
            AnnualNetIncomeParent: 600_000_000m,
            PriorAnnualNetIncomeParent: 500_000_000m,
            AnnualEpsBasic: 0.30m,
            AnnualEpsDiluted: 0.30m,
            QuarterlyRevenue3m: null,
            PriorQuarterlyRevenue3m: null,
            YtdRevenue: 2_000_000_000m,
            PriorYtdRevenue: 1_800_000_000m,
            QuarterlyNetIncomeParent3m: null,
            PriorQuarterlyNetIncomeParent3m: null,
            YtdNetIncomeParent: 500_000_000m,
            PriorYtdNetIncomeParent: 420_000_000m,
            YtdEpsBasic: 0.25m,
            PriorYtdEpsBasic: 0.21m,
            YtdEpsDiluted: 0.25m,
            PriorYtdEpsDiluted: 0.21m,
            TotalAssets: 7_000_000_000m,
            TotalLiabilities: 4_000_000_000m,
            StockholdersEquityParent: 2_000_000_000m,
            BookValuePerShare: 1.00m);

        // TTM EPS in USD = 0.30 + 0.25 - 0.21 = 0.34 USD -> at 58.00 = 19.72 PHP
        var snap = FundamentalValuationCalculator.BuildSnapshot(
            "ICT",
            new DateOnly(2026, 11, 27),
            closePrice: 394.40m,
            usdPhp: 58.00m,
            stockData: null,
            financials: financials);

        Assert.Equal(19.72m, snap.TtmEpsPhp);
        Assert.Equal(20.00m, snap.PeRatio);
        Assert.Equal(58.00m, snap.BookValuePerSharePhp);
        Assert.Equal(6.80m, snap.PbRatio);
        Assert.Equal(30.00m, snap.RoePct);
        Assert.Equal(25.00m, snap.NetMarginPct);
    }

    [Fact]
    public void SummarizeInsiders_filters_point_in_time_and_computes_net_buying()
    {
        var asOf = new DateOnly(2026, 11, 27);
        var rows = new List<InsiderTransaction>
        {
            new()
            {
                Ticker = "JFC",
                EdgeNo = "e1",
                RowOrdinal = 1,
                AnnouncedDate = new DateOnly(2026, 11, 26),
                InsiderName = "Director A",
                InsiderRole = "Director",
                Direction = InsiderTransactionDirection.ACQUIRED,
                Shares = 50_000,
                PricePerSharePhp = 142m,
                TotalValuePhp = 7_100_000m
            },
            new()
            {
                Ticker = "JFC",
                EdgeNo = "e2",
                RowOrdinal = 1,
                AnnouncedDate = new DateOnly(2026, 12, 01), // future filing must be excluded
                InsiderName = "Future Seller",
                Direction = InsiderTransactionDirection.DISPOSED,
                Shares = 100_000,
                PricePerSharePhp = 150m,
                TotalValuePhp = 15_000_000m
            }
        };

        var summary = FundamentalValuationCalculator.SummarizeInsiders(rows, asOf);

        Assert.Equal("NET_BUYING", summary.Signal);
        Assert.Equal(7_100_000m, summary.NetBuyPhp30d);
        Assert.Equal(1, summary.BuyCount30d);
        Assert.Equal(0, summary.SellCount30d);
        Assert.Single(summary.RecentTransactions);
    }

    [Fact]
    public void ComputeForeignFlowStreak_counts_consecutive_days_and_returns_null_when_unreported()
    {
        var noDqr = new[]
        {
            new StockDailyMetric { Ticker = "SM", TradeDate = new DateOnly(2026, 11, 27), NetForeignTodayPhp = null },
            new StockDailyMetric { Ticker = "SM", TradeDate = new DateOnly(2026, 11, 26), NetForeignTodayPhp = null }
        };
        Assert.Null(FundamentalValuationCalculator.ComputeForeignFlowStreak(noDqr));

        var streakRows = new[]
        {
            new StockDailyMetric { Ticker = "SM", TradeDate = new DateOnly(2026, 11, 27), AvgTurnover20dPhp = 100_000_000m, NetForeignTodayPhp = 15_000_000m },
            new StockDailyMetric { Ticker = "SM", TradeDate = new DateOnly(2026, 11, 26), AvgTurnover20dPhp = 100_000_000m, NetForeignTodayPhp = 10_000_000m },
            new StockDailyMetric { Ticker = "SM", TradeDate = new DateOnly(2026, 11, 25), AvgTurnover20dPhp = 100_000_000m, NetForeignTodayPhp = 5_000_000m },
            new StockDailyMetric { Ticker = "SM", TradeDate = new DateOnly(2026, 11, 24), AvgTurnover20dPhp = 100_000_000m, NetForeignTodayPhp = -8_000_000m }
        };

        var streak = FundamentalValuationCalculator.ComputeForeignFlowStreak(streakRows);

        Assert.NotNull(streak);
        Assert.Equal(3, streak!.ConsecutiveDays);
        Assert.Equal(22_000_000m, streak.Cumulative5dPhp);
        Assert.Equal(22_000_000m, streak.Cumulative20dPhp);
        Assert.Equal(4, streak.SessionsReported20d);
        Assert.Equal(5.50m, streak.FlowPctOfTurnover20d);
    }

    [Fact]
    public void SummarizeResearchNotes_filters_point_in_time_and_counts_convictions()
    {
        var asOf = new DateOnly(2026, 11, 28);
        var notes = new List<TickerResearchNote>
        {
            new()
            {
                Id = 1,
                Ticker = "ICT",
                AsOfDate = new DateOnly(2026, 11, 20),
                Category = ResearchNoteCategory.OPERATIONAL_KPI,
                Conviction = ResearchNoteConviction.NEUTRAL,
                Title = "Manila container berth KPI",
                Body = "Steady utilization."
            },
            new()
            {
                Id = 2,
                Ticker = "ICT",
                AsOfDate = new DateOnly(2026, 11, 27),
                Category = ResearchNoteCategory.CHANNEL_CHECK,
                Conviction = ResearchNoteConviction.BULLISH,
                Title = "Customs broker check",
                Body = "Higher export volume ahead of holidays.",
                KpiSummary = "+8% TEU checks"
            },
            new()
            {
                Id = 3,
                Ticker = "ICT",
                AsOfDate = new DateOnly(2026, 12, 01), // Future relative to asOf -> must exclude
                Category = ResearchNoteCategory.MANAGEMENT_CALL,
                Conviction = ResearchNoteConviction.BEARISH,
                Title = "Future note",
                Body = "Excluded."
            }
        };

        var summary = FundamentalValuationCalculator.SummarizeResearchNotes(notes, asOf);

        Assert.NotNull(summary);
        Assert.Equal(2, summary!.TotalNotes);
        Assert.Equal(1, summary.BullishCount);
        Assert.Equal(1, summary.NeutralCount);
        Assert.Equal(0, summary.BearishCount);
        Assert.Equal("Customs broker check", summary.RecentNotes[0].Title);
    }

    [Fact]
    public void ComputeMedian_handles_empty_odd_and_even_inputs()
    {
        Assert.Null(FundamentalValuationCalculator.ComputeMedian(Array.Empty<decimal>()));
        Assert.Equal(15.0m, FundamentalValuationCalculator.ComputeMedian(new[] { 22.0m, 8.0m, 15.0m }));
        Assert.Equal(13.5m, FundamentalValuationCalculator.ComputeMedian(new[] { 8.0m, 12.0m, 15.0m, 22.0m }));
    }

    [Fact]
    public void ComputePeerValuationByTicker_computes_sector_medians_ignoring_non_positive_multiples()
    {
        var date = new DateOnly(2026, 11, 28);
        var metrics = new List<StockDailyMetric>
        {
            new() { Ticker = "ICT", Sector = "Industrial", TradeDate = date },
            new() { Ticker = "MER", Sector = "Industrial", TradeDate = date },
            new() { Ticker = "DMC", Sector = "Industrial", TradeDate = date },
            new() { Ticker = "LOSS", Sector = "Industrial", TradeDate = date }
        };

        var fundamentals = new Dictionary<string, StockFundamentalsDto>(StringComparer.OrdinalIgnoreCase)
        {
            ["ICT"] = new(date, 1m, 1, 50m, 40m, "USD", date, date, 10m, 40m, 22.0m, 9.0m, 48.0m, 25m, 1.5m, 10m, 12m),
            ["MER"] = new(date, 1m, 1, 30m, 40m, "PHP", date, date, 30m, 100m, 15.0m, 4.0m, 24.0m, 12m, 1.0m, 5m, 8m),
            ["DMC"] = new(date, 1m, 1, 25m, 40m, "PHP", date, date, 1.4m, 9m, 8.0m, 1.2m, 18.0m, 15m, 0.8m, 3m, 4m),
            ["LOSS"] = new(date, 1m, 1, 25m, 40m, "PHP", date, date, -1m, 5m, -5.0m, 0.8m, -4.0m, -2m, 2.0m, -5m, -10m)
        };

        var peers = FundamentalValuationCalculator.ComputePeerValuationByTicker(metrics, fundamentals);

        Assert.Equal(15.0m, peers["ICT"].SectorMedianPeRatio); // non-positive -5.0 excluded; median of [8, 15, 22]
        Assert.Equal("PREMIUM", peers["ICT"].RelativeValuationTag);
        Assert.Equal("INLINE", peers["MER"].RelativeValuationTag);
        Assert.Equal("DISCOUNT", peers["DMC"].RelativeValuationTag);
        Assert.Equal(46.7m, peers["ICT"].PeVsSectorMedianPct);
        Assert.Equal("DISCOUNT", peers["LOSS"].RelativeValuationTag); // negative P/E falls back to P/B (0.8 vs median 2.6 -> -69.2%)
    }
}
