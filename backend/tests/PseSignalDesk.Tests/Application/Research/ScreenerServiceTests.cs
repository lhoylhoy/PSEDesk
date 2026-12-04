using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Research;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Tests.Application.Research;

public sealed class ScreenerServiceTests
{
    [Fact]
    public async Task GetUniverseAsync_returns_empty_payload_when_no_snapshot_exists()
    {
        var repo = new StubScreenerRepository();
        var service = new ScreenerService(repo);

        var result = await service.GetUniverseAsync(null, SignalHorizon.WEEK);

        Assert.Null(result.AsOfDate);
        Assert.Equal("WEEK", result.Horizon);
        Assert.Empty(result.Rows);
        Assert.Empty(result.SectorMedians);
    }

    [Fact]
    public async Task GetUniverseAsync_computes_sector_medians_relative_tags_and_point_in_time_notes()
    {
        var runDate = new DateOnly(2026, 11, 28);
        var repo = new StubScreenerRepository
        {
            Snapshot = new DailyMarketSnapshot
            {
                Id = 1,
                TradeDate = runDate,
                PseiClose = 6_450m,
                PseiSma50 = 6_400m,
                PseiSma200 = 6_500m,
                UsdPhp = 58.2m,
                MarketRegime = MarketRegime.NEUTRAL,
                RegimeNote = "Mixed breadth",
                ForeignFlowSource = "pse-dqr-upload",
                SectorRotationJson = """[{"sector":"Industrial","compositeScore":62.5,"quadrant":"LEADING"}]"""
            },
            SnapshotDates = new List<DateOnly> { runDate, runDate.AddDays(-1) },
            Metrics = new List<StockDailyMetric>
            {
                BuildMetric(runDate, "ICT", "International Container", "Industrial", 430m, 2.5m, 250_000_000m, 6m, 2.2m, 12_000_000m),
                BuildMetric(runDate, "MER", "Manila Electric", "Industrial", 480m, 0.5m, 120_000_000m, 1.5m, 4.4m, 2_000_000m),
                BuildMetric(runDate, "DMC", "DMCI Holdings", "Industrial", 11.2m, -1.0m, 80_000_000m, -2.0m, 8.1m, -1_000_000m),
                BuildMetric(runDate, "BDO", "BDO Unibank", "Financials", 152m, 1.0m, 300_000_000m, 3.0m, 2.5m, 15_000_000m)
            },
            TrailingMetrics = new List<StockDailyMetric>
            {
                BuildMetric(runDate.AddDays(-1), "ICT", "International Container", "Industrial", 420m, 1.0m, 250_000_000m, 5m, 2.2m, 8_000_000m),
                BuildMetric(runDate, "ICT", "International Container", "Industrial", 430m, 2.5m, 250_000_000m, 6m, 2.2m, 12_000_000m)
            },
            Fundamentals = new Dictionary<string, StockFundamentalSnapshot>(StringComparer.OrdinalIgnoreCase)
            {
                ["ICT"] = new StockFundamentalSnapshot { Ticker = "ICT", AsOfDate = runDate, PeRatio = 22.0m, PbRatio = 9.0m, RoePct = 48.0m, ReportingCurrency = "USD" },
                ["MER"] = new StockFundamentalSnapshot { Ticker = "MER", AsOfDate = runDate, PeRatio = 15.0m, PbRatio = 4.0m, RoePct = 24.0m, ReportingCurrency = "PHP" },
                ["DMC"] = new StockFundamentalSnapshot { Ticker = "DMC", AsOfDate = runDate, PeRatio = 8.0m, PbRatio = 1.2m, RoePct = 18.0m, ReportingCurrency = "PHP" },
                ["BDO"] = new StockFundamentalSnapshot { Ticker = "BDO", AsOfDate = runDate, PeRatio = 7.5m, PbRatio = 1.0m, RoePct = 13.0m, ReportingCurrency = "PHP" }
            },
            Insiders = new List<InsiderTransaction>
            {
                new()
                {
                    Ticker = "BDO",
                    EdgeNo = "EDGE-1",
                    RowOrdinal = 0,
                    AnnouncedDate = runDate.AddDays(-5),
                    InsiderName = "Director Uno",
                    InsiderRole = "Director",
                    SecurityType = "Common",
                    Direction = InsiderTransactionDirection.ACQUIRED,
                    Shares = 10_000,
                    PricePerSharePhp = 150m,
                    TotalValuePhp = 1_500_000m,
                    OwnershipForm = "Direct"
                }
            },
            Notes = new List<TickerResearchNote>
            {
                new()
                {
                    Id = 10,
                    Ticker = "ICT",
                    AsOfDate = runDate.AddDays(-2),
                    Category = ResearchNoteCategory.CHANNEL_CHECK,
                    Conviction = ResearchNoteConviction.BULLISH,
                    Title = "MICT crane utilization check",
                    Body = "Throughput running ahead of plan."
                },
                new()
                {
                    Id = 11,
                    Ticker = "ICT",
                    AsOfDate = runDate.AddDays(3), // Future leak test: must be excluded!
                    Category = ResearchNoteCategory.THESIS_MEMO,
                    Conviction = ResearchNoteConviction.BEARISH,
                    Title = "Future dated note",
                    Body = "Should not leak into prior session."
                }
            },
            Run = new SignalRun
            {
                Id = 5,
                RunDate = runDate,
                Horizon = SignalHorizon.WEEK,
                Items = new List<SignalItem>
                {
                    new() { Ticker = "ICT", Rank = 1 }
                }
            }
        };

        var service = new ScreenerService(repo);
        var universe = await service.GetUniverseAsync(null, SignalHorizon.WEEK);

        Assert.Equal(runDate, universe.AsOfDate);
        Assert.Equal("pse-dqr-upload", universe.ForeignFlowSource);
        Assert.Equal(4, universe.Rows.Count);
        Assert.Equal(2, universe.SectorMedians.Count);

        var industrialMed = universe.SectorMedians.Single(s => s.Sector == "Industrial");
        Assert.Equal("LEADING", industrialMed.SectorQuadrant);
        Assert.Equal(15.0m, industrialMed.MedianPeRatio); // median of [8, 15, 22]
        Assert.Equal(4.0m, industrialMed.MedianPbRatio);  // median of [1.2, 4.0, 9.0]
        Assert.Equal(24.0m, industrialMed.MedianRoePct); // median of [18, 24, 48]

        var ict = universe.Rows[0]; // Rank #1 sits first
        Assert.Equal("ICT", ict.Ticker);
        Assert.Equal(1, ict.LatestRank);
        Assert.Equal(46.7m, ict.PeVsSectorMedianPct);
        Assert.Equal("PREMIUM", ict.RelativeValuationTag);
        Assert.Equal(1, ict.ResearchNoteCount); // Future note excluded!
        Assert.Equal("BULLISH", ict.LatestNoteConviction);
        Assert.Equal(2, ict.ForeignConsecutiveDays);
        Assert.Equal(20_000_000m, ict.ForeignNet5dPhp);

        var dmc = universe.Rows.Single(r => r.Ticker == "DMC");
        Assert.Equal(-46.7m, dmc.PeVsSectorMedianPct);
        Assert.Equal("DISCOUNT", dmc.RelativeValuationTag);

        var bdo = universe.Rows.Single(r => r.Ticker == "BDO");
        Assert.Equal("INLINE", bdo.RelativeValuationTag);
        Assert.Equal("NET_BUYING", bdo.InsiderSignal);
        Assert.Equal(1_500_000m, bdo.InsiderNetValue30dPhp);
    }

    private static StockDailyMetric BuildMetric(
        DateOnly date,
        string ticker,
        string company,
        string sector,
        decimal close,
        decimal chgPct,
        decimal turnover,
        decimal rs63,
        decimal divYield,
        decimal netForeign) => new()
        {
            TradeDate = date,
            Ticker = ticker,
            CompanyName = company,
            Sector = sector,
            ClosePrice = close,
            ChangePct = chgPct,
            AvgTurnover20dPhp = turnover,
            MedianTurnover20dPhp = turnover,
            ActiveTradingDays20d = 20,
            RelativeStrength63d = rs63,
            TrailingDividendYieldPct = divYield,
            NetForeignTodayPhp = netForeign,
            RecentDisclosuresJson = "[]"
        };

    private sealed class StubScreenerRepository : ISignalRepository
    {
        public DailyMarketSnapshot? Snapshot { get; init; }
        public IReadOnlyList<DateOnly> SnapshotDates { get; init; } = Array.Empty<DateOnly>();
        public IReadOnlyList<StockDailyMetric> Metrics { get; init; } = Array.Empty<StockDailyMetric>();
        public IReadOnlyList<StockDailyMetric> TrailingMetrics { get; init; } = Array.Empty<StockDailyMetric>();
        public IReadOnlyDictionary<string, StockFundamentalSnapshot> Fundamentals { get; init; } =
            new Dictionary<string, StockFundamentalSnapshot>(StringComparer.OrdinalIgnoreCase);
        public IReadOnlyList<InsiderTransaction> Insiders { get; init; } = Array.Empty<InsiderTransaction>();
        public IReadOnlyList<TickerResearchNote> Notes { get; init; } = Array.Empty<TickerResearchNote>();
        public SignalRun? Run { get; init; }

        public Task<DailyMarketSnapshot?> GetSnapshotAsync(DateOnly tradeDate, CancellationToken cancellationToken = default) =>
            Task.FromResult(Snapshot?.TradeDate == tradeDate ? Snapshot : null);

        public Task<DailyMarketSnapshot?> GetLatestSnapshotAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Snapshot);

        public Task<IReadOnlyList<StockDailyMetric>> GetMetricsAsync(DateOnly tradeDate, CancellationToken cancellationToken = default) =>
            Task.FromResult(Metrics);

        public Task<StockDailyMetric?> GetMetricAsync(DateOnly tradeDate, string ticker, CancellationToken cancellationToken = default) =>
            Task.FromResult<StockDailyMetric?>(null);

        public Task<IReadOnlyList<DateOnly>> GetSnapshotDatesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(SnapshotDates);

        public Task<IReadOnlyList<DateOnly>> GetRunDatesAsync(SignalHorizon horizon, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(Array.Empty<DateOnly>());

        public Task<SignalRun?> GetLatestRunAsync(SignalHorizon horizon, CancellationToken cancellationToken = default) =>
            Task.FromResult(Run);

        public Task<SignalRun?> GetRunAsync(DateOnly runDate, SignalHorizon horizon, CancellationToken cancellationToken = default) =>
            Task.FromResult(Run is not null && Run.RunDate == runDate && Run.Horizon == horizon ? Run : null);

        public Task<SignalRun?> GetPreviousRunAsync(DateOnly beforeDate, SignalHorizon horizon, CancellationToken cancellationToken = default) =>
            Task.FromResult<SignalRun?>(null);

        public Task<IReadOnlyList<SignalRun>> GetRunsForTickerAsync(string ticker, SignalHorizon horizon, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SignalRun>>(Array.Empty<SignalRun>());

        public Task<IReadOnlyList<SignalRun>> GetAllRunsAsync(SignalHorizon? horizon = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SignalRun>>(Array.Empty<SignalRun>());

        public Task<IReadOnlyList<StockDailyMetric>> GetMetricsRangeAsync(DateOnly fromDate, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<StockDailyMetric>>(TrailingMetrics.Where(m => m.TradeDate >= fromDate).ToList());

        public Task UpdateResolvedOutcomesAsync(IReadOnlyList<SignalItem> items, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SaveMarketDataAsync(MarketDataBatch batch, IReadOnlyList<StockDailyMetric> metrics, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SaveSignalRunAsync(SignalRun run, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<IReadOnlyDictionary<string, StockFundamentalSnapshot>> GetLatestFundamentalsAsync(IReadOnlyList<string> tickers, DateOnly asOfDate, CancellationToken cancellationToken = default) =>
            Task.FromResult(Fundamentals);

        public Task<IReadOnlyList<InsiderTransaction>> GetInsiderTransactionsAsync(IReadOnlyList<string> tickers, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default) =>
            Task.FromResult(Insiders);

        public Task<IReadOnlyList<TickerResearchNote>> GetResearchNotesForTickersAsync(IReadOnlyList<string> tickers, DateOnly asOfDate, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TickerResearchNote>>(
                Notes.Where(n => tickers.Contains(n.Ticker, StringComparer.OrdinalIgnoreCase) && n.AsOfDate <= asOfDate).ToList());
    }
}
