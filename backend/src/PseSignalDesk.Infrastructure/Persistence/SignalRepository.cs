using Microsoft.EntityFrameworkCore;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Research;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Infrastructure.Persistence;

/// <summary>
/// EF Core implementation of the signal repository. Reads are no-tracking; writes
/// use short transactions so a run's items and drops persist atomically.
/// </summary>
public sealed class SignalRepository : ISignalRepository
{
    private readonly PseSignalDbContext _db;

    public SignalRepository(PseSignalDbContext db)
    {
        _db = db;
    }

    public Task<DailyMarketSnapshot?> GetSnapshotAsync(
        DateOnly tradeDate,
        CancellationToken cancellationToken = default) =>
        _db.DailyMarketSnapshots
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TradeDate == tradeDate, cancellationToken);

    public Task<DailyMarketSnapshot?> GetLatestSnapshotAsync(CancellationToken cancellationToken = default) =>
        _db.DailyMarketSnapshots
            .AsNoTracking()
            .OrderByDescending(s => s.TradeDate)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Every stored session, oldest first. Market-direction grading needs the whole ordered tape:
    /// a call can only be graded against the session that followed it.
    /// </summary>
    public async Task<IReadOnlyList<DailyMarketSnapshot>> GetAllSnapshotsAsync(
        CancellationToken cancellationToken = default) =>
        await _db.DailyMarketSnapshots
            .AsNoTracking()
            .OrderBy(s => s.TradeDate)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Appends one completed LLM-versus-Quant benchmark. A benchmark is evidence, not a setting, so
    /// the row is inserted rather than replacing an earlier answer — the history is the point.
    /// </summary>
    public async Task SavePromptEvalRunAsync(
        PromptEvalRun run,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);

        run.Id = 0;
        _db.PromptEvalRuns.Add(run);
        await _db.SaveChangesAsync(cancellationToken);
        _db.ChangeTracker.Clear();
    }

    /// <summary>
    /// Persisted benchmark history for one book, newest first. The limit is clamped to a positive
    /// value so a caller cannot accidentally stream the whole table, and it is applied after the
    /// ordering so the newest run is always the one the readiness gate reads.
    /// </summary>
    public async Task<IReadOnlyList<PromptEvalRun>> GetPromptEvalRunsAsync(
        SignalHorizon horizon,
        int limit = 10,
        CancellationToken cancellationToken = default)
    {
        var take = Math.Clamp(limit, 1, 200);

        return await _db.PromptEvalRuns
            .AsNoTracking()
            .Where(run => run.Horizon == horizon)
            .OrderByDescending(run => run.EvaluatedAtUtc)
            .ThenByDescending(run => run.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<StockDailyMetric>> GetMetricsAsync(
        DateOnly tradeDate,
        CancellationToken cancellationToken = default) =>
        await _db.StockDailyMetrics
            .AsNoTracking()
            .Where(m => m.TradeDate == tradeDate)
            .OrderByDescending(m => m.QuantPreScore)
            .ThenByDescending(m => m.AvgTurnover20dPhp)
            .ThenBy(m => m.Ticker)
            .ToListAsync(cancellationToken);

    public Task<StockDailyMetric?> GetMetricAsync(
        DateOnly tradeDate,
        string ticker,
        CancellationToken cancellationToken = default) =>
        _db.StockDailyMetrics
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.TradeDate == tradeDate && m.Ticker == ticker, cancellationToken);

    public async Task<IReadOnlyList<DateOnly>> GetSnapshotDatesAsync(
        CancellationToken cancellationToken = default) =>
        await _db.DailyMarketSnapshots
            .AsNoTracking()
            .Select(s => s.TradeDate)
            .OrderBy(d => d)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DateOnly>> GetRunDatesAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken = default) =>
        await _db.SignalRuns
            .AsNoTracking()
            .Where(r => r.Horizon == horizon)
            .Select(r => r.RunDate)
            .Distinct()
            .OrderBy(d => d)
            .ToListAsync(cancellationToken);

    public Task<SignalRun?> GetLatestRunAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken = default) =>
        _db.SignalRuns
            .AsNoTracking()
            .Include(r => r.Items)
            .Include(r => r.Drops)
            .Where(r => r.Horizon == horizon)
            .OrderByDescending(r => r.RunDate)
            .ThenByDescending(r => r.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<SignalRun?> GetRunAsync(
        DateOnly runDate,
        SignalHorizon horizon,
        CancellationToken cancellationToken = default) =>
        _db.SignalRuns
            .AsNoTracking()
            .Include(r => r.Items)
            .Include(r => r.Drops)
            .Where(r => r.RunDate == runDate && r.Horizon == horizon)
            .OrderByDescending(r => r.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<SignalRun?> GetPreviousRunAsync(
        DateOnly beforeDate,
        SignalHorizon horizon,
        CancellationToken cancellationToken = default) =>
        _db.SignalRuns
            .AsNoTracking()
            .Include(r => r.Items)
            .Include(r => r.Drops)
            .Where(r => r.Horizon == horizon && r.RunDate < beforeDate)
            .OrderByDescending(r => r.RunDate)
            .ThenByDescending(r => r.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<SignalRun>> GetRunsForTickerAsync(
        string ticker,
        SignalHorizon horizon,
        CancellationToken cancellationToken = default) =>
        await _db.SignalRuns
            .AsNoTracking()
            .Include(r => r.Items)
            .Where(r => r.Horizon == horizon && r.Items.Any(i => i.Ticker == ticker))
            .OrderBy(r => r.RunDate)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SignalRun>> GetAllRunsAsync(
        SignalHorizon? horizon = null,
        CancellationToken cancellationToken = default)
    {
        var query = _db.SignalRuns
            .AsNoTracking()
            .Include(r => r.Items)
            .Include(r => r.Funnel)
            .AsQueryable();

        if (horizon is SignalHorizon requested)
        {
            query = query.Where(r => r.Horizon == requested);
        }

        return await query
            .OrderBy(r => r.RunDate)
            .ThenBy(r => r.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<StockDailyMetric>> GetMetricsRangeAsync(
        DateOnly fromDate,
        CancellationToken cancellationToken = default) =>
        await _db.StockDailyMetrics
            .AsNoTracking()
            .Where(m => m.TradeDate >= fromDate)
            .OrderBy(m => m.TradeDate)
            .ThenBy(m => m.Ticker)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Copies the graded outcome fields onto the stored rows. Only the outcome ledger is
    /// touched, so re-grading can never rewrite a thesis or a price level.
    /// </summary>
    public async Task UpdateResolvedOutcomesAsync(
        IReadOnlyList<SignalItem> items,
        CancellationToken cancellationToken = default)
    {
        if (items.Count == 0)
        {
            return;
        }

        var ids = items.Select(item => item.Id).Distinct().ToList();
        var stored = await _db.SignalItems
            .Where(item => ids.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellationToken);

        foreach (var item in items)
        {
            if (!stored.TryGetValue(item.Id, out var entity))
            {
                continue;
            }

            entity.OutcomeStatus = item.OutcomeStatus;
            entity.OutcomeDate = item.OutcomeDate;
            entity.OutcomeExitPrice = item.OutcomeExitPrice;
            entity.RealizedNetR = item.RealizedNetR;
            entity.BarsHeld = item.BarsHeld;
            // The diagnosis is written by the resolver on the same pass, so it travels with the grade.
            entity.OutcomeCause = item.OutcomeCause;
        }

        await _db.SaveChangesAsync(cancellationToken);
        _db.ChangeTracker.Clear();
    }

    /// <summary>
    /// Copies the graded outcome fields of the funnel's reference plans onto the stored rows. Only the
    /// outcome ledger is touched, exactly as <see cref="UpdateResolvedOutcomesAsync"/> does for picks:
    /// every field is named explicitly so a later column can never be silently dropped by a shared
    /// copy helper.
    /// </summary>
    public async Task UpdateResolvedFunnelAsync(
        IReadOnlyList<SignalFunnelEntry> entries,
        CancellationToken cancellationToken = default)
    {
        if (entries.Count == 0)
        {
            return;
        }

        var ids = entries.Select(entry => entry.Id).Distinct().ToList();
        var stored = await _db.SignalFunnelEntries
            .Where(entry => ids.Contains(entry.Id))
            .ToDictionaryAsync(entry => entry.Id, cancellationToken);

        foreach (var entry in entries)
        {
            if (!stored.TryGetValue(entry.Id, out var entity))
            {
                continue;
            }

            entity.OutcomeStatus = entry.OutcomeStatus;
            entity.OutcomeDate = entry.OutcomeDate;
            entity.OutcomeExitPrice = entry.OutcomeExitPrice;
            entity.RealizedNetR = entry.RealizedNetR;
            entity.BarsHeld = entry.BarsHeld;
            entity.OutcomeCause = entry.OutcomeCause;
        }

        await _db.SaveChangesAsync(cancellationToken);
        _db.ChangeTracker.Clear();
    }

    public async Task SaveMarketDataAsync(
        MarketDataBatch batch,
        IReadOnlyList<StockDailyMetric> metrics,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var snapshot = await _db.DailyMarketSnapshots
            .FirstOrDefaultAsync(s => s.TradeDate == batch.TradeDate, cancellationToken);

        if (snapshot is null)
        {
            _db.DailyMarketSnapshots.Add(MarketDataMapper.ToSnapshot(batch));
        }
        else
        {
            snapshot.PseiClose = batch.PseiClose;
            snapshot.PseiSma50 = batch.PseiSma50;
            snapshot.PseiSma200 = batch.PseiSma200;
            snapshot.NetForeignFlowPhp = batch.NetForeignFlowPhp;
            snapshot.UsdPhp = batch.UsdPhp;
            snapshot.MarketRegime = batch.MarketRegime;
            snapshot.RegimeNote = batch.RegimeNote;
            snapshot.BreadthAboveSma50Pct = batch.Breadth?.AboveSma50Pct ?? snapshot.BreadthAboveSma50Pct;
            snapshot.BreadthAboveSma200Pct = batch.Breadth?.AboveSma200Pct ?? snapshot.BreadthAboveSma200Pct;
            snapshot.Stage2Count = batch.Breadth?.Stage2Count ?? snapshot.Stage2Count;
            snapshot.EvaluatedStockCount = batch.Breadth?.EvaluatedStockCount ?? snapshot.EvaluatedStockCount;

            // A re-save (for example the daily quotation-report import) must not wipe dials it
            // does not own, so every optional field only overwrites when it actually has a value.
            snapshot.UsdPhpSma50 = batch.UsdPhpSma50 ?? snapshot.UsdPhpSma50;
            snapshot.UsdPhpChange20dPct = batch.UsdPhpChange20dPct ?? snapshot.UsdPhpChange20dPct;
            snapshot.PseiRealizedVol20dPct = batch.PseiRealizedVol20dPct ?? snapshot.PseiRealizedVol20dPct;
            snapshot.SectorRotationJson = batch.SectorRotation is { Count: > 0 }
                ? MarketDataMapper.SerializeSectorRotation(batch.SectorRotation)
                : snapshot.SectorRotationJson;
            snapshot.Us10YClosePct = batch.Us10YClosePct ?? snapshot.Us10YClosePct;
            snapshot.Us10YChange20dBps = batch.Us10YChange20dBps ?? snapshot.Us10YChange20dBps;
            snapshot.BrentUsd = batch.BrentUsd ?? snapshot.BrentUsd;
            snapshot.BrentChange20dPct = batch.BrentChange20dPct ?? snapshot.BrentChange20dPct;
            snapshot.EpheCloseUsd = batch.EpheCloseUsd ?? snapshot.EpheCloseUsd;
            snapshot.EpheChange20dPct = batch.EpheChange20dPct ?? snapshot.EpheChange20dPct;
            snapshot.ForeignFlowSource = batch.ForeignFlowSource ?? snapshot.ForeignFlowSource;
            snapshot.IndexVsSma50Pct = batch.IndexVsSma50Pct ?? snapshot.IndexVsSma50Pct;
            snapshot.IndexVsSma200Pct = batch.IndexVsSma200Pct ?? snapshot.IndexVsSma200Pct;
            snapshot.IndexSma50VsSma200Pct = batch.IndexSma50VsSma200Pct ?? snapshot.IndexSma50VsSma200Pct;
            snapshot.IndexReturn1dPct = batch.IndexReturn1dPct ?? snapshot.IndexReturn1dPct;
            snapshot.DxyClose = batch.DxyClose ?? snapshot.DxyClose;
            snapshot.DxyChange20dPct = batch.DxyChange20dPct ?? snapshot.DxyChange20dPct;
            snapshot.VixClose = batch.VixClose ?? snapshot.VixClose;
            snapshot.VixChange20dPct = batch.VixChange20dPct ?? snapshot.VixChange20dPct;
            snapshot.Us3MYieldPct = batch.Us3MYieldPct ?? snapshot.Us3MYieldPct;
            snapshot.Us10Y3MSpreadBps = batch.Us10Y3MSpreadBps ?? snapshot.Us10Y3MSpreadBps;
            snapshot.EmbCloseUsd = batch.EmbCloseUsd ?? snapshot.EmbCloseUsd;
            snapshot.EmbChange20dPct = batch.EmbChange20dPct ?? snapshot.EmbChange20dPct;
            snapshot.GoldUsd = batch.GoldUsd ?? snapshot.GoldUsd;
            snapshot.GoldChange20dPct = batch.GoldChange20dPct ?? snapshot.GoldChange20dPct;
            snapshot.CopperUsd = batch.CopperUsd ?? snapshot.CopperUsd;
            snapshot.CopperChange20dPct = batch.CopperChange20dPct ?? snapshot.CopperChange20dPct;
        }

        var existingMetrics = await _db.StockDailyMetrics
            .Where(m => m.TradeDate == batch.TradeDate)
            .ToListAsync(cancellationToken);

        if (existingMetrics.Count > 0)
        {
            _db.StockDailyMetrics.RemoveRange(existingMetrics);
        }

        foreach (var metric in metrics)
        {
            metric.Id = 0;
        }

        _db.StockDailyMetrics.AddRange(metrics);

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        _db.ChangeTracker.Clear();
    }

    public async Task SaveSignalRunAsync(SignalRun run, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        // One run per (date, horizon): a manual re-run replaces the previous list so
        // drift history never double-counts a trading day.
        var existingRuns = await _db.SignalRuns
            .Where(r => r.RunDate == run.RunDate && r.Horizon == run.Horizon)
            .ToListAsync(cancellationToken);

        if (existingRuns.Count > 0)
        {
            _db.SignalRuns.RemoveRange(existingRuns);
        }

        run.Id = 0;
        foreach (var item in run.Items)
        {
            item.Id = 0;
            item.SignalRunId = 0;
        }

        foreach (var drop in run.Drops)
        {
            drop.Id = 0;
            drop.SignalRunId = 0;
        }

        // The funnel is deleted with the run it belongs to, but a re-used in-memory entity keeps its
        // identity: without the reset the second save of the same (date, horizon) collides with the
        // unique (SignalRunId, Ticker) index instead of replacing its own screen.
        foreach (var funnelEntry in run.Funnel)
        {
            funnelEntry.Id = 0;
            funnelEntry.SignalRunId = 0;
        }

        _db.SignalRuns.Add(run);

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        _db.ChangeTracker.Clear();
    }

    public Task<TrainedHorizonModel?> GetTrainedModelAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken = default) =>
        _db.TrainedHorizonModels
            .AsNoTracking()
            .OrderByDescending(model => model.TrainedAtUtc)
            .FirstOrDefaultAsync(model => model.Horizon == horizon, cancellationToken);

    public async Task<IReadOnlyList<TrainedHorizonModel>> GetTrainedModelsAsync(
        CancellationToken cancellationToken = default)
    {
        var models = await _db.TrainedHorizonModels
            .AsNoTracking()
            .OrderByDescending(model => model.TrainedAtUtc)
            .ToListAsync(cancellationToken);

        // One row per horizon is the storage invariant, but a manual database edit could
        // break it; the newest row wins so a stale duplicate can never price a pick.
        return models
            .GroupBy(model => model.Horizon)
            .Select(group => group.First())
            .OrderBy(model => model.Horizon)
            .ToList();
    }

    /// <summary>
    /// Upserts the horizon's model in place. A retrain replaces the weights, the stats and
    /// the validation telemetry together, so the stored row can never mix two fits.
    /// </summary>
    public async Task SaveTrainedModelAsync(
        TrainedHorizonModel model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);

        var stored = await _db.TrainedHorizonModels
            .FirstOrDefaultAsync(existing => existing.Horizon == model.Horizon, cancellationToken);

        if (stored is null)
        {
            model.Id = 0;
            _db.TrainedHorizonModels.Add(model);
        }
        else
        {
            stored.TrainedAtUtc = model.TrainedAtUtc;
            stored.TrainStartDate = model.TrainStartDate;
            stored.TrainEndDate = model.TrainEndDate;
            stored.ValidationStartDate = model.ValidationStartDate;
            stored.ValidationEndDate = model.ValidationEndDate;
            stored.TrainSampleCount = model.TrainSampleCount;
            stored.ValidationSampleCount = model.ValidationSampleCount;
            stored.EmbargoBars = model.EmbargoBars;
            stored.BaselineBrierScore = model.BaselineBrierScore;
            stored.TrainedBrierScore = model.TrainedBrierScore;
            stored.BaselineLogLoss = model.BaselineLogLoss;
            stored.TrainedLogLoss = model.TrainedLogLoss;
            stored.ValidationWinRate = model.ValidationWinRate;
            stored.ValidationExpectancyR = model.ValidationExpectancyR;
            stored.ValidationProfitFactor = model.ValidationProfitFactor;
            stored.OptimalKellyFractionMultiplier = model.OptimalKellyFractionMultiplier;
            stored.Intercept = model.Intercept;
            stored.WeightsJson = model.WeightsJson;
            stored.FeatureStatsJson = model.FeatureStatsJson;
            stored.IsActive = model.IsActive;
            stored.LiveDrift = model.LiveDrift;
            stored.LiveDriftGradedPicks = model.LiveDriftGradedPicks;
            stored.ExpectedCalibrationError = model.ExpectedCalibrationError;
            stored.PolicyExpectancyR = model.PolicyExpectancyR;
            stored.ValidationFoldCount = model.ValidationFoldCount;
            stored.ConditionalAvgWinR = model.ConditionalAvgWinR;
            stored.ConditionalAvgLossR = model.ConditionalAvgLossR;
            stored.ExpectedRWeightsJson = model.ExpectedRWeightsJson;
        }

        await _db.SaveChangesAsync(cancellationToken);
        _db.ChangeTracker.Clear();
    }

    public async Task<IReadOnlyDictionary<string, StockFundamentalSnapshot>> GetLatestFundamentalsAsync(
        IReadOnlyList<string> tickers,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default)
    {
        var symbols = tickers
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (symbols.Count == 0)
        {
            return new Dictionary<string, StockFundamentalSnapshot>(StringComparer.OrdinalIgnoreCase);
        }

        var rows = await _db.StockFundamentalSnapshots
            .AsNoTracking()
            .Where(f => symbols.Contains(f.Ticker) && f.AsOfDate <= asOfDate)
            .OrderByDescending(f => f.AsOfDate)
            .ThenByDescending(f => f.FetchedAtUtc)
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(f => f.Ticker, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }

    public async Task SaveFundamentalsAsync(
        IReadOnlyList<StockFundamentalSnapshot> snapshots,
        CancellationToken cancellationToken = default)
    {
        if (snapshots.Count == 0)
        {
            return;
        }

        var tickers = snapshots.Select(s => s.Ticker.Trim().ToUpperInvariant()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var dates = snapshots.Select(s => s.AsOfDate).Distinct().ToList();

        var existing = await _db.StockFundamentalSnapshots
            .Where(s => tickers.Contains(s.Ticker) && dates.Contains(s.AsOfDate))
            .ToListAsync(cancellationToken);

        var map = existing.ToDictionary(
            s => (s.Ticker.ToUpperInvariant(), s.AsOfDate));

        foreach (var snap in snapshots)
        {
            var ticker = snap.Ticker.Trim().ToUpperInvariant();
            if (map.TryGetValue((ticker, snap.AsOfDate), out var current))
            {
                current.FetchedAtUtc = snap.FetchedAtUtc;
                current.MarketCapPhp = snap.MarketCapPhp;
                current.OutstandingShares = snap.OutstandingShares;
                current.FreeFloatPct = snap.FreeFloatPct;
                current.ForeignOwnershipLimitPct = snap.ForeignOwnershipLimitPct;
                current.ReportingCurrency = snap.ReportingCurrency;
                current.ReportingUnitScale = snap.ReportingUnitScale;
                current.AnnualPeriodEnd = snap.AnnualPeriodEnd;
                current.QuarterlyPeriodEnd = snap.QuarterlyPeriodEnd;
                current.AnnualRevenue = snap.AnnualRevenue;
                current.PriorAnnualRevenue = snap.PriorAnnualRevenue;
                current.AnnualNetIncomeParent = snap.AnnualNetIncomeParent;
                current.PriorAnnualNetIncomeParent = snap.PriorAnnualNetIncomeParent;
                current.AnnualEpsBasic = snap.AnnualEpsBasic;
                current.AnnualEpsDiluted = snap.AnnualEpsDiluted;
                current.QuarterlyRevenue3m = snap.QuarterlyRevenue3m;
                current.PriorQuarterlyRevenue3m = snap.PriorQuarterlyRevenue3m;
                current.YtdRevenue = snap.YtdRevenue;
                current.PriorYtdRevenue = snap.PriorYtdRevenue;
                current.QuarterlyNetIncomeParent3m = snap.QuarterlyNetIncomeParent3m;
                current.PriorQuarterlyNetIncomeParent3m = snap.PriorQuarterlyNetIncomeParent3m;
                current.YtdNetIncomeParent = snap.YtdNetIncomeParent;
                current.PriorYtdNetIncomeParent = snap.PriorYtdNetIncomeParent;
                current.YtdEpsBasic = snap.YtdEpsBasic;
                current.PriorYtdEpsBasic = snap.PriorYtdEpsBasic;
                current.YtdEpsDiluted = snap.YtdEpsDiluted;
                current.PriorYtdEpsDiluted = snap.PriorYtdEpsDiluted;
                current.TotalAssets = snap.TotalAssets;
                current.TotalLiabilities = snap.TotalLiabilities;
                current.StockholdersEquityParent = snap.StockholdersEquityParent;
                current.BookValuePerShare = snap.BookValuePerShare;
                current.TtmEpsPhp = snap.TtmEpsPhp;
                current.BookValuePerSharePhp = snap.BookValuePerSharePhp;
                current.PeRatio = snap.PeRatio;
                current.PbRatio = snap.PbRatio;
                current.RoePct = snap.RoePct;
                current.NetMarginPct = snap.NetMarginPct;
                current.LiabilitiesToEquity = snap.LiabilitiesToEquity;
                current.RevenueGrowthYoYPct = snap.RevenueGrowthYoYPct;
                current.NetIncomeGrowthYoYPct = snap.NetIncomeGrowthYoYPct;
            }
            else
            {
                snap.Id = 0;
                snap.Ticker = ticker;
                _db.StockFundamentalSnapshots.Add(snap);
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        _db.ChangeTracker.Clear();
    }

    public async Task<IReadOnlySet<string>> GetKnownInsiderEdgeNosAsync(
        string ticker,
        CancellationToken cancellationToken = default)
    {
        var symbol = (ticker ?? string.Empty).Trim().ToUpperInvariant();
        if (symbol.Length == 0)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        var edgeNos = await _db.InsiderTransactions
            .AsNoTracking()
            .Where(t => t.Ticker == symbol)
            .Select(t => t.EdgeNo)
            .Distinct()
            .ToListAsync(cancellationToken);

        return new HashSet<string>(edgeNos, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<InsiderTransaction>> GetInsiderTransactionsAsync(
        IReadOnlyList<string> tickers,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default)
    {
        var symbols = tickers
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (symbols.Count == 0)
        {
            return Array.Empty<InsiderTransaction>();
        }

        return await _db.InsiderTransactions
            .AsNoTracking()
            .Where(t => symbols.Contains(t.Ticker) &&
                        t.AnnouncedDate >= fromDate &&
                        t.AnnouncedDate <= toDate)
            .OrderByDescending(t => t.AnnouncedDate)
            .ThenBy(t => t.RowOrdinal)
            .ToListAsync(cancellationToken);
    }

    public async Task SaveInsiderTransactionsAsync(
        IReadOnlyList<InsiderTransaction> transactions,
        CancellationToken cancellationToken = default)
    {
        if (transactions.Count == 0)
        {
            return;
        }

        var edgeNos = transactions.Select(t => t.EdgeNo).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var existingKeys = await _db.InsiderTransactions
            .AsNoTracking()
            .Where(t => edgeNos.Contains(t.EdgeNo))
            .Select(t => new { t.EdgeNo, t.RowOrdinal })
            .ToListAsync(cancellationToken);

        var known = existingKeys
            .Select(k => (k.EdgeNo.ToUpperInvariant(), k.RowOrdinal))
            .ToHashSet();

        foreach (var tx in transactions)
        {
            var key = (tx.EdgeNo.Trim().ToUpperInvariant(), tx.RowOrdinal);
            if (!known.Add(key))
            {
                continue;
            }

            tx.Id = 0;
            tx.Ticker = tx.Ticker.Trim().ToUpperInvariant();
            _db.InsiderTransactions.Add(tx);
        }

        await _db.SaveChangesAsync(cancellationToken);
        _db.ChangeTracker.Clear();
    }

    public async Task<IReadOnlyList<MacroCalendarEvent>> GetMacroEventsAsync(
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var query = _db.MacroCalendarEvents.AsNoTracking().AsQueryable();

        if (fromDate is DateOnly start)
        {
            query = query.Where(e => e.EventDate >= start);
        }

        if (toDate is DateOnly end)
        {
            query = query.Where(e => e.EventDate <= end);
        }

        return await query
            .OrderBy(e => e.EventDate)
            .ThenBy(e => e.Category)
            .ThenBy(e => e.Title)
            .ToListAsync(cancellationToken);
    }

    public async Task<MacroCalendarEvent> AddMacroEventAsync(
        MacroCalendarEvent calendarEvent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(calendarEvent);

        var existing = await _db.MacroCalendarEvents
            .FirstOrDefaultAsync(
                e => e.EventDate == calendarEvent.EventDate &&
                     e.Category == calendarEvent.Category &&
                     e.Title == calendarEvent.Title,
                cancellationToken);

        if (existing is not null)
        {
            existing.Impact = calendarEvent.Impact;
            existing.Notes = calendarEvent.Notes;
            await _db.SaveChangesAsync(cancellationToken);
            _db.ChangeTracker.Clear();
            return existing;
        }

        calendarEvent.Id = 0;
        _db.MacroCalendarEvents.Add(calendarEvent);
        await _db.SaveChangesAsync(cancellationToken);
        _db.ChangeTracker.Clear();
        return calendarEvent;
    }

    public async Task<MacroEventDeleteResult> DeleteMacroEventAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.MacroCalendarEvents.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (entity is null)
        {
            return MacroEventDeleteResult.NotFound;
        }

        if (string.Equals(entity.Source, "builtin", StringComparison.OrdinalIgnoreCase))
        {
            return MacroEventDeleteResult.BuiltinProtected;
        }

        _db.MacroCalendarEvents.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken);
        _db.ChangeTracker.Clear();
        return MacroEventDeleteResult.Deleted;
    }

    public async Task<IReadOnlyList<TickerResearchNote>> GetResearchNotesAsync(
        string? ticker = null,
        DateOnly? asOfDate = null,
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var query = _db.TickerResearchNotes.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(ticker))
        {
            var normalized = ticker.Trim().ToUpperInvariant();
            query = query.Where(n => n.Ticker == normalized);
        }

        if (asOfDate is DateOnly cutoff)
        {
            query = query.Where(n => n.AsOfDate <= cutoff);
        }

        query = query
            .OrderByDescending(n => n.AsOfDate)
            .ThenByDescending(n => n.Id);

        if (limit is int take && take > 0)
        {
            query = query.Take(take);
        }

        return await query.ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TickerResearchNote>> GetResearchNotesForTickersAsync(
        IReadOnlyList<string> tickers,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default)
    {
        var symbols = tickers
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (symbols.Count == 0)
        {
            return Array.Empty<TickerResearchNote>();
        }

        return await _db.TickerResearchNotes
            .AsNoTracking()
            .Where(n => symbols.Contains(n.Ticker) && n.AsOfDate <= asOfDate)
            .OrderByDescending(n => n.AsOfDate)
            .ThenByDescending(n => n.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<TickerResearchNote?> GetResearchNoteByIdAsync(
        int id,
        CancellationToken cancellationToken = default) =>
        _db.TickerResearchNotes
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == id, cancellationToken);

    public async Task<TickerResearchNote> AddResearchNoteAsync(
        TickerResearchNote note,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(note);

        note.Id = 0;
        note.Ticker = note.Ticker.Trim().ToUpperInvariant();
        _db.TickerResearchNotes.Add(note);
        await _db.SaveChangesAsync(cancellationToken);
        _db.ChangeTracker.Clear();
        return note;
    }

    public async Task<TickerResearchNote?> UpdateResearchNoteAsync(
        TickerResearchNote note,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(note);

        var existing = await _db.TickerResearchNotes
            .FirstOrDefaultAsync(n => n.Id == note.Id, cancellationToken);

        if (existing is null)
        {
            return null;
        }

        existing.AsOfDate = note.AsOfDate;
        existing.Category = note.Category;
        existing.Conviction = note.Conviction;
        existing.Title = note.Title;
        existing.Body = note.Body;
        existing.KpiSummary = note.KpiSummary;
        existing.SourceAttribution = note.SourceAttribution;
        existing.UpdatedAtUtc = note.UpdatedAtUtc;

        await _db.SaveChangesAsync(cancellationToken);
        _db.ChangeTracker.Clear();
        return existing;
    }

    public async Task<bool> DeleteResearchNoteAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var existing = await _db.TickerResearchNotes
            .FirstOrDefaultAsync(n => n.Id == id, cancellationToken);

        if (existing is null)
        {
            return false;
        }

        _db.TickerResearchNotes.Remove(existing);
        await _db.SaveChangesAsync(cancellationToken);
        _db.ChangeTracker.Clear();
        return true;
    }
}
