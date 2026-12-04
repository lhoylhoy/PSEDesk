using Microsoft.Extensions.Logging;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Application.Analytics;

/// <summary>
/// The desk's self-training layer. It replays the real PSE tape, labels every qualifying
/// session with the horizon's own ATR-barrier outcome <b>priced the way the desk actually
/// trades</b> (tick grid, round-trip slippage, the +1R break-even / +1.5R EMA20 ladder and a
/// causal PSEi bearish gate), fits the twelve scale-free factor weights on the first 70% of the
/// labelled trades as a <b>residual</b> over the structural prior, purges and embargoes the
/// overlap with the forward windows, and then grades the fit on the last 30% it never saw. A
/// model is promoted to live pricing only when the held-out sample is large enough, its Brier
/// score and log loss beat the neutral baseline, and the trades it would actually have funded
/// carry positive expectancy; otherwise the row is stored inactive so the terminal can explain
/// the fallback instead of hiding it.
/// </summary>
public sealed class MoneyManagerTrainingService
{
    /// <summary>
    /// Calendar history requested from the live feed. Five years of sessions, because the honest
    /// walk-forward needs it: a 504-756 session training window, a 126-session embargo for the
    /// YEAR book and four rolling test folds do not fit in the old 1,080 days. Yahoo's PSE depth
    /// is the binding constraint; the provider caps the request at 1,825 days.
    /// </summary>
    public const int DefaultLookbackCalendarDays = 1820;

    /// <summary>
    /// Loosest per-horizon volume gate, used only by the cheap prefix prefilter. The real gate is
    /// each horizon's own <see cref="HorizonProfile.MinimumVolumeRatio"/> inside
    /// <see cref="IsEligible"/>.
    /// </summary>
    public const decimal MinimumPrefilterVolumeRatio = 0.8m;

    /// <summary>Below this many labelled trades no weight is allowed to price a live pick.</summary>
    public const int MinimumTrials = 80;

    /// <summary>Minimum held-out trades before a learned model can be promoted.</summary>
    public const int MinimumValidationTrials = 25;

    /// <summary>
    /// Minimum training trades that must <b>observe</b> a factor before it may carry a weight.
    /// An unreported input is mean-imputed to zero, so a column the training slice barely saw is
    /// a column the fit cannot actually learn from: standardising it from a handful of rows and
    /// letting it price live picks would be a guess wearing a coefficient. It is stored with a
    /// neutral mean, unit scale and a zero weight instead, which makes live inference unable to
    /// read it at all. This is what keeps a column with short feed history — the exchange's
    /// dividends table only lists about a year of ex-dates, so the trailing-yield column is
    /// invisible to a 70% slice that ends before those declarations — honestly inert.
    /// </summary>
    public const int MinimumFeatureObservations = 25;

    /// <summary>Share of the labelled trades kept for fitting; the rest is the held-out slice.</summary>
    public const decimal TrainFraction = 0.70m;

    /// <summary>How much worse than the neutral prior the held-out Brier may be before rejection.</summary>
    public const decimal ValidationBrierTolerance = 0.02m;

    /// <summary>The liquid universe the trainer may learn from. Same floor the live screen uses.</summary>
    public const decimal MinimumTurnoverPhp = 5_000_000m;

    /// <summary>Below this many in-sample trades the logistic fit is not attempted at all.</summary>
    public const int MinimumTrainingTrialsForFit = 20;

    /// <summary>Candidate L2 strengths, scanned on the held-out slice.</summary>
    public static readonly decimal[] LambdaGrid = { 0.5m, 2m, 8m, 25m, 60m };

    /// <summary>Candidate Kelly fractions of full Kelly, scanned for held-out log growth.</summary>
    public static readonly decimal[] KellyGrid = { 0.15m, 0.20m, 0.25m, 0.30m, 0.35m };

    /// <summary>Fallback stake multiplier when no held-out slice exists to search on.</summary>
    public const decimal NeutralKellyFraction = 0.25m;

    /// <summary>
    /// Notional the trainer assumes when it prices a simulated trade's round-trip slippage.
    /// A pod-shop clip, not a hero position: at this size the estimate is dominated by the
    /// tick spread, which is the friction that actually differs between a PHP 1 and a PHP 400 name.
    /// </summary>
    public const decimal DefaultPositionBudgetPhp = 50_000m;

    /// <summary>
    /// Hard ceiling on the equity fraction one simulated trade may risk when the held-out Kelly
    /// scan is scored. This is what keeps <see cref="OptimalKelly"/> in pod-shop units: a full
    /// Kelly fraction is a probability edge, the scan multiplies it by a candidate scalar and
    /// this cap keeps the product inside a defensible 0–2.5% of equity per trade instead of the
    /// 15–35% of bankroll the pre-fix compounding implied.
    /// </summary>
    public const decimal MaxHeldOutStakeFraction = 0.025m;

    /// <summary>Floor on a trial's magnitude weight, so a scratch still counts.</summary>
    public const decimal MinimumMagnitudeWeight = 0.50m;

    /// <summary>Ceiling on a trial's magnitude weight, so one monster winner cannot dominate.</summary>
    public const decimal MaximumMagnitudeWeight = 2.00m;

    private readonly IMarketDataProvider _marketData;
    private readonly QuantitativeFilterService _quantFilter;
    private readonly ISignalRepository _repository;
    private readonly ProbabilisticEdgeService _edge;
    private readonly ILogger<MoneyManagerTrainingService>? _logger;

    public MoneyManagerTrainingService(
        IMarketDataProvider marketData,
        QuantitativeFilterService quantFilter,
        ISignalRepository repository,
        ILogger<MoneyManagerTrainingService>? logger = null,
        ProbabilisticEdgeService? edge = null)
    {
        _marketData = marketData;
        _quantFilter = quantFilter;
        _repository = repository;
        _logger = logger;
        _edge = edge ?? new ProbabilisticEdgeService();
    }

    /// <summary>Fits and persists one horizon's model from a fresh live fetch.</summary>
    public async Task<TrainedModelSummaryDto> TrainAsync(
        SignalHorizon horizon,
        DateOnly? asOfDate = null,
        int? lookbackDays = null,
        CancellationToken cancellationToken = default)
    {
        var batch = await FetchTrainingBatchAsync(asOfDate, lookbackDays, cancellationToken);
        var trials = BuildTrials(batch);
        var model = Fit(horizon, trials.TryGetValue(horizon, out var horizonTrials)
            ? horizonTrials
            : Array.Empty<TrainingTrial>());

        await _repository.SaveTrainedModelAsync(model, cancellationToken);
        LogFit(model);

        return TrainedModelPresenter.ToDto(model, horizon.ToString());
    }

    /// <summary>
    /// Fits all four horizons from one fetch. The per-bar metric pass is shared, so training
    /// the whole desk costs roughly one horizon's work instead of four.
    /// </summary>
    public async Task<IReadOnlyList<TrainedModelSummaryDto>> TrainAllAsync(
        DateOnly? asOfDate = null,
        int? lookbackDays = null,
        CancellationToken cancellationToken = default)
    {
        var batch = await FetchTrainingBatchAsync(asOfDate, lookbackDays, cancellationToken);
        var trials = BuildTrials(batch);
        var results = new List<TrainedModelSummaryDto>(ProbabilisticEdgeService.AllHorizons.Count);

        foreach (var horizon in ProbabilisticEdgeService.AllHorizons)
        {
            var model = Fit(horizon, trials.TryGetValue(horizon, out var horizonTrials)
                ? horizonTrials
                : Array.Empty<TrainingTrial>());

            await _repository.SaveTrainedModelAsync(model, cancellationToken);
            results.Add(TrainedModelPresenter.ToDto(model, horizon.ToString()));
            LogFit(model);
        }

        return results;
    }

    /// <summary>Reads the stored model for one horizon without retraining.</summary>
    public async Task<TrainedModelSummaryDto> GetModelAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken = default)
    {
        var model = await _repository.GetTrainedModelAsync(horizon, cancellationToken);
        return TrainedModelPresenter.ToDto(model, horizon.ToString());
    }

    /// <summary>
    /// Pulls a deep, live history for the trainer. A feed with no candles is a hard failure:
    /// the desk would rather answer 503 than fit weights on a synthetic tape.
    /// </summary>
    private async Task<MarketDataBatch> FetchTrainingBatchAsync(
        DateOnly? asOfDate,
        int? lookbackDays,
        CancellationToken cancellationToken)
    {
        var resolvedDate = asOfDate
                           ?? (await _repository.GetLatestSnapshotAsync(cancellationToken))?.TradeDate
                           ?? DateOnly.FromDateTime(DateTime.UtcNow);

        var calendarDays = Math.Max(
            QuantitativeFilterService.MinBarsRequired + 120,
            lookbackDays ?? DefaultLookbackCalendarDays);

        var batch = await _marketData.FetchAsync(resolvedDate, calendarDays, cancellationToken);

        if (batch.Stocks.Count == 0)
        {
            throw new MarketDataUnavailableException(
                $"No live PSE history is available through {resolvedDate:yyyy-MM-dd}, so the money-manager " +
                "model cannot be trained. No weights were invented.");
        }

        return batch;
    }

    /// <summary>
    /// Replays each liquid ticker bar by bar and labels every qualifying session with the
    /// horizon's own barrier outcome. Liquidity is judged <b>causally</b> on the 20-day turnover
    /// of the session being labelled, never on today's turnover: a name that was tradable in
    /// 2022 and has since dried up still belongs in the training set (and a name that only
    /// became liquid recently does not get four years of hindsight credit). Sessions on which
    /// the closed PSEi prefix was under both its 50- and 200-day average are skipped, because
    /// the live `TRADE` gate and the causal replay refuse to fund a long there either.
    /// One metric pass feeds all four horizons: only the eligibility gates, the barrier
    /// multiples and the forward window differ per book.
    /// </summary>
    private Dictionary<SignalHorizon, List<TrainingTrial>> BuildTrials(MarketDataBatch batch)
    {
        var result = ProbabilisticEdgeService.AllHorizons
            .ToDictionary(horizon => horizon, _ => new List<TrainingTrial>());
        var indexBars = batch.IndexBars ?? Array.Empty<OhlcvBar>();
        var indexRegime = CausalIndexRegime.Build(indexBars);
        var dailyContext = BuildCausalDailyContext(batch, indexBars);
        var minBars = Math.Max(
            QuantitativeFilterService.MinBarsRequired,
            HorizonProfile.For(SignalHorizon.WEEK).MinHistoryBars);

        foreach (var stock in batch.Stocks)
        {
            var bars = stock.Bars.OrderBy(bar => bar.Date).ToList();
            if (bars.Count <= minBars)
            {
                continue;
            }

            var prefilter = PrefixPrefilter.Build(bars);
            var ema20 = BuildEma20Series(bars);
            var causalBaseRates = ProbabilisticEdgeService.AllHorizons.ToDictionary(
                horizon => horizon,
                horizon => BuildCausalEmpiricalWinRates(
                    bars,
                    prefilter.Sma50Series,
                    prefilter.Atr14Series,
                    HorizonProfile.For(horizon)));
            var prefix = new List<OhlcvBar>(bars.Count);
            var indexPrefix = new List<OhlcvBar>(indexBars.Count);
            var indexCursor = 0;

            for (var index = 0; index < bars.Count; index++)
            {
                prefix.Add(bars[index]);

                while (indexCursor < indexBars.Count && indexBars[indexCursor].Date <= bars[index].Date)
                {
                    indexPrefix.Add(indexBars[indexCursor]);
                    indexCursor++;
                }

                if (index < minBars - 1 || !prefilter.Passes(index, MinimumPrefilterVolumeRatio))
                {
                    continue;
                }

                // The same causal regime gate the live run and the replay apply: no long is
                // learned on a session the desk would not have funded.
                if (indexRegime.IsBearishAt(bars[index].Date))
                {
                    continue;
                }

                var metric = _quantFilter.EvaluateStock(
                    stock with { Bars = prefix },
                    bars[index].Date,
                    indexPrefix,
                    computeEmpiricalBaseRate: false,
                    // Causal replay: the live session's official foreign print must never be
                    // read into a historical prefix, and the disclosures are already scoped to
                    // the session inside EvaluateStock.
                    includeLiveForeignFlow: false);

                if (metric is null)
                {
                    continue;
                }

                var sessionDate = bars[index].Date;
                var ctx = dailyContext.GetValueOrDefault(sessionDate);
                var sectorScore = ctx?.SectorScores.GetValueOrDefault(stock.Sector);
                var sectorQuadrant = ctx?.SectorQuadrants.GetValueOrDefault(stock.Sector);

                var features = TrainedModelFeatures.FromMetric(
                    metric,
                    ctx?.BreadthAboveSma50Pct,
                    ctx?.IndexRealizedVol20dPct,
                    sectorScore);
                var regime = indexRegime.RegimeAt(sessionDate);

                foreach (var horizon in ProbabilisticEdgeService.AllHorizons)
                {
                    var profile = HorizonProfile.For(horizon);

                    if (index + profile.ForwardWindowBars >= bars.Count || !IsEligible(metric, profile))
                    {
                        continue;
                    }

                    var outcome = SimulateBarrier(
                        bars,
                        index,
                        profile.UsesSma50Trail ? prefilter.Sma50Series : ema20,
                        metric,
                        profile);
                    if (outcome is null)
                    {
                        continue;
                    }

                    result[horizon].Add(new TrainingTrial(
                        stock.Ticker,
                        sessionDate,
                        outcome.Value.ExitDate,
                        outcome.Value.Won,
                        outcome.Value.RealizedR,
                        outcome.Value.NetRiskReward,
                        ComputeStructuralPriorProbability(
                            metric,
                            profile,
                            outcome.Value,
                            regime,
                            causalBaseRates[horizon][index],
                            ctx?.BreadthAboveSma50Pct,
                            sectorQuadrant),
                        features));
                }
            }
        }

        return result;
    }

    /// <summary>
    /// The probability the desk's own structural engine would have published for this exact
    /// plan on this exact session, <b>before</b> any learned residual. It is the offset the
    /// logistic fit learns on top of, which is what stops the twelve factors from being counted
    /// twice (once by the heuristic prior, once by the weights).
    /// <para>
    /// Conviction is pinned to its neutral 50 — a training session has no model to be confident
    /// about — and the breadth dial stays unreported rather than being zero-filled, exactly like
    /// a live request that does not carry it.
    /// </para>
    /// </summary>
    private decimal ComputeStructuralPriorProbability(
        StockDailyMetric metric,
        HorizonProfile profile,
        TrainingOutcome outcome,
        MarketRegime? regime,
        decimal? causalEmpiricalWinRate = null,
        decimal? breadthAboveSma50Pct = null,
        string? sectorQuadrant = null)
    {
        var disclosures = MarketDataMapper.DeserializeDisclosures(metric.RecentDisclosuresJson);
        var trapFlags = PseDisclosureClassifier.DetectTrapFlags(disclosures);
        var foreignRatio = metric.NetForeignTodayPhp is decimal netForeign &&
                           metric.AvgTurnover20dPhp > 0m
            ? netForeign / metric.AvgTurnover20dPhp
            : (decimal?)null;
        var tickSpreadPct = outcome.PlanEntry > 0m
            ? PseBoardLotService.ComputeTickSpreadRate(outcome.PlanEntry) * 100m
            : 0m;

        return _edge.EvaluateSetup(new SetupEdgeRequest(
            outcome.PlanEntry,
            outcome.StopLoss,
            outcome.Target,
            ConvictionScore: 50m,
            regime ?? MarketRegime.NEUTRAL,
            profile,
            EmpiricalWinRate: causalEmpiricalWinRate,
            RelativeStrength63d: metric.RelativeStrength63d,
            VolatilityContractionRatio: metric.VolatilityContractionRatio,
            WeinsteinStage: metric.WeinsteinStage,
            BreadthAboveSma50Pct: breadthAboveSma50Pct,
            TrapFlags: trapFlags,
            AtrPct: metric.AtrPct,
            TrailingDividendYieldPct: metric.TrailingDividendYieldPct,
            SectorQuadrant: sectorQuadrant,
            TickSpreadPct: tickSpreadPct,
            UpDownVolumeRatio20d: metric.UpDownVolumeRatio20d,
            SlippageInclusiveFeeRate: outcome.FeeRate,
            NetForeignTurnoverRatio: foreignRatio,
            Sector: metric.Sector)).WinProbability;
    }

    private sealed record CausalDailyContext(
        decimal? BreadthAboveSma50Pct,
        decimal? IndexRealizedVol20dPct,
        IReadOnlyDictionary<string, decimal> SectorScores,
        IReadOnlyDictionary<string, string> SectorQuadrants);

    /// <summary>
    /// Computes causal daily breadth, sector rotation composite scores, and 20-session index
    /// realized volatility across the full evaluated universe so training features and priors
    /// see the identical cross-sectional state live serving provides.
    /// </summary>
    private static Dictionary<DateOnly, CausalDailyContext> BuildCausalDailyContext(
        MarketDataBatch batch,
        IReadOnlyList<OhlcvBar> indexBars)
    {
        var orderedIndex = indexBars.OrderBy(bar => bar.Date).ToList();
        var indexVolByDate = new Dictionary<DateOnly, decimal?>();
        var indexCloseByDate = new Dictionary<DateOnly, decimal>(orderedIndex.Count);
        var indexDateByPos = new Dictionary<DateOnly, int>(orderedIndex.Count);

        for (var i = 0; i < orderedIndex.Count; i++)
        {
            indexCloseByDate[orderedIndex[i].Date] = orderedIndex[i].Close;
            indexDateByPos[orderedIndex[i].Date] = i;

            if (i >= QuantitativeFilterService.MoneyFlowPeriod)
            {
                var windowCloses = new decimal[QuantitativeFilterService.MoneyFlowPeriod + 1];
                for (var k = 0; k <= QuantitativeFilterService.MoneyFlowPeriod; k++)
                {
                    windowCloses[k] = orderedIndex[i - QuantitativeFilterService.MoneyFlowPeriod + k].Close;
                }

                indexVolByDate[orderedIndex[i].Date] =
                    QuantitativeFilterService.ComputeRealizedVolatilityPct(windowCloses);
            }
        }

        var metricsByDate = new Dictionary<DateOnly, List<StockDailyMetric>>();

        foreach (var stock in batch.Stocks)
        {
            var bars = stock.Bars.OrderBy(bar => bar.Date).ToList();
            if (bars.Count < QuantitativeFilterService.MinBarsRequired)
            {
                continue;
            }

            var sma50 = ComputeSimpleAverageSeries(bars, QuantitativeFilterService.SmaShortPeriod);
            var sma150 = ComputeSimpleAverageSeries(bars, QuantitativeFilterService.WeinsteinPeriod);
            var sma200 = ComputeSimpleAverageSeries(bars, QuantitativeFilterService.SmaLongPeriod);

            for (var i = QuantitativeFilterService.MinBarsRequired - 1; i < bars.Count; i++)
            {
                if (sma50[i] is not decimal s50 || sma200[i] is not decimal s200)
                {
                    continue;
                }

                string? stage = null;
                if (i >= QuantitativeFilterService.WeinsteinPeriod + QuantitativeFilterService.WeinsteinSlopeLookback - 1 &&
                    sma150[i] is decimal cur150 &&
                    sma150[i - QuantitativeFilterService.WeinsteinSlopeLookback] is decimal prev150)
                {
                    if (cur150 < prev150 * 0.995m)
                    {
                        stage = "STAGE_4";
                    }
                    else if (cur150 > prev150 * 1.005m && bars[i].Close >= cur150)
                    {
                        stage = "STAGE_2";
                    }
                    else
                    {
                        stage = bars[i].Close >= cur150 ? "STAGE_3" : "STAGE_1";
                    }
                }

                decimal? rs63 = null;
                if (i >= 63 &&
                    bars[i - 63].Close > 0m &&
                    indexDateByPos.TryGetValue(bars[i].Date, out var idxPos) &&
                    idxPos >= 63 &&
                    orderedIndex[idxPos - 63].Close > 0m)
                {
                    var sRet = (bars[i].Close - bars[i - 63].Close) / bars[i - 63].Close * 100m;
                    var iRet = (orderedIndex[idxPos].Close - orderedIndex[idxPos - 63].Close) / orderedIndex[idxPos - 63].Close * 100m;
                    rs63 = decimal.Round(sRet - iRet, 2, MidpointRounding.AwayFromZero);
                }

                decimal? upDown = null;
                if (i >= QuantitativeFilterService.MoneyFlowPeriod)
                {
                    var upVol = 0m;
                    var downVol = 0m;
                    for (var k = i - QuantitativeFilterService.MoneyFlowPeriod + 1; k <= i; k++)
                    {
                        var diff = bars[k].Close - bars[k - 1].Close;
                        if (diff > 0m)
                        {
                            upVol += bars[k].Volume;
                        }
                        else if (diff < 0m)
                        {
                            downVol += bars[k].Volume;
                        }
                    }

                    if (upVol > 0m || downVol > 0m)
                    {
                        upDown = downVol <= 0m ? 10m : Math.Min(10m, upVol / downVol);
                    }
                }

                if (!metricsByDate.TryGetValue(bars[i].Date, out var list))
                {
                    list = new List<StockDailyMetric>(batch.Stocks.Count);
                    metricsByDate[bars[i].Date] = list;
                }

                list.Add(new StockDailyMetric
                {
                    TradeDate = bars[i].Date,
                    Ticker = stock.Ticker,
                    Sector = stock.Sector,
                    ClosePrice = bars[i].Close,
                    Sma50 = s50,
                    Sma200 = s200,
                    WeinsteinStage = stage,
                    RelativeStrength63d = rs63,
                    UpDownVolumeRatio20d = upDown
                });
            }
        }

        var context = new Dictionary<DateOnly, CausalDailyContext>(metricsByDate.Count);

        foreach (var (date, dayMetrics) in metricsByDate)
        {
            var breadth = QuantitativeFilterService.ComputeMarketBreadth(dayMetrics);
            var rotation = SectorRotationService.Compute(dayMetrics);
            var scores = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            var quadrants = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var r in rotation)
            {
                scores[r.Sector] = r.CompositeScore;
                quadrants[r.Sector] = r.Quadrant;
            }

            context[date] = new CausalDailyContext(
                breadth.AboveSma50Pct,
                indexVolByDate.GetValueOrDefault(date),
                scores,
                quadrants);
        }

        return context;
    }

    private static decimal?[] ComputeSimpleAverageSeries(IReadOnlyList<OhlcvBar> bars, int period)
    {
        var result = new decimal?[bars.Count];
        if (bars.Count < period || period <= 0)
        {
            return result;
        }

        var running = 0m;
        for (var i = 0; i < period; i++)
        {
            running += bars[i].Close;
        }

        result[period - 1] = running / period;

        for (var i = period; i < bars.Count; i++)
        {
            running += bars[i].Close - bars[i - period].Close;
            result[i] = running / period;
        }

        return result;
    }

    internal static bool IsEligible(StockDailyMetric metric, HorizonProfile profile)
    {
        if (!QuantitativeFilterService.MeetsLiquidityFloor(
                metric.AvgTurnover20dPhp,
                metric.MedianTurnover20dPhp,
                metric.ActiveTradingDays20d) ||
            metric.ClosePrice <= metric.Sma50 ||
            metric.ClosePrice <= metric.Sma200)
        {
            return false;
        }

        if (metric.Rsi14 < profile.RsiIdealLow || metric.Rsi14 > Math.Max(profile.RsiIdealHigh, 78m))
        {
            return false;
        }

        // The volume gate is per horizon: a YEAR entry does not need the same participation as a
        // WEEK entry, and applying the WEEK gate to every book silently deletes the slow names
        // that actually pay the year book.
        if (metric.VolumeRatioVs20d < profile.MinimumVolumeRatio ||
            metric.AtrPct is not decimal atrPct ||
            atrPct < 1.0m ||
            metric.WeinsteinStage is "STAGE_3" or "STAGE_4")
        {
            return false;
        }

        var flags = PseDisclosureClassifier.DetectTrapFlags(
            MarketDataMapper.DeserializeDisclosures(metric.RecentDisclosuresJson));

        return !PseDisclosureClassifier.HasHardDisqualifier(flags);
    }

    /// <summary>
    /// Labels one session the way the desk would actually have traded it, not the way a
    /// frictionless textbook would:
    /// <list type="bullet">
    /// <item>the plan is landed on the PSE tick grid (and clamped inside the static band on
    /// <c>DAY</c>), so the simulated stop and target are orderable prices;</item>
    /// <item>the round-trip friction is the tick-spread plus square-root-impact estimate the
    /// order ticket charges, not just the statutory fee;</item>
    /// <item>the <c>+1R</c> break-even ratchet and the <c>+1.5R</c> causal EMA20 trail move the
    /// stop exactly like <c>BacktestService</c> and the blotter do, so a runner that later
    /// stalls is graded as a scratch instead of a full <c>-1R</c> loss.</item>
    /// </list>
    /// The stop is checked before the target on every bar (daily OHLC cannot order a
    /// same-session touch) and a window that expires unresolved is graded on the net close.
    /// </summary>
    internal static TrainingOutcome? SimulateBarrier(
        IReadOnlyList<OhlcvBar> bars,
        int entryIndex,
        IReadOnlyList<decimal?> ema20,
        StockDailyMetric metric,
        HorizonProfile profile)
    {
        var atr = metric.Atr14;
        var rawEntry = PseBoardLotService.RoundToValidTick(metric.ClosePrice);

        if (rawEntry <= 0m || atr <= 0m)
        {
            return null;
        }

        var rawStop = rawEntry - (profile.AtrStopMultiplier * atr);
        var rawTarget = rawEntry + (profile.AtrTargetMultiplier * atr);
        var plan = profile.Horizon == SignalHorizon.DAY
            ? PseBoardLotService.NormalizeTradePlanWithinStaticLimits(rawEntry, rawEntry, rawStop, rawTarget)
            : PseBoardLotService.NormalizeTradePlan(rawEntry, rawStop, rawTarget);

        var tradeDate = bars[entryIndex].Date;
        var feeRate = PseBoardLotService.ComputeEffectiveRoundTripFeeRate(
            plan.Entry,
            DefaultPositionBudgetPhp,
            metric.AvgTurnover20dPhp,
            metric.AtrPct,
            tradeDate);

        var netRisk = PseBoardLotService.ComputeNetRiskPerShare(plan.Entry, plan.StopLoss, feeRate);
        var netReward = PseBoardLotService.ComputeNetRewardPerShare(plan.Entry, plan.Target, feeRate);

        if (netRisk <= 0m || netReward <= 0m)
        {
            return null;
        }

        var netRiskReward = decimal.Round(netReward / netRisk, 2, MidpointRounding.AwayFromZero);
        var breakEvenStop = PseBoardLotService.ComputeBreakEvenStopPrice(plan.Entry);
        var (buyRate, sellRate) = PseBoardLotService.SplitRoundTripFee(feeRate, tradeDate);
        var stop = plan.StopLoss;

        for (var offset = 1; offset <= profile.ForwardWindowBars; offset++)
        {
            var bar = bars[entryIndex + offset];

            // A session that gaps through the stop fills at the open, not the resting level.
            if (PseBoardLotService.ResolveStopFillPrice(stop, bar.Open, bar.Low) is decimal stopFill)
            {
                var stopR = NetRealizedR(plan.Entry, stopFill, buyRate, sellRate, netRisk);

                return new TrainingOutcome(
                    bar.Date,
                    stopR > 0m,
                    stopR,
                    plan.Entry,
                    plan.StopLoss,
                    plan.Target,
                    netRiskReward,
                    feeRate);
            }

            if (bar.High >= plan.Target)
            {
                var targetR = NetRealizedR(plan.Entry, plan.Target, buyRate, sellRate, netRisk);

                return new TrainingOutcome(
                    bar.Date,
                    true,
                    targetR,
                    plan.Entry,
                    plan.StopLoss,
                    plan.Target,
                    netRiskReward,
                    feeRate);
            }

            if (offset == profile.ForwardWindowBars)
            {
                var expiryR = NetRealizedR(plan.Entry, bar.Close, buyRate, sellRate, netRisk);

                return new TrainingOutcome(
                    bar.Date,
                    expiryR > 0m,
                    expiryR,
                    plan.Entry,
                    plan.StopLoss,
                    plan.Target,
                    netRiskReward,
                    feeRate);
            }

            // The exit ladder is evaluated on the closed bar, after that bar's own barriers:
            // exactly the order the replay and the blotter use.
            RatchetTrainingStop(
                ref stop,
                plan,
                breakEvenStop,
                netRisk,
                buyRate,
                sellRate,
                bar.Close,
                ema20[entryIndex + offset]);
        }

        return null;
    }

    /// <summary>
    /// The mechanical exit ladder, applied to a simulated training trade: at <c>+1R</c> the stop
    /// ratchets to the fee-paid break-even tick and at <c>+1.5R</c> it trails one causally built
    /// EMA20 behind. Both moves are one-way and neither may cross the target.
    /// </summary>
    private static void RatchetTrainingStop(
        ref decimal stop,
        (decimal Entry, decimal StopLoss, decimal Target) plan,
        decimal breakEvenStop,
        decimal netRiskPerShare,
        decimal buyRate,
        decimal sellRate,
        decimal markClose,
        decimal? ema20)
    {
        if (netRiskPerShare <= 0m || markClose <= 0m)
        {
            return;
        }

        var unrealizedPerShare = (markClose * (1m - sellRate)) - (plan.Entry * (1m + buyRate));
        var unrealizedR = unrealizedPerShare / netRiskPerShare;

        if (unrealizedR >= 1.0m && stop < breakEvenStop && breakEvenStop < plan.Target)
        {
            stop = breakEvenStop;
        }

        if (unrealizedR < 1.5m || ema20 is not decimal ema)
        {
            return;
        }

        var trailedStop = PseBoardLotService.RoundToValidTick(ema);
        if (trailedStop > stop && trailedStop < plan.Target)
        {
            stop = trailedStop;
        }
    }

    /// <summary>
    /// Realized R after the desk's <b>effective</b> round trip, using the same risk denominator
    /// the live order ticket uses so a learned expectancy is quoted in the units the desk
    /// trades. Each leg pays its own rate: the buy leg charges commission and VAT, the sell leg
    /// adds the 0.10% stock transaction tax, and both carry half the spread/impact estimate.
    /// </summary>
    private static decimal NetRealizedR(
        decimal entry,
        decimal exit,
        decimal buyRate,
        decimal sellRate,
        decimal netRiskPerShare)
    {
        if (netRiskPerShare <= 0m || exit <= 0m)
        {
            return 0m;
        }

        var netPerShare = (exit * (1m - sellRate)) - (entry * (1m + buyRate));

        return decimal.Round(netPerShare / netRiskPerShare, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Causal EMA20 per bar: each value is seeded from that ticker's own closes up to and
    /// including that bar, so the trail can never peek forward.
    /// </summary>
    private static decimal?[] BuildEma20Series(IReadOnlyList<OhlcvBar> bars)
    {
        var series = new decimal?[bars.Count];
        var closes = new List<decimal>(bars.Count);

        for (var index = 0; index < bars.Count; index++)
        {
            closes.Add(bars[index].Close);
            series[index] = QuantitativeFilterService.ComputeEma(closes);
        }

        return series;
    }

    /// <summary>
    /// Cheap rolling gates evaluated once per ticker so the expensive full metric pass only
    /// runs on sessions that could plausibly pass the horizon entry filter.
    /// </summary>
    private sealed class PrefixPrefilter
    {
        private readonly IReadOnlyList<OhlcvBar> _bars;
        private readonly decimal?[] _sma50;
        private readonly decimal?[] _sma200;
        private readonly decimal?[] _atr14;
        private readonly decimal[] _volumeAverage20d;

        private PrefixPrefilter(
            IReadOnlyList<OhlcvBar> bars,
            decimal?[] sma50,
            decimal?[] sma200,
            decimal?[] atr14,
            decimal[] volumeAverage20d)
        {
            _bars = bars;
            _sma50 = sma50;
            _sma200 = sma200;
            _atr14 = atr14;
            _volumeAverage20d = volumeAverage20d;
        }

        public static PrefixPrefilter Build(IReadOnlyList<OhlcvBar> bars)
        {
            var volumeAverage = new decimal[bars.Count];

            if (bars.Count >= 20)
            {
                long running = 0;
                for (var index = 0; index < 20; index++)
                {
                    running += bars[index].Volume;
                }

                volumeAverage[19] = running / 20m;

                for (var index = 20; index < bars.Count; index++)
                {
                    running += bars[index].Volume - bars[index - 20].Volume;
                    volumeAverage[index] = running / 20m;
                }
            }

            return new PrefixPrefilter(
                bars,
                SimpleMovingAverage(bars, 50),
                SimpleMovingAverage(bars, 200),
                WilderAtr(bars, 14),
                volumeAverage);
        }

        internal decimal?[] Sma50Series => _sma50;

        internal decimal?[] Atr14Series => _atr14;

        /// <summary>Mirrors the live gate closely enough to keep the expensive pass rare.</summary>
        public bool Passes(int index, decimal minimumVolumeRatio)
        {
            if (index <= 0 || index >= _bars.Count)
            {
                return false;
            }

            var close = _bars[index].Close;
            var sma50 = _sma50[index];
            var sma200 = _sma200[index];
            var atr = _atr14[index];
            var averageVolume = _volumeAverage20d[index];

            if (close <= 0m || sma50 is null || sma200 is null || atr is null || averageVolume <= 0m)
            {
                return false;
            }

            return close > sma50.Value &&
                   close > sma200.Value &&
                   _bars[index].Volume >= minimumVolumeRatio * averageVolume &&
                   atr.Value / close >= 0.01m;
        }

        private static decimal?[] SimpleMovingAverage(IReadOnlyList<OhlcvBar> bars, int period)
        {
            var result = new decimal?[bars.Count];
            if (bars.Count < period)
            {
                return result;
            }

            var running = 0m;
            for (var index = 0; index < period; index++)
            {
                running += bars[index].Close;
            }

            result[period - 1] = running / period;

            for (var index = period; index < bars.Count; index++)
            {
                running += bars[index].Close - bars[index - period].Close;
                result[index] = running / period;
            }

            return result;
        }

        private static decimal?[] WilderAtr(IReadOnlyList<OhlcvBar> bars, int period)
        {
            var result = new decimal?[bars.Count];
            if (bars.Count <= period)
            {
                return result;
            }

            var trueRange = new decimal[bars.Count];

            for (var index = 1; index < bars.Count; index++)
            {
                var previousClose = bars[index - 1].Close;
                var high = Math.Max(bars[index].High, previousClose);
                var low = Math.Min(bars[index].Low, previousClose);
                trueRange[index] = high - low;
            }

            var running = 0m;
            for (var index = 1; index <= period; index++)
            {
                running += trueRange[index];
            }

            running /= period;
            result[period] = running;

            for (var index = period + 1; index < bars.Count; index++)
            {
                running = ((running * (period - 1)) + trueRange[index]) / period;
                result[index] = running;
            }

            return result;
        }
    }

    /// <summary>Minimum trials needed to switch from single 70/30 split to 3-fold expanding CV.</summary>
    public const int MinimumMultiFoldTrials = 240;

    /// <summary>
    /// Fits one horizon and decides whether it earned the right to price live picks. Uses
    /// expanding-window purged walk-forward CV (3 folds) when sufficient history exists, and
    /// falls back to a chronological 70/30 purged split on shorter tapes.
    /// </summary>
    internal static TrainedHorizonModel Fit(SignalHorizon horizon, IReadOnlyList<TrainingTrial> trials)
    {
        var profile = HorizonProfile.For(horizon);
        var nowUtc = DateTime.UtcNow;
        var embargo = Math.Max(1, profile.ForwardWindowBars);

        var ordered = trials
            .OrderBy(trade => trade.EntryDate)
            .ThenBy(trade => trade.Ticker, StringComparer.Ordinal)
            .ToList();

        if (ordered.Count < MinimumTrainingTrialsForFit)
        {
            return BuildPriorFallback(horizon, ordered, nowUtc, embargo);
        }

        if (ordered.Count >= MinimumMultiFoldTrials)
        {
            var expandingFolds = new (decimal TrainEndFrac, decimal ValEndFrac)[]
            {
                (0.55m, 0.70m),
                (0.70m, 0.85m),
                (0.85m, 1.00m)
            };

            var evaluatedFolds = new List<FoldEvaluation>(3);

            foreach (var (trainEndFrac, valEndFrac) in expandingFolds)
            {
                var trainEndIdx = Math.Clamp((int)Math.Floor(ordered.Count * (double)trainEndFrac), 1, ordered.Count - 1);
                var valEndIdx = valEndFrac >= 1.00m
                    ? ordered.Count
                    : Math.Clamp((int)Math.Floor(ordered.Count * (double)valEndFrac), trainEndIdx + 1, ordered.Count);

                var foldEval = EvaluateFold(ordered, trainEndIdx, valEndIdx, embargo);
                if (foldEval is not null && foldEval.Validation.Count >= 15)
                {
                    evaluatedFolds.Add(foldEval);
                }
            }

            if (evaluatedFolds.Count >= 2)
            {
                return BuildMultiFoldModel(horizon, ordered, evaluatedFolds, nowUtc, embargo);
            }
        }

        var splitIndex = Math.Clamp(
            (int)Math.Floor(ordered.Count * (double)TrainFraction),
            1,
            ordered.Count - 1);

        var singleFold = EvaluateFold(ordered, splitIndex, ordered.Count, embargo);
        if (singleFold is null)
        {
            return BuildPriorFallback(horizon, ordered, nowUtc, embargo);
        }

        return BuildSingleFoldModel(horizon, ordered, singleFold, nowUtc, embargo);
    }

    private sealed record FoldEvaluation(
        IReadOnlyList<TrainingTrial> Train,
        IReadOnlyList<TrainingTrial> Validation,
        double[][] TrainX,
        double[] TrainY,
        double[] TrainWeights,
        double[] TrainOffsets,
        double[] Means,
        double[] Scales,
        bool[] Usable,
        LogisticModelTrainer.FitResult Fitted,
        decimal SelectedLambda,
        double[] ValidationProbabilities,
        double[] BaselineProbabilities,
        double[] PriorProbabilities,
        double TrainedBrier,
        double BaselineBrier,
        double TrainedLogLoss,
        double BaselineLogLoss,
        decimal TrainAvgWinR,
        decimal TrainAvgLossR,
        decimal PolicyExpectancyR)
    {
        public bool BeatsBaseline =>
            TrainedBrier < BaselineBrier &&
            TrainedBrier < 0.25d &&
            TrainedLogLoss <= BaselineLogLoss;
    }

    private static FoldEvaluation? EvaluateFold(
        IReadOnlyList<TrainingTrial> ordered,
        int trainEndIndex,
        int validationEndIndex,
        int embargo)
    {
        if (trainEndIndex <= 0 || validationEndIndex <= trainEndIndex)
        {
            return null;
        }

        var validationStart = ordered[trainEndIndex].EntryDate;

        var train = ordered
            .Take(trainEndIndex)
            .Where(trade => WeekdaySessionsBetween(trade.ExitDate, validationStart) >= embargo)
            .ToList();
        var validation = ordered
            .Skip(trainEndIndex)
            .Take(validationEndIndex - trainEndIndex)
            .ToList();

        if (train.Count < MinimumTrainingTrialsForFit || validation.Count == 0)
        {
            return null;
        }

        var (means, scales, _) = FitFeatureStats(train, out var usable);
        var trainX = train.Select(trade => Standardize(trade.Features, means, scales, usable)).ToArray();
        var validationX = validation.Select(trade => Standardize(trade.Features, means, scales, usable)).ToArray();

        var trainY = train.Select(trade => trade.Won ? 1d : 0d).ToArray();
        var validationY = validation.Select(trade => trade.Won ? 1d : 0d).ToArray();

        var trainOffsets = train.Select(trade => LogisticModelTrainer.Logit((double)trade.StructuralPrior)).ToArray();
        var validationOffsets = validation.Select(trade => LogisticModelTrainer.Logit((double)trade.StructuralPrior)).ToArray();

        var trainWeights = ComputeSampleWeights(train);
        var selectedLambda = SelectLambda(train, trainX, trainY, trainWeights, trainOffsets, embargo);

        var fitted = LogisticModelTrainer.Fit(
            trainX,
            trainY,
            (double)selectedLambda,
            sampleWeights: trainWeights,
            offsets: trainOffsets);

        var validationProbabilities = validationX
            .Select((row, index) => ApplyDeployedResidual(
                (double)validation[index].StructuralPrior,
                fitted.Intercept,
                LogisticModelTrainer.Predict(fitted, row, validationOffsets[index])))
            .ToArray();

        var baseRate = ShrunkBaseRate(train);
        var baselineProbabilities = validationY.Select(_ => baseRate).ToArray();
        var baselineBrier = BrierScore(baselineProbabilities, validationY);
        var baselineLogLoss = LogLoss(baselineProbabilities, validationY);

        var priorProbabilities = validation.Select(trade => (double)trade.StructuralPrior).ToArray();
        var priorBrier = BrierScore(priorProbabilities, validationY);
        var priorLogLoss = LogLoss(priorProbabilities, validationY);
        var effectiveBaselineBrier = Math.Min(baselineBrier, priorBrier);
        var effectiveBaselineLogLoss = Math.Min(baselineLogLoss, priorLogLoss);

        var trainedBrier = BrierScore(validationProbabilities, validationY);
        var trainedLogLoss = LogLoss(validationProbabilities, validationY);
        var (trainAvgWinR, trainAvgLossR) = ComputeConditionalPayoffs(train);
        var policyExpectancyR = ComputePolicyExpectancyR(validation, validationProbabilities, trainAvgWinR, trainAvgLossR);

        return new FoldEvaluation(
            train,
            validation,
            trainX,
            trainY,
            trainWeights,
            trainOffsets,
            means,
            scales,
            usable,
            fitted,
            selectedLambda,
            validationProbabilities,
            baselineProbabilities,
            priorProbabilities,
            trainedBrier,
            effectiveBaselineBrier,
            trainedLogLoss,
            effectiveBaselineLogLoss,
            trainAvgWinR,
            trainAvgLossR,
            policyExpectancyR);
    }

    private static TrainedHorizonModel BuildSingleFoldModel(
        SignalHorizon horizon,
        IReadOnlyList<TrainingTrial> ordered,
        FoldEvaluation fold,
        DateTime nowUtc,
        int embargo)
    {
        var validationY = fold.Validation.Select(trade => trade.Won ? 1d : 0d).ToArray();
        var ece = ComputeExpectedCalibrationError(fold.ValidationProbabilities, validationY);

        var isActive = fold.Validation.Count >= MinimumValidationTrials &&
                       ordered.Count >= MinimumTrials &&
                       fold.TrainedBrier < fold.BaselineBrier &&
                       fold.TrainedBrier < 0.25d &&
                       fold.TrainedLogLoss <= fold.BaselineLogLoss &&
                       fold.PolicyExpectancyR > 0m;

        var ridge = FitExpectedRHead(fold.Train, fold.TrainX, fold.TrainWeights, (double)fold.SelectedLambda);

        return PersistableModel(
            horizon,
            fold.Train,
            fold.Validation,
            fold.ValidationProbabilities,
            fold.BaselineBrier,
            fold.TrainedBrier,
            fold.BaselineLogLoss,
            fold.TrainedLogLoss,
            ece,
            fold.PolicyExpectancyR,
            validationFoldCount: 1,
            fold.TrainAvgWinR,
            fold.TrainAvgLossR,
            fold.Means,
            fold.Scales,
            fold.Usable,
            fold.Fitted,
            ridge,
            isActive,
            nowUtc,
            embargo);
    }

    private static TrainedHorizonModel BuildMultiFoldModel(
        SignalHorizon horizon,
        IReadOnlyList<TrainingTrial> ordered,
        IReadOnlyList<FoldEvaluation> folds,
        DateTime nowUtc,
        int embargo)
    {
        var pooledVal = new List<TrainingTrial>();
        var pooledProbs = new List<double>();
        var pooledBaseProbs = new List<double>();
        var pooledPriorProbs = new List<double>();
        var pooledFundedR = new List<decimal>();

        foreach (var fold in folds)
        {
            pooledVal.AddRange(fold.Validation);
            pooledProbs.AddRange(fold.ValidationProbabilities);
            pooledBaseProbs.AddRange(fold.BaselineProbabilities);
            pooledPriorProbs.AddRange(fold.PriorProbabilities);

            for (var i = 0; i < fold.Validation.Count; i++)
            {
                var trade = fold.Validation[i];
                if (trade.NetRiskReward <= 0m)
                {
                    continue;
                }

                var p = (decimal)fold.ValidationProbabilities[i];
                var winPayoff = Math.Min(trade.NetRiskReward, fold.TrainAvgWinR);
                var ev = (p * winPayoff) - ((1m - p) * fold.TrainAvgLossR);
                if (ev > 0m)
                {
                    pooledFundedR.Add(trade.RealizedR);
                }
            }
        }

        var pooledY = pooledVal.Select(trade => trade.Won ? 1d : 0d).ToArray();
        var pooledProbArr = pooledProbs.ToArray();
        var pooledBaseArr = pooledBaseProbs.ToArray();
        var pooledPriorArr = pooledPriorProbs.ToArray();

        var trainedBrier = BrierScore(pooledProbArr, pooledY);
        var trainedLogLoss = LogLoss(pooledProbArr, pooledY);
        var effectiveBaselineBrier = Math.Min(BrierScore(pooledBaseArr, pooledY), BrierScore(pooledPriorArr, pooledY));
        var effectiveBaselineLogLoss = Math.Min(LogLoss(pooledBaseArr, pooledY), LogLoss(pooledPriorArr, pooledY));
        var ece = ComputeExpectedCalibrationError(pooledProbArr, pooledY);
        var policyExpectancyR = pooledFundedR.Count == 0
            ? 0m
            : decimal.Round(pooledFundedR.Sum() / pooledFundedR.Count, 4, MidpointRounding.AwayFromZero);

        var foldsBeatingBaseline = folds.Count(fold => fold.BeatsBaseline);
        var requiredWinningFolds = (int)Math.Ceiling(folds.Count / 2.0d);

        var isActive = pooledVal.Count >= MinimumValidationTrials &&
                       ordered.Count >= MinimumTrials &&
                       trainedBrier < effectiveBaselineBrier &&
                       trainedBrier < 0.25d &&
                       trainedLogLoss <= effectiveBaselineLogLoss &&
                       policyExpectancyR > 0m &&
                       foldsBeatingBaseline >= requiredWinningFolds;

        var finalFold = folds[^1];
        var ridge = FitExpectedRHead(finalFold.Train, finalFold.TrainX, finalFold.TrainWeights, (double)finalFold.SelectedLambda);

        return PersistableModel(
            horizon,
            finalFold.Train,
            pooledVal,
            pooledProbArr,
            effectiveBaselineBrier,
            trainedBrier,
            effectiveBaselineLogLoss,
            trainedLogLoss,
            ece,
            policyExpectancyR,
            folds.Count,
            finalFold.TrainAvgWinR,
            finalFold.TrainAvgLossR,
            finalFold.Means,
            finalFold.Scales,
            finalFold.Usable,
            finalFold.Fitted,
            ridge,
            isActive,
            nowUtc,
            embargo);
    }

    private static TrainedHorizonModel PersistableModel(
        SignalHorizon horizon,
        IReadOnlyList<TrainingTrial> train,
        IReadOnlyList<TrainingTrial> validation,
        double[] validationProbabilities,
        double baselineBrier,
        double trainedBrier,
        double baselineLogLoss,
        double trainedLogLoss,
        decimal ece,
        decimal policyExpectancyR,
        int validationFoldCount,
        decimal trainAvgWinR,
        decimal trainAvgLossR,
        double[] means,
        double[] scales,
        bool[] usable,
        LogisticModelTrainer.FitResult fitted,
        LogisticModelTrainer.FitResult ridge,
        bool isActive,
        DateTime nowUtc,
        int embargo)
    {
        var weights = new Dictionary<string, double>(StringComparer.Ordinal);
        var expectedRWeights = new Dictionary<string, double>(StringComparer.Ordinal);
        var stats = new Dictionary<string, FeatureStat>(StringComparer.Ordinal);

        for (var index = 0; index < TrainedModelFeatures.Length; index++)
        {
            var key = TrainedModelFeatures.Keys[index];
            weights[key] = usable[index] ? Math.Round(fitted.Weights[index], 6) : 0d;
            expectedRWeights[key] = usable[index] ? Math.Round(ridge.Weights[index], 6) : 0d;
            stats[key] = new FeatureStat(Math.Round(means[index], 6), Math.Round(scales[index], 6));
        }

        return new TrainedHorizonModel
        {
            Horizon = horizon,
            TrainedAtUtc = nowUtc,
            TrainStartDate = train[0].EntryDate,
            TrainEndDate = train.Max(trade => trade.ExitDate),
            ValidationStartDate = validation[0].EntryDate,
            ValidationEndDate = validation.Max(trade => trade.ExitDate),
            TrainSampleCount = train.Count,
            ValidationSampleCount = validation.Count,
            EmbargoBars = embargo,
            BaselineBrierScore = decimal.Round((decimal)baselineBrier, 6, MidpointRounding.AwayFromZero),
            TrainedBrierScore = decimal.Round((decimal)trainedBrier, 6, MidpointRounding.AwayFromZero),
            BaselineLogLoss = decimal.Round((decimal)baselineLogLoss, 6, MidpointRounding.AwayFromZero),
            TrainedLogLoss = decimal.Round((decimal)trainedLogLoss, 6, MidpointRounding.AwayFromZero),
            ValidationWinRate = decimal.Round(WinRate(validation), 4, MidpointRounding.AwayFromZero),
            ValidationExpectancyR = decimal.Round(ExpectancyR(validation), 4, MidpointRounding.AwayFromZero),
            ValidationProfitFactor = decimal.Round(ProfitFactor(validation), 4, MidpointRounding.AwayFromZero),
            OptimalKellyFractionMultiplier = OptimalKelly(validation, validationProbabilities, trainAvgWinR, trainAvgLossR),
            Intercept = decimal.Round((decimal)fitted.Intercept, 6, MidpointRounding.AwayFromZero),
            WeightsJson = TrainedModelJson.WriteWeights(weights),
            FeatureStatsJson = TrainedModelJson.WriteStats(stats),
            IsActive = isActive,
            ExpectedCalibrationError = decimal.Round(ece, 6, MidpointRounding.AwayFromZero),
            PolicyExpectancyR = policyExpectancyR,
            ValidationFoldCount = validationFoldCount,
            ConditionalAvgWinR = decimal.Round(trainAvgWinR, 4, MidpointRounding.AwayFromZero),
            ConditionalAvgLossR = decimal.Round(trainAvgLossR, 4, MidpointRounding.AwayFromZero),
            ExpectedRWeightsJson = TrainedModelJson.WriteExpectedRModel(
                new ExpectedRModelPayload(Math.Round(ridge.Intercept, 6), expectedRWeights))
        };
    }

    private static LogisticModelTrainer.FitResult FitExpectedRHead(
        IReadOnlyList<TrainingTrial> train,
        double[][] trainX,
        double[] trainWeights,
        double lambda)
    {
        var y = train
            .Select(trade => Math.Clamp((double)trade.RealizedR, -2.0d, 3.0d))
            .ToArray();

        return LogisticModelTrainer.FitRidge(trainX, y, Math.Max(lambda, 8d), trainWeights);
    }

    private static double ApplyDeployedResidual(double priorProbability, double intercept, double rawPosterior)
    {
        var prior = Math.Clamp(priorProbability, 0.01d, 0.99d);
        var priorLogit = LogisticModelTrainer.Logit(prior);
        var calibratedPrior = LogisticModelTrainer.Sigmoid(priorLogit + intercept);
        var tilt = Math.Clamp(
            (rawPosterior - calibratedPrior) * (double)LearnedEdgeModel.BlendWeight,
            -(double)LearnedEdgeModel.MaximumTilt,
            (double)LearnedEdgeModel.MaximumTilt);

        return Math.Clamp(calibratedPrior + tilt, 0.05d, 0.95d);
    }

    /// <summary>
    /// Chooses the L2 strength on an inner chronological split of the training slice: the first
    /// <see cref="InnerTrainFraction"/> of the trades fit, the remainder grade, with the same
    /// forward-window purge between them. Returns the strongest regularisation when the inner
    /// slices are too thin to decide, which is the honest answer — never the setting that merely
    /// looks best on the trades that decide promotion.
    /// </summary>
    private static decimal SelectLambda(
        IReadOnlyList<TrainingTrial> train,
        double[][] trainX,
        double[] trainY,
        double[] trainWeights,
        double[] trainOffsets,
        int embargo)
    {
        var innerSplit = Math.Clamp(
            (int)Math.Floor(train.Count * (double)InnerTrainFraction),
            1,
            train.Count - 1);
        var innerValidationStart = train[innerSplit].EntryDate;

        var fitIndices = Enumerable
            .Range(0, innerSplit)
            .Where(index => WeekdaySessionsBetween(train[index].ExitDate, innerValidationStart) >= embargo)
            .ToArray();
        var gradeIndices = Enumerable.Range(innerSplit, train.Count - innerSplit).ToArray();

        if (fitIndices.Length < MinimumTrainingTrialsForFit || gradeIndices.Length < MinimumValidationTrials)
        {
            return LambdaGrid[^1];
        }

        decimal selected = LambdaGrid[^1];
        var bestBrier = double.PositiveInfinity;
        var bestLogLoss = double.PositiveInfinity;

        foreach (var lambda in LambdaGrid)
        {
            var fitted = LogisticModelTrainer.Fit(
                fitIndices.Select(index => trainX[index]).ToArray(),
                fitIndices.Select(index => trainY[index]).ToArray(),
                (double)lambda,
                sampleWeights: fitIndices.Select(index => trainWeights[index]).ToArray(),
                offsets: fitIndices.Select(index => trainOffsets[index]).ToArray());

            var probabilities = gradeIndices
                .Select(index => ApplyDeployedResidual(
                    (double)train[index].StructuralPrior,
                    fitted.Intercept,
                    LogisticModelTrainer.Predict(fitted, trainX[index], trainOffsets[index])))
                .ToArray();
            var labels = gradeIndices.Select(index => trainY[index]).ToArray();
            var brier = BrierScore(probabilities, labels);
            var logLoss = LogLoss(probabilities, labels);

            var improved = brier < bestBrier ||
                           (Math.Abs(brier - bestBrier) <= 1e-9 && logLoss < bestLogLoss);

            if (improved)
            {
                bestBrier = brier;
                bestLogLoss = logLoss;
                selected = lambda;
            }
        }

        return selected;
    }

    /// <summary>
    /// Share of the training slice used to choose the L2 strength; the rest grades the choice.
    /// </summary>
    public const decimal InnerTrainFraction = 0.80m;

    /// <summary>
    /// Stores an honest "not enough evidence" row: the neutral prior, zero weights and a
    /// failed gate. Live pricing keeps using the structural prior, but the terminal can now
    /// say exactly how much resolved data the trainer actually had.
    /// </summary>
    private static TrainedHorizonModel BuildPriorFallback(
        SignalHorizon horizon,
        IReadOnlyList<TrainingTrial> trials,
        DateTime nowUtc,
        int embargo)
    {
        var labels = trials.Select(trade => trade.Won ? 1d : 0d).ToArray();
        var wins = labels.Sum();
        var baseRate = (wins
                        + (double)(ProbabilisticEdgeService.NeutralPriorWinRate * ProbabilisticEdgeService.PriorSampleSize))
                       / (trials.Count + ProbabilisticEdgeService.PriorSampleSize);

        var probabilities = labels.Select(_ => baseRate).ToArray();
        var brier = trials.Count == 0 ? 0.25d : BrierScore(probabilities, labels);
        var logLoss = trials.Count == 0 ? Math.Log(2d) : LogLoss(probabilities, labels);
        var fallbackDate = trials.Count > 0 ? trials[0].EntryDate : DateOnly.FromDateTime(nowUtc);

        var weights = new Dictionary<string, double>(StringComparer.Ordinal);
        var stats = new Dictionary<string, FeatureStat>(StringComparer.Ordinal);

        foreach (var key in TrainedModelFeatures.Keys)
        {
            weights[key] = 0d;
            stats[key] = new FeatureStat(0d, 1d);
        }

        return new TrainedHorizonModel
        {
            Horizon = horizon,
            TrainedAtUtc = nowUtc,
            TrainStartDate = fallbackDate,
            TrainEndDate = trials.Count > 0 ? trials.Max(trade => trade.ExitDate) : fallbackDate,
            ValidationStartDate = trials.Count > 0 ? trials[^1].EntryDate : fallbackDate,
            ValidationEndDate = trials.Count > 0 ? trials[^1].ExitDate : fallbackDate,
            TrainSampleCount = 0,
            ValidationSampleCount = trials.Count,
            EmbargoBars = embargo,
            BaselineBrierScore = decimal.Round((decimal)brier, 6, MidpointRounding.AwayFromZero),
            TrainedBrierScore = decimal.Round((decimal)brier, 6, MidpointRounding.AwayFromZero),
            BaselineLogLoss = decimal.Round((decimal)logLoss, 6, MidpointRounding.AwayFromZero),
            TrainedLogLoss = decimal.Round((decimal)logLoss, 6, MidpointRounding.AwayFromZero),
            ValidationWinRate = decimal.Round(WinRate(trials), 4, MidpointRounding.AwayFromZero),
            ValidationExpectancyR = decimal.Round(ExpectancyR(trials), 4, MidpointRounding.AwayFromZero),
            ValidationProfitFactor = decimal.Round(ProfitFactor(trials), 4, MidpointRounding.AwayFromZero),
            OptimalKellyFractionMultiplier = trials.Count == 0
                ? NeutralKellyFraction
                : OptimalKelly(trials, trials.Select(_ => baseRate).ToArray()),
            Intercept = decimal.Round(
                (decimal)Math.Log(baseRate / (1d - baseRate)),
                6,
                MidpointRounding.AwayFromZero),
            WeightsJson = TrainedModelJson.WriteWeights(weights),
            FeatureStatsJson = TrainedModelJson.WriteStats(stats),
            IsActive = false
        };
    }

    /// <summary>
    /// Mean and sample standard deviation are fitted on the training slice only. Below
    /// <see cref="MinimumFeatureObservations"/> observations, near-constant features, binary
    /// features whose minority class has fewer than <see cref="MinimumFeatureObservations"/>
    /// rows, and features with <c>|r| &gt;= 0.95</c> against an earlier usable feature are all
    /// retired to neutral <c>(0, 1)</c> with zero weight so collinearity and OOD shocks are eliminated.
    /// </summary>
    private static (double[] Means, double[] Scales, int[] Observed) FitFeatureStats(
        IReadOnlyList<TrainingTrial> train,
        out bool[] usable)
    {
        var means = new double[TrainedModelFeatures.Length];
        var scales = new double[TrainedModelFeatures.Length];
        var counts = new int[TrainedModelFeatures.Length];
        usable = new bool[TrainedModelFeatures.Length];

        for (var index = 0; index < TrainedModelFeatures.Length; index++)
        {
            var observed = new List<double>(train.Count);

            foreach (var trade in train)
            {
                if (index < trade.Features.Length && trade.Features[index] is decimal value)
                {
                    observed.Add((double)value);
                }
            }

            counts[index] = observed.Count;

            if (observed.Count < MinimumFeatureObservations)
            {
                means[index] = 0d;
                scales[index] = 1d;
                continue;
            }

            var isBinary = observed.All(v => Math.Abs(v) < 1e-9d || Math.Abs(v - 1d) < 1e-9d);
            if (isBinary)
            {
                var ones = observed.Count(v => Math.Abs(v - 1d) < 1e-9d);
                var zeros = observed.Count - ones;
                if (Math.Min(ones, zeros) < MinimumFeatureObservations)
                {
                    means[index] = 0d;
                    scales[index] = 1d;
                    continue;
                }
            }

            var mean = observed.Average();
            var variance = observed.Sum(value => (value - mean) * (value - mean)) / (observed.Count - 1);
            var std = variance > 0d ? Math.Sqrt(variance) : 0d;

            if (std < 1e-6d)
            {
                means[index] = 0d;
                scales[index] = 1d;
                continue;
            }

            // Retire features that are >95% collinear with an already-kept earlier column.
            var redundant = false;
            for (var prev = 0; prev < index; prev++)
            {
                if (!usable[prev])
                {
                    continue;
                }

                if (Math.Abs(ComputePairwiseCorrelation(train, prev, index)) >= 0.95d)
                {
                    redundant = true;
                    break;
                }
            }

            if (redundant)
            {
                means[index] = 0d;
                scales[index] = 1d;
                continue;
            }

            means[index] = mean;
            scales[index] = std;
            usable[index] = true;
        }

        return (means, scales, counts);
    }

    private static double ComputePairwiseCorrelation(IReadOnlyList<TrainingTrial> rows, int colA, int colB)
    {
        var xs = new List<double>(rows.Count);
        var ys = new List<double>(rows.Count);

        foreach (var row in rows)
        {
            if (colA < row.Features.Length &&
                colB < row.Features.Length &&
                row.Features[colA] is decimal a &&
                row.Features[colB] is decimal b)
            {
                xs.Add((double)a);
                ys.Add((double)b);
            }
        }

        if (xs.Count < MinimumFeatureObservations)
        {
            return 0d;
        }

        var meanX = xs.Average();
        var meanY = ys.Average();
        var cov = 0d;
        var varX = 0d;
        var varY = 0d;

        for (var i = 0; i < xs.Count; i++)
        {
            var dx = xs[i] - meanX;
            var dy = ys[i] - meanY;
            cov += dx * dy;
            varX += dx * dx;
            varY += dy * dy;
        }

        var denom = Math.Sqrt(varX * varY);
        return denom > 1e-12d ? cov / denom : 0d;
    }

    /// <summary>
    /// Standardizes one trade. A missing input is mean-imputed on the training distribution,
    /// which lands at zero after scaling: the model abstains instead of guessing a level. A
    /// column the training slice did not observe enough to fit is zeroed outright, so the
    /// optimizer cannot spend a coefficient on it.
    /// </summary>
    private static double[] Standardize(decimal?[] features, double[] means, double[] scales, bool[] usable)
    {
        var row = new double[TrainedModelFeatures.Length];

        for (var index = 0; index < row.Length; index++)
        {
            row[index] = usable[index] && index < features.Length && features[index] is decimal value
                ? ((double)value - means[index]) / scales[index]
                : 0d;
        }

        return row;
    }

    private static double ShrunkBaseRate(IReadOnlyList<TrainingTrial> train)
    {
        var wins = train.Count(trade => trade.Won);

        return (wins + (double)(ProbabilisticEdgeService.NeutralPriorWinRate * ProbabilisticEdgeService.PriorSampleSize))
               / (train.Count + ProbabilisticEdgeService.PriorSampleSize);
    }

    private static double BrierScore(double[] probabilities, double[] labels)
    {
        if (probabilities.Length == 0 || probabilities.Length != labels.Length)
        {
            return 0.25d;
        }

        var sum = 0d;

        for (var index = 0; index < probabilities.Length; index++)
        {
            var difference = probabilities[index] - labels[index];
            sum += difference * difference;
        }

        return sum / probabilities.Length;
    }

    private static double LogLoss(double[] probabilities, double[] labels)
    {
        if (probabilities.Length == 0 || probabilities.Length != labels.Length)
        {
            return Math.Log(2d);
        }

        var sum = 0d;

        for (var index = 0; index < probabilities.Length; index++)
        {
            var probability = Math.Clamp(probabilities[index], 1e-6d, 1d - 1e-6d);
            sum += labels[index] > 0.5d
                ? -Math.Log(probability)
                : -Math.Log(1d - probability);
        }

        return sum / probabilities.Length;
    }

    private static decimal WinRate(IReadOnlyList<TrainingTrial> trials) =>
        trials.Count == 0
            ? 0m
            : (decimal)trials.Count(trade => trade.Won) / trials.Count;

    private static decimal ExpectancyR(IReadOnlyList<TrainingTrial> trials) =>
        trials.Count == 0
            ? 0m
            : trials.Sum(trade => trade.RealizedR) / trials.Count;

    private static decimal ProfitFactor(IReadOnlyList<TrainingTrial> trials)
    {
        var grossProfit = trials.Where(trade => trade.RealizedR > 0m).Sum(trade => trade.RealizedR);
        var grossLoss = Math.Abs(trials.Where(trade => trade.RealizedR < 0m).Sum(trade => trade.RealizedR));

        if (grossLoss > 0m)
        {
            return grossProfit / grossLoss;
        }

        return grossProfit > 0m ? 99m : 0m;
    }

    /// <summary>
    /// Scans the Kelly grid on the held-out trades, compounding them in exit order. For every
    /// trial <i>i</i> the model's own predicted probability and the friction-inclusive
    /// <c>(reward/risk)</c> give the full-Kelly fraction
    /// <c>f*_i = max(0, p_i - (1 - p_i) / b_i)</c>; only positive-EV setups are funded, and each
    /// one risks <c>clamp(c * f*_i, 0, MaxHeldOutStakeFraction)</c> of equity. The score rewards
    /// log growth but charges half the peak-to-trough drawdown, so a stake that only wins by
    /// taking a violent path is not selected.
    /// <para>
    /// The multiplier returned is <c>c</c> — the fraction of full Kelly — in the units
    /// <see cref="LearnedEdgeModel.KellyScale"/> rebases against the neutral 0.25x. It is
    /// therefore a sizing preference, not a per-trade risk figure: 0.25 means "stake a quarter
    /// of full Kelly", never "risk a quarter of the account".
    /// </para>
    /// </summary>
    /// <summary>
    /// Conditional win and loss payoff magnitudes measured strictly on the training slice so
    /// held-out funding decisions price scratch/expiry winners at what they actually pay.
    /// </summary>
    private static (decimal AvgWinR, decimal AvgLossR) ComputeConditionalPayoffs(IReadOnlyList<TrainingTrial> train)
    {
        var wins = train.Where(t => t.RealizedR > 0m).Select(t => t.RealizedR).ToList();
        var losses = train.Where(t => t.RealizedR <= 0m).Select(t => Math.Abs(t.RealizedR)).ToList();

        var avgWinR = wins.Count > 0 ? wins.Average() : 1.5m;
        var avgLossR = losses.Count > 0 ? Math.Max(0.1m, losses.Average()) : 1.0m;

        return (avgWinR, avgLossR);
    }

    private static decimal ComputeExpectedCalibrationError(double[] probabilities, double[] labels, int bins = 5)
    {
        if (probabilities.Length == 0 || probabilities.Length != labels.Length)
        {
            return 0m;
        }

        var ece = 0d;
        for (var b = 0; b < bins; b++)
        {
            var low = (double)b / bins;
            var high = (double)(b + 1) / bins;
            var sumPred = 0d;
            var sumActual = 0d;
            var count = 0;

            for (var i = 0; i < probabilities.Length; i++)
            {
                var p = probabilities[i];
                if (p >= low && (b == bins - 1 ? p <= high : p < high))
                {
                    sumPred += p;
                    sumActual += labels[i];
                    count++;
                }
            }

            if (count > 0)
            {
                ece += ((double)count / probabilities.Length) * Math.Abs((sumPred - sumActual) / count);
            }
        }

        return decimal.Round((decimal)ece, 6, MidpointRounding.AwayFromZero);
    }

    private static decimal OptimalKelly(
        IReadOnlyList<TrainingTrial> validation,
        double[] probabilities,
        decimal conditionalWinR = 0m,
        decimal conditionalLossR = 1m)
    {
        if (validation.Count == 0 || probabilities.Length != validation.Count)
        {
            return NeutralKellyFraction;
        }

        var ordered = validation
            .Select((trade, index) => (Trade: trade, Probability: probabilities[index]))
            .OrderBy(entry => entry.Trade.ExitDate)
            .ToList();

        var funded = ordered
            .Select(entry =>
            {
                var probability = entry.Probability;
                var rawRr = (double)entry.Trade.NetRiskReward;
                var winPayoff = conditionalWinR > 0m ? Math.Min(rawRr, (double)conditionalWinR) : rawRr;
                var lossPayoff = conditionalLossR > 0m ? (double)conditionalLossR : 1d;
                var rewardRisk = lossPayoff > 0d ? winPayoff / lossPayoff : winPayoff;
                var expectedValue = (probability * winPayoff) - ((1d - probability) * lossPayoff);
                var fullKelly = rewardRisk > 0d
                    ? Math.Max(0d, probability - ((1d - probability) / rewardRisk))
                    : 0d;

                return (entry.Trade, ExpectedValue: expectedValue, FullKelly: fullKelly);
            })
            .Where(entry => entry.ExpectedValue > 0d && entry.FullKelly > 0d)
            .ToList();

        if (funded.Count == 0)
        {
            return NeutralKellyFraction;
        }

        var bestFraction = NeutralKellyFraction;
        var bestScore = double.MinValue;

        foreach (var fraction in KellyGrid)
        {
            var equity = 1d;
            var peak = 1d;
            var maxDrawdown = 0d;

            foreach (var (trade, _, fullKelly) in funded)
            {
                var stake = Math.Clamp(
                    (double)fraction * fullKelly,
                    0d,
                    (double)MaxHeldOutStakeFraction);

                equity *= Math.Max(0.01d, 1d + (stake * (double)trade.RealizedR));
                peak = Math.Max(peak, equity);
                maxDrawdown = Math.Max(maxDrawdown, (peak - equity) / peak);
            }

            var logGrowth = Math.Log(Math.Max(equity, 1e-9d)) / funded.Count;
            var score = logGrowth - (0.5d * maxDrawdown);

            if (score > bestScore)
            {
                bestScore = score;
                bestFraction = fraction;
            }
        }

        return bestFraction;
    }

    /// <summary>
    /// Mean realized R of the held-out trades the model would have funded using training-slice
    /// conditional win/loss payoffs instead of assuming every winner hits the full target.
    /// </summary>
    private static decimal ComputePolicyExpectancyR(
        IReadOnlyList<TrainingTrial> validation,
        double[] probabilities,
        decimal conditionalWinR = 0m,
        decimal conditionalLossR = 1m)
    {
        if (validation.Count == 0 || probabilities.Length != validation.Count)
        {
            return 0m;
        }

        var funded = new List<decimal>(validation.Count);

        for (var index = 0; index < validation.Count; index++)
        {
            var rewardRisk = validation[index].NetRiskReward;

            if (rewardRisk <= 0m)
            {
                continue;
            }

            var probability = (decimal)probabilities[index];
            var winPayoff = conditionalWinR > 0m ? Math.Min(rewardRisk, conditionalWinR) : rewardRisk;
            var lossPayoff = conditionalLossR > 0m ? conditionalLossR : 1m;
            var expectedValue = (probability * winPayoff) - ((1m - probability) * lossPayoff);

            if (expectedValue > 0m)
            {
                funded.Add(validation[index].RealizedR);
            }
        }

        return funded.Count == 0
            ? 0m
            : decimal.Round(funded.Sum() / funded.Count, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Per-trial fitting weight for binary probability estimation:
    /// <c>1 / sqrt(signals on the same entry date)</c> normalized to mean 1, so crowded
    /// market-wide sessions do not outvote idiosyncratic setups without biasing predicted
    /// win probabilities by payoff magnitude.
    /// </summary>
    private static double[] ComputeSampleWeights(IReadOnlyList<TrainingTrial> trials)
    {
        var weights = new double[trials.Count];
        var perDate = trials
            .GroupBy(trade => trade.EntryDate)
            .ToDictionary(group => group.Key, group => group.Count());

        for (var index = 0; index < trials.Count; index++)
        {
            weights[index] = 1d / Math.Sqrt(perDate[trials[index].EntryDate]);
        }

        var mean = weights.Average();
        if (mean <= 0d)
        {
            return weights.Select(_ => 1d).ToArray();
        }

        for (var index = 0; index < weights.Length; index++)
        {
            weights[index] /= mean;
        }

        return weights;
    }

    /// <summary>
    /// Trading sessions between two dates, holidays excluded through
    /// <see cref="PseTradingSessionRules"/>. Weekends alone under-counts the embargo around
    /// Holy Week and the Christmas break, which is exactly where the YEAR book's 126-session
    /// purge is thinnest.
    /// </summary>
    private static int WeekdaySessionsBetween(DateOnly fromExclusive, DateOnly toExclusive) =>
        PseTradingSessionRules.TradingSessionsBetween(fromExclusive, toExclusive);


    /// <summary>
    /// Causal PSEi regime: the 50- and 200-session averages are recomputed from the index
    /// prefix ending on each date, so the gate a historical session is judged against uses only
    /// what the desk could have seen that afternoon. The live feed's own
    /// <see cref="MarketDataBatch.MarketRegime"/> is today's reading and would leak the future
    /// into a four-year replay.
    /// </summary>
    private sealed class CausalIndexRegime
    {
        private readonly List<(DateOnly Date, MarketRegime? Regime, bool IsBearish)> _readings;

        private CausalIndexRegime(List<(DateOnly Date, MarketRegime? Regime, bool IsBearish)> readings) =>
            _readings = readings;

        public static CausalIndexRegime Build(IReadOnlyList<OhlcvBar> indexBars)
        {
            var readings = new List<(DateOnly, MarketRegime?, bool)>(indexBars.Count);
            var closes = new List<decimal>(indexBars.Count);

            foreach (var bar in indexBars.OrderBy(entry => entry.Date))
            {
                closes.Add(bar.Close);

                var sma50 = QuantitativeFilterService.ComputeSma(closes, QuantitativeFilterService.SmaShortPeriod);
                var sma200 = QuantitativeFilterService.ComputeSma(closes, QuantitativeFilterService.SmaLongPeriod);

                if (sma50 is not decimal shortAverage || sma200 is not decimal longAverage)
                {
                    // Not enough index history yet: the regime is unknown and the gate stays open,
                    // which is the same conservative default a live request without a regime uses.
                    readings.Add((bar.Date, null, false));
                    continue;
                }

                var regime = bar.Close >= shortAverage && bar.Close >= longAverage
                    ? MarketRegime.BULLISH
                    : bar.Close < shortAverage && bar.Close < longAverage
                        ? MarketRegime.BEARISH
                        : MarketRegime.NEUTRAL;

                readings.Add((bar.Date, regime, regime == MarketRegime.BEARISH));
            }

            return new CausalIndexRegime(readings);
        }

        /// <summary>
        /// True when the last index close on or before <paramref name="sessionDate"/> was under
        /// both its 50- and 200-session average. Unknown history is never treated as bearish.
        /// </summary>
        public bool IsBearishAt(DateOnly sessionDate) =>
            TryRead(sessionDate)?.IsBearish == true;

        /// <summary>The causal regime in force at that session, or null when the index is unknown.</summary>
        public MarketRegime? RegimeAt(DateOnly sessionDate) => TryRead(sessionDate)?.Regime;

        private (DateOnly Date, MarketRegime? Regime, bool IsBearish)? TryRead(DateOnly sessionDate)
        {
            (DateOnly Date, MarketRegime? Regime, bool IsBearish)? found = null;

            foreach (var reading in _readings)
            {
                if (reading.Date > sessionDate)
                {
                    break;
                }

                found = reading;
            }

            return found;
        }
    }

    /// <summary>One resolved historical trade with the factor snapshot taken at its entry.</summary>
    internal sealed record TrainingTrial(
        string Ticker,
        DateOnly EntryDate,
        DateOnly ExitDate,
        bool Won,
        decimal RealizedR,
        decimal NetRiskReward,
        decimal StructuralPrior,
        decimal?[] Features);

    /// <summary>
    /// The graded outcome of one simulated session: the tick-grid plan it was priced on, the
    /// friction-inclusive reward/risk that plan offered, and the effective round-trip rate that
    /// produced <see cref="RealizedR"/>.
    /// </summary>
    internal readonly record struct TrainingOutcome(
        DateOnly ExitDate,
        bool Won,
        decimal RealizedR,
        decimal PlanEntry,
        decimal StopLoss,
        decimal Target,
        decimal NetRiskReward,
        decimal FeeRate);

    private static decimal?[] BuildCausalEmpiricalWinRates(
        IReadOnlyList<OhlcvBar> bars,
        decimal?[] sma50,
        decimal?[] atr14,
        HorizonProfile profile)
    {
        var rates = new decimal?[bars.Count];
        if (bars.Count < ProbabilisticEdgeService.MinimumHistoryBars)
        {
            return rates;
        }

        var stopMultiple = profile.AtrStopMultiplier > 0m ? profile.AtrStopMultiplier : ProbabilisticEdgeService.StopAtrMultiple;
        var targetMultiple = profile.AtrTargetMultiplier > 0m ? profile.AtrTargetMultiplier : ProbabilisticEdgeService.TargetAtrMultiple;
        var barrierWindow = Math.Max(1, profile.ForwardWindowBars);

        var knownTrials = new int[bars.Count];
        var knownWins = new int[bars.Count];

        for (var i = 50; i + barrierWindow < bars.Count; i++)
        {
            if (atr14[i] is not decimal atrValue || atrValue <= 0m)
            {
                continue;
            }

            var entry = bars[i].Close;
            if (entry <= 0m || sma50[i] is not decimal average || entry <= average)
            {
                continue;
            }

            var stop = entry - (stopMultiple * atrValue);
            var target = entry + (targetMultiple * atrValue);
            if (stop <= 0m || !PseBoardLotService.IsTradablePrice(entry))
            {
                continue;
            }

            var tradeDate = bars[i].Date;
            var feeRate = PseBoardLotService.RoundTripFeeRateOn(tradeDate);
            var netRisk = PseBoardLotService.ComputeNetRiskPerShare(entry, stop, feeRate);
            if (netRisk <= 0m)
            {
                continue;
            }

            var (buyRate, sellRate) = PseBoardLotService.SplitRoundTripFee(feeRate, tradeDate);
            decimal? realizedR = null;
            var resolvedBarIndex = i + barrierWindow;

            for (var forward = i + 1; forward <= i + barrierWindow; forward++)
            {
                var bar = bars[forward];

                if (PseBoardLotService.ResolveStopFillPrice(stop, bar.Open, bar.Low) is decimal stopFill)
                {
                    realizedR = ((stopFill * (1m - sellRate)) - (entry * (1m + buyRate))) / netRisk;
                    resolvedBarIndex = forward;
                    break;
                }

                if (bar.High >= target)
                {
                    realizedR = ((target * (1m - sellRate)) - (entry * (1m + buyRate))) / netRisk;
                    resolvedBarIndex = forward;
                    break;
                }
            }

            if (realizedR is null)
            {
                var expiryClose = bars[i + barrierWindow].Close;
                realizedR = ((expiryClose * (1m - sellRate)) - (entry * (1m + buyRate))) / netRisk;
            }

            knownTrials[resolvedBarIndex]++;
            if (realizedR > 0m)
            {
                knownWins[resolvedBarIndex]++;
            }
        }

        var cumulativeTrials = 0;
        var cumulativeWins = 0;

        for (var index = 0; index < bars.Count; index++)
        {
            cumulativeTrials += knownTrials[index];
            cumulativeWins += knownWins[index];

            if (index + 1 >= ProbabilisticEdgeService.MinimumHistoryBars && cumulativeTrials > 0)
            {
                var shrunk = (cumulativeWins + (ProbabilisticEdgeService.NeutralPriorWinRate * ProbabilisticEdgeService.PriorSampleSize))
                             / (cumulativeTrials + ProbabilisticEdgeService.PriorSampleSize);
                rates[index] = decimal.Round(shrunk, 4, MidpointRounding.AwayFromZero);
            }
        }

        return rates;
    }

    private sealed record FitChoice(
        LogisticModelTrainer.FitResult Fitted,
        decimal Lambda,
        double Brier,
        double LogLoss,
        double[] ValidationProbabilities);

    private void LogFit(TrainedHorizonModel model) =>
        _logger?.LogInformation(
            "Trained the {Horizon} money-manager model: {Train} train / {Validation} validation trades, " +
            "Brier {TrainedBrier} vs {BaselineBrier} baseline, active {Active}.",
            model.Horizon,
            model.TrainSampleCount,
            model.ValidationSampleCount,
            model.TrainedBrierScore,
            model.BaselineBrierScore,
            model.IsActive);
}
