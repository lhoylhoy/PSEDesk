using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Application.Research;

/// <summary>
/// Tier 2 interactive Valuation &amp; Factor Comps Screener builder. Joins one stored
/// session's technical cross-section with PSE Edge fundamentals, Form 13-1 insider activity,
/// DQR 5D/20D foreign-flow streaks, and point-in-time Ticker Research Vault notes.
/// </summary>
public sealed class ScreenerService
{
    private readonly ISignalRepository _signals;

    public ScreenerService(ISignalRepository signals)
    {
        _signals = signals;
    }

    public async Task<ScreenerUniverseResponseDto> GetUniverseAsync(
        DateOnly? requestedDate,
        SignalHorizon horizon,
        CancellationToken cancellationToken = default)
    {
        var availableDates = (await _signals.GetSnapshotDatesAsync(cancellationToken))
            .OrderByDescending(d => d)
            .Take(30)
            .Select(d => d.ToString("yyyy-MM-dd"))
            .ToList();

        var snapshot = requestedDate is DateOnly explicitDate
            ? await _signals.GetSnapshotAsync(explicitDate, cancellationToken)
            : await _signals.GetLatestSnapshotAsync(cancellationToken);

        if (snapshot is null)
        {
            return new ScreenerUniverseResponseDto(
                AsOfDate: null,
                Horizon: horizon.ToString(),
                ForeignFlowSource: null,
                AvailableDates: availableDates,
                Sectors: Array.Empty<string>(),
                SectorMedians: Array.Empty<SectorMedianCompsDto>(),
                Rows: Array.Empty<ScreenerStockRowDto>());
        }

        var asOfDate = snapshot.TradeDate;
        var metrics = await _signals.GetMetricsAsync(asOfDate, cancellationToken);

        if (metrics.Count == 0)
        {
            return new ScreenerUniverseResponseDto(
                AsOfDate: asOfDate,
                Horizon: horizon.ToString(),
                ForeignFlowSource: snapshot.ForeignFlowSource,
                AvailableDates: availableDates,
                Sectors: Array.Empty<string>(),
                SectorMedians: Array.Empty<SectorMedianCompsDto>(),
                Rows: Array.Empty<ScreenerStockRowDto>());
        }

        var tickers = metrics.Select(m => m.Ticker).ToList();

        var trailingMetricsTask = _signals.GetMetricsRangeAsync(asOfDate.AddDays(-45), cancellationToken);
        var fundamentalsTask = _signals.GetLatestFundamentalsAsync(tickers, asOfDate, cancellationToken);
        var insidersTask = _signals.GetInsiderTransactionsAsync(tickers, asOfDate.AddDays(-90), asOfDate, cancellationToken);
        var notesTask = _signals.GetResearchNotesForTickersAsync(tickers, asOfDate, cancellationToken);
        var runTask = _signals.GetRunAsync(asOfDate, horizon, cancellationToken);

        await Task.WhenAll(trailingMetricsTask, fundamentalsTask, insidersTask, notesTask, runTask);

        var trailingMetrics = await trailingMetricsTask;
        var fundamentalsMap = await fundamentalsTask;
        var insiderMap = FundamentalValuationCalculator.SummarizeInsidersByTicker(await insidersTask, asOfDate);
        var notesMap = FundamentalValuationCalculator.SummarizeResearchNotesByTicker(await notesTask, asOfDate);
        var foreignStreaks = FundamentalValuationCalculator.ComputeForeignFlowStreaksByTicker(trailingMetrics, asOfDate);
        var run = await runTask;

        var rankByTicker = run?.Items
            .GroupBy(i => i.Ticker, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Min(i => i.Rank), StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        var sectorRotation = MarketDataMapper.DeserializeSectorRotation(snapshot.SectorRotationJson);
        var dtoFundamentalsMap = fundamentalsMap.ToDictionary(
            kvp => kvp.Key,
            kvp => FundamentalValuationCalculator.ToDto(kvp.Value),
            StringComparer.OrdinalIgnoreCase);

        var sectorMedians = metrics
            .GroupBy(m => m.Sector, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => BuildSectorMedian(group.Key, group.ToList(), dtoFundamentalsMap, sectorRotation))
            .ToList();

        var sectorMedianLookup = sectorMedians.ToDictionary(s => s.Sector, StringComparer.OrdinalIgnoreCase);
        var sectors = sectorMedians.Select(s => s.Sector).ToList();

        var rows = metrics
            .Select(metric =>
            {
                dtoFundamentalsMap.TryGetValue(metric.Ticker, out var f);
                insiderMap.TryGetValue(metric.Ticker, out var ins);
                foreignStreaks.TryGetValue(metric.Ticker, out var streak);
                notesMap.TryGetValue(metric.Ticker, out var noteSummary);
                sectorMedianLookup.TryGetValue(metric.Sector, out var sectorMed);

                var peDeltaPct = FundamentalValuationCalculator.ComputeRelativeDeltaPct(f?.PeRatio, sectorMed?.MedianPeRatio);
                var pbDeltaPct = FundamentalValuationCalculator.ComputeRelativeDeltaPct(f?.PbRatio, sectorMed?.MedianPbRatio);
                var relTag = FundamentalValuationCalculator.ResolveRelativeValuationTag(peDeltaPct, pbDeltaPct);

                var disclosures = MarketDataMapper.DeserializeDisclosures(metric.RecentDisclosuresJson);
                var trapFlags = PseDisclosureClassifier.DetectTrapFlags(disclosures)
                    .Select(flag => flag.ToString())
                    .ToList();

                var passesLiquidity = QuantitativeFilterService.MeetsLiquidityFloor(
                    metric.AvgTurnover20dPhp,
                    metric.MedianTurnover20dPhp,
                    metric.ActiveTradingDays20d);

                int? latestRank = rankByTicker.TryGetValue(metric.Ticker, out var r) ? r : null;
                var latestNoteConviction = noteSummary is { RecentNotes.Count: > 0 }
                    ? noteSummary.RecentNotes[0].Conviction
                    : null;

                return new ScreenerStockRowDto(
                    Ticker: metric.Ticker,
                    CompanyName: metric.CompanyName,
                    Sector: metric.Sector,
                    SectorQuadrant: sectorMed?.SectorQuadrant,
                    ClosePrice: metric.ClosePrice,
                    ChangePct: metric.ChangePct,
                    AvgTurnover20dPhp: metric.AvgTurnover20dPhp,
                    PassesLiquidityFloor: passesLiquidity,
                    LatestRank: latestRank,
                    PeRatio: f?.PeRatio,
                    PbRatio: f?.PbRatio,
                    PeVsSectorMedianPct: peDeltaPct,
                    PbVsSectorMedianPct: pbDeltaPct,
                    RelativeValuationTag: relTag,
                    RoePct: f?.RoePct,
                    NetMarginPct: f?.NetMarginPct,
                    RevenueGrowthYoYPct: f?.RevenueGrowthYoYPct,
                    NetIncomeGrowthYoYPct: f?.NetIncomeGrowthYoYPct,
                    LiabilitiesToEquity: f?.LiabilitiesToEquity,
                    MarketCapPhp: f?.MarketCapPhp,
                    FreeFloatPct: f?.FreeFloatPct,
                    TrailingDividendYieldPct: metric.TrailingDividendYieldPct,
                    ReportingCurrency: f?.ReportingCurrency,
                    RelativeStrength63d: metric.RelativeStrength63d,
                    WeinsteinStage: metric.WeinsteinStage,
                    Rsi14: metric.Rsi14,
                    VolatilityContractionRatio: metric.VolatilityContractionRatio,
                    ChaikinMoneyFlow20d: metric.ChaikinMoneyFlow20d,
                    UpDownVolumeRatio20d: metric.UpDownVolumeRatio20d,
                    Beta252d: metric.Beta252d,
                    MaxDrawdown252dPct: metric.MaxDrawdown252dPct,
                    InsiderNetValue30dPhp: ins?.NetBuyPhp30d,
                    InsiderNetValue90dPhp: ins?.NetBuyPhp90d,
                    InsiderSignal: ins?.Signal ?? "NONE",
                    ForeignNet5dPhp: streak?.Cumulative5dPhp,
                    ForeignNet20dPhp: streak?.Cumulative20dPhp,
                    ForeignConsecutiveDays: streak?.ConsecutiveDays,
                    ResearchNoteCount: noteSummary?.TotalNotes ?? 0,
                    LatestNoteConviction: latestNoteConviction,
                    TrapFlags: trapFlags);
            })
            .OrderBy(r => r.LatestRank ?? int.MaxValue)
            .ThenByDescending(r => r.AvgTurnover20dPhp)
            .ThenBy(r => r.Ticker, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new ScreenerUniverseResponseDto(
            AsOfDate: asOfDate,
            Horizon: horizon.ToString(),
            ForeignFlowSource: snapshot.ForeignFlowSource,
            AvailableDates: availableDates,
            Sectors: sectors,
            SectorMedians: sectorMedians,
            Rows: rows);
    }

    private static SectorMedianCompsDto BuildSectorMedian(
        string sector,
        IReadOnlyList<StockDailyMetric> sectorMetrics,
        IReadOnlyDictionary<string, StockFundamentalsDto> fundamentalsByTicker,
        IReadOnlyList<SectorRotationDto> sectorRotation)
    {
        var quadrant = SectorRotationService.QuadrantFor(sectorRotation, sector);

        var peValues = new List<decimal>();
        var pbValues = new List<decimal>();
        var roeValues = new List<decimal>();
        var divValues = new List<decimal>();
        var rsValues = new List<decimal>();
        var turnoverValues = new List<decimal>();

        foreach (var metric in sectorMetrics)
        {
            turnoverValues.Add(metric.AvgTurnover20dPhp);

            if (metric.TrailingDividendYieldPct is decimal divYield)
            {
                divValues.Add(divYield);
            }

            if (metric.RelativeStrength63d is decimal rs63d)
            {
                rsValues.Add(rs63d);
            }

            if (fundamentalsByTicker.TryGetValue(metric.Ticker, out var f))
            {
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
        }

        return new SectorMedianCompsDto(
            Sector: sector,
            StockCount: sectorMetrics.Count,
            SectorQuadrant: quadrant,
            MedianPeRatio: FundamentalValuationCalculator.ComputeMedian(peValues),
            MedianPbRatio: FundamentalValuationCalculator.ComputeMedian(pbValues),
            MedianRoePct: FundamentalValuationCalculator.ComputeMedian(roeValues),
            MedianDividendYieldPct: FundamentalValuationCalculator.ComputeMedian(divValues),
            MedianRs63dPct: FundamentalValuationCalculator.ComputeMedian(rsValues),
            MedianAvgTurnover20dPhp: FundamentalValuationCalculator.ComputeMedian(turnoverValues));
    }
}
