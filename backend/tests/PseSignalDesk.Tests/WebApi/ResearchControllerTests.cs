using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.WebApi.Controllers;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Portfolio;
using PseSignalDesk.Application.Research;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Tests.WebApi;

/// <summary>
/// audit A-14. An unpriceable symbol used to cost an hourly Upstream permit and a full upstream
/// timeout before answering <c>503</c>. The route now refuses a symbol that cannot be a PSE ticker
/// before it touches the feed, while still serving a well-formed name the tracked catalog does not
/// carry — that is the documented "research any PSE name" contract.
/// </summary>
public sealed class ResearchControllerTests
{
    [Theory]
    [InlineData("NOTAREALTICKER")]              // the audit's own example: 13 characters
    [InlineData("INTERNATIONAL CONTAINER")]     // a pasted company name
    [InlineData("1234567")]                     // no letter at all
    [InlineData("IC@T")]                        // punctuation the exchange does not use
    [InlineData("../etc/passwd")]               // a path, not a symbol
    public async Task GetResearch_refuses_a_symbol_that_cannot_be_a_pse_ticker_without_calling_the_feed(
        string symbol)
    {
        var provider = new CountingMarketDataProvider();
        var controller = CreateController(provider);

        var result = await controller.GetResearch(symbol);

        var problem = Assert.IsType<ProblemDetails>(
            Assert.IsType<BadRequestObjectResult>(result.Result).Value);

        Assert.Equal(StatusCodes.Status400BadRequest, problem.Status);
        Assert.Contains("not a PSE ticker symbol", problem.Detail, StringComparison.Ordinal);
        Assert.Contains("/api/research/catalog", problem.Detail, StringComparison.Ordinal);
        Assert.Equal(0, provider.SingleStockFetches);
    }

    [Theory]
    [InlineData("FOO")]     // well formed, not tracked: research is allowed to try
    [InlineData("ict.ps")]  // the Yahoo suffix is stripped, not refused
    public async Task GetResearch_still_sends_a_well_formed_untracked_symbol_to_the_feed(string symbol)
    {
        var provider = new CountingMarketDataProvider();
        var controller = CreateController(provider);

        var result = await controller.GetResearch(symbol);

        // No history upstream is the documented 503, not a 400: the shape gate must not narrow the
        // "any PSE name" contract.
        var problem = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, problem.StatusCode);
        Assert.Equal(1, provider.SingleStockFetches);
    }

    private static ResearchController CreateController(IMarketDataProvider provider)
    {
        var repository = new StubSignalRepository();

        var research = new TickerResearchService(
            provider,
            repository,
            new QuantitativeFilterService(),
            new ProbabilisticEdgeService(),
            new PortfolioService(new FakePortfolioRepository(), repository));

        return new ResearchController(research, repository, new ScreenerService(repository));
    }

    /// <summary>Counts the fan-out and answers "no such series", which is what a typo looks like upstream.</summary>
    private sealed class CountingMarketDataProvider : IMarketDataProvider
    {
        public int SingleStockFetches { get; private set; }

        public Task<MarketDataBatch> FetchAsync(
            DateOnly tradeDate,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Research never asks for a full batch.");

        public Task<StockMarketData?> FetchSingleStockAsync(
            string symbol,
            DateOnly tradeDate,
            CancellationToken cancellationToken = default)
        {
            SingleStockFetches++;
            return Task.FromResult<StockMarketData?>(null);
        }
    }

    /// <summary>Only the two reads research performs are implemented, so a new call is caught loudly.</summary>
    private sealed class StubSignalRepository : ISignalRepository
    {
        public Task<DailyMarketSnapshot?> GetSnapshotAsync(
            DateOnly tradeDate,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<DailyMarketSnapshot?>(null);

        public Task<DailyMarketSnapshot?> GetLatestSnapshotAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<DailyMarketSnapshot?>(null);

        public Task<IReadOnlyList<StockDailyMetric>> GetMetricsAsync(
            DateOnly tradeDate,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<StockDailyMetric>>(Array.Empty<StockDailyMetric>());

        public Task<StockDailyMetric?> GetMetricAsync(
            DateOnly tradeDate,
            string ticker,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<StockDailyMetric?>(null);

        public Task<IReadOnlyList<DateOnly>> GetSnapshotDatesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(Array.Empty<DateOnly>());

        public Task<IReadOnlyList<DateOnly>> GetRunDatesAsync(
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(Array.Empty<DateOnly>());

        public Task<SignalRun?> GetLatestRunAsync(
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<SignalRun?>(null);

        public Task<SignalRun?> GetRunAsync(
            DateOnly runDate,
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<SignalRun?>(null);

        public Task<SignalRun?> GetPreviousRunAsync(
            DateOnly beforeDate,
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<SignalRun?>(null);

        public Task<IReadOnlyList<SignalRun>> GetRunsForTickerAsync(
            string ticker,
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SignalRun>>(Array.Empty<SignalRun>());

        public Task<IReadOnlyList<SignalRun>> GetAllRunsAsync(
            SignalHorizon? horizon = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SignalRun>>(Array.Empty<SignalRun>());

        public Task<IReadOnlyList<StockDailyMetric>> GetMetricsRangeAsync(
            DateOnly fromDate,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<StockDailyMetric>>(Array.Empty<StockDailyMetric>());

        public Task UpdateResolvedOutcomesAsync(
            IReadOnlyList<SignalItem> items,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SaveMarketDataAsync(
            MarketDataBatch batch,
            IReadOnlyList<StockDailyMetric> metrics,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SaveSignalRunAsync(SignalRun run, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    /// <summary>The account defaults the API creates on first read, so a ticket can be sized at all.</summary>
    private sealed class FakePortfolioRepository : IPortfolioRepository
    {
        public PortfolioAccount Account { get; } = new()
        {
            Id = 1,
            StartingCapitalPhp = 1_000_000m,
            CashBalancePhp = 1_000_000m,
            MaxRiskPerTradePct = 1m,
            SmallSizeRiskMultiplier = 0.5m,
            MaxPositionPct = 20m,
            MaxPortfolioHeatPct = 6m
        };

        public Task<PortfolioAccount> GetOrCreateAccountAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Account);

        public Task<PortfolioAccount> UpdateAccountAsync(
            PortfolioAccount account,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Account);

        public Task<IReadOnlyList<PortfolioTrade>> GetOpenTradesAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PortfolioTrade>>(Array.Empty<PortfolioTrade>());

        public Task<IReadOnlyList<PortfolioTrade>> GetClosedTradesAsync(
            int take = 100,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PortfolioTrade>>(Array.Empty<PortfolioTrade>());

        public Task<PortfolioTrade?> GetTradeAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult<PortfolioTrade?>(null);

        public Task<PortfolioTrade> AddTradeAsync(
            PortfolioTrade trade,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(trade);

        public Task<PortfolioTrade> UpdateTradeAsync(
            PortfolioTrade trade,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(trade);
    }
}
