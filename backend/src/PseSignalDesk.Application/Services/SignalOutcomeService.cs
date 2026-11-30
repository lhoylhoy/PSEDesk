using PseSignalDesk.Application.Interfaces;
using PseSignalDesk.Application.Models;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;

namespace PseSignalDesk.Application.Services;

/// <summary>
/// Forward-outcome ledger. It grades every open pick against the real OHLC sessions
/// that followed its run date, then aggregates those grades into a calibration
/// scorecard. Nothing here is model-authored: the scorecard is the desk grading itself.
/// </summary>
public sealed class SignalOutcomeService
{
    private readonly ISignalRepository _repository;

    public SignalOutcomeService(ISignalRepository repository)
    {
        _repository = repository;
    }

    /// <summary>
    /// Resolves every open pick that now has enough forward history. Called after fresh
    /// market data is persisted, so today's session grades yesterday's and last week's
    /// picks without a separate job.
    /// </summary>
    public async Task<int> ResolveOpenSignalsAsync(
        SignalHorizon? horizon = null,
        CancellationToken cancellationToken = default)
    {
        var runs = await _repository.GetAllRunsAsync(horizon, cancellationToken);
        var open = runs
            .SelectMany(run => run.Items
                .Where(item => item.OutcomeStatus == SignalOutcomeStatus.OPEN)
                .Select(item => (Run: run, Item: item)))
            .ToList();

        if (open.Count == 0)
        {
            return 0;
        }

        var earliest = open.Min(entry => entry.Run.RunDate);
        var metrics = await _repository.GetMetricsRangeAsync(earliest, cancellationToken);

        var seriesByTicker = metrics
            .GroupBy(metric => metric.Ticker, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<StockDailyMetric>)group.OrderBy(metric => metric.TradeDate).ToList(),
                StringComparer.OrdinalIgnoreCase);

        var resolved = new List<SignalItem>();

        foreach (var (run, item) in open)
        {
            if (!seriesByTicker.TryGetValue(item.Ticker, out var series))
            {
                continue;
            }

            var forward = series
                .Where(metric => metric.TradeDate > run.RunDate)
                .ToList();

            var profile = HorizonProfile.For(run.Horizon);

            if (ResolveItem(
                    item,
                    forward,
                    profile.ForwardWindowBars,
                    maxEntryWaitBars: profile.MaxEntryWaitBars,
                    useSma50Trail: profile.UsesSma50Trail))
            {
                resolved.Add(item);
            }
        }

        if (resolved.Count == 0)
        {
            return 0;
        }

        await _repository.UpdateResolvedOutcomesAsync(resolved, cancellationToken);
        return resolved.Count;
    }

    /// <summary>
    /// Grades one pick against its forward sessions. Returns true when the item changed.
    /// The entry is a limit order, so nothing is graded until the tape actually trades at or
    /// through it. Once filled, the stop is checked before the target on every bar: with daily
    /// OHLC a session that touched both cannot be ordered, and the conservative accounting
    /// assumes the loss filled first.
    /// </summary>
    public static bool ResolveItem(
        SignalItem item,
        IReadOnlyList<StockDailyMetric> forwardSessions,
        int forwardWindowBars,
        int? maxEntryWaitBars = null,
        bool useSma50Trail = false)
    {
        if (item.TargetPrice <= item.EntryPrice ||
            item.StopLoss >= item.EntryPrice ||
            forwardSessions.Count == 0 ||
            forwardWindowBars <= 0)
        {
            return false;
        }

        var netRiskPerShare = PseBoardLotService.ComputeNetRiskPerShare(item.EntryPrice, item.StopLoss);
        if (netRiskPerShare <= 0m)
        {
            return false;
        }

        var window = forwardSessions
            .OrderBy(metric => metric.TradeDate)
            .Take(forwardWindowBars)
            .ToList();

        // No fill, no position: the limit entry is only valid during the entry-wait window.
        var entryWaitLimit = Math.Clamp(maxEntryWaitBars ?? forwardWindowBars, 1, forwardWindowBars);
        var entryScanLimit = Math.Min(window.Count, entryWaitLimit);
        var entryIndex = -1;
        for (var index = 0; index < entryScanLimit; index++)
        {
            var sessionLow = window[index].LowPrice ?? window[index].ClosePrice;

            if (sessionLow <= item.EntryPrice)
            {
                entryIndex = index;
                break;
            }
        }

        if (entryIndex < 0)
        {
            // The order is still working while the entry-wait window is open.
            if (window.Count < entryWaitLimit)
            {
                return false;
            }

            // The entry-wait window elapsed without a print at the entry price: nothing was bought,
            // so there is no realized R to book. Counting a crash-back months later as a fill
            // would poison the ledger.
            ApplyResolution(
                item,
                SignalOutcomeStatus.UNFILLED,
                window[entryWaitLimit - 1].TradeDate,
                exitPrice: null,
                realizedNetR: null,
                barsHeld: entryWaitLimit);

            return true;
        }

        var entrySessionDate = window[entryIndex].TradeDate;
        netRiskPerShare = PseBoardLotService.ComputeNetRiskPerShare(
            item.EntryPrice,
            item.StopLoss,
            PseBoardLotService.RoundTripFeeRateOn(entrySessionDate));
        if (netRiskPerShare <= 0m)
        {
            return false;
        }

        var breakEvenStop = PseBoardLotService.ComputeBreakEvenStopPrice(item.EntryPrice);
        var currentStop = item.StopLoss;

        for (var index = entryIndex; index < window.Count; index++)
        {
            var session = window[index];
            var high = session.HighPrice ?? session.ClosePrice;
            var low = session.LowPrice ?? session.ClosePrice;

            // On bars after the fill bar, an overnight gap through the stop fills at the open; on
            // the fill bar itself only a session that opened above entry can gap through the stop
            // after filling the limit order, whereas an open already below entry keeps the resting stop.
            decimal? stopFill;
            if (index > entryIndex || (session.OpenPrice is decimal open && open > item.EntryPrice))
            {
                stopFill = PseBoardLotService.ResolveStopFillPrice(
                    currentStop,
                    session.OpenPrice ?? session.ClosePrice,
                    low);
            }
            else
            {
                stopFill = low <= currentStop ? currentStop : null;
            }

            if (stopFill is decimal stopExitPrice)
            {
                var stopR = NetRealizedR(item.EntryPrice, stopExitPrice, netRiskPerShare, session.TradeDate);
                ApplyResolution(
                    item,
                    stopR > 0m ? SignalOutcomeStatus.EXPIRED_WIN : SignalOutcomeStatus.LOSS_STOP,
                    session.TradeDate,
                    stopExitPrice,
                    stopR,
                    index + 1);
                return true;
            }

            // The fill bar cannot also bank the target: the entry only exists because price
            // traded down to it, so a high above the target in that same session is not this
            // trade's profit.
            if (index > entryIndex && high >= item.TargetPrice)
            {
                ApplyResolution(
                    item,
                    SignalOutcomeStatus.WIN_TARGET,
                    session.TradeDate,
                    item.TargetPrice,
                    NetRealizedR(item.EntryPrice, item.TargetPrice, netRiskPerShare, session.TradeDate),
                    index + 1);
                return true;
            }

            // Managed exit ladder parity with the trainer, backtester and blotter: at +1R ratchet
            // the stop to the fee-paid break-even tick, and at +1.5R trail behind EMA20 (DAY/WEEK)
            // or SMA50 (MONTH/YEAR).
            var unrealizedR = NetRealizedR(item.EntryPrice, session.ClosePrice, netRiskPerShare, session.TradeDate);
            if (unrealizedR >= 1.0m && currentStop < breakEvenStop && breakEvenStop < item.TargetPrice)
            {
                currentStop = breakEvenStop;
            }

            var trailAnchor = useSma50Trail ? session.Sma50 : session.Ema20;
            if (unrealizedR >= 1.5m && trailAnchor > 0m)
            {
                var trailed = PseBoardLotService.RoundToValidTick(trailAnchor);
                if (trailed > currentStop && trailed < item.TargetPrice)
                {
                    currentStop = trailed;
                }
            }
        }

        // The horizon has not elapsed yet: the pick stays OPEN and is graded again after
        // the next session arrives.
        if (window.Count < forwardWindowBars)
        {
            return false;
        }

        var last = window[^1];
        var expiryR = NetRealizedR(item.EntryPrice, last.ClosePrice, netRiskPerShare, last.TradeDate);

        ApplyResolution(
            item,
            expiryR > 0m ? SignalOutcomeStatus.EXPIRED_WIN : SignalOutcomeStatus.EXPIRED_LOSS,
            last.TradeDate,
            last.ClosePrice,
            expiryR,
            window.Count);

        return true;
    }

    private static void ApplyResolution(
        SignalItem item,
        SignalOutcomeStatus status,
        DateOnly outcomeDate,
        decimal? exitPrice,
        decimal? realizedNetR,
        int barsHeld)
    {
        item.OutcomeStatus = status;
        item.OutcomeDate = outcomeDate;
        item.OutcomeExitPrice = exitPrice;
        item.RealizedNetR = realizedNetR;
        item.BarsHeld = barsHeld;
    }

    /// <summary>
    /// Realized result in R: the fee-adjusted per-share move divided by the fee-adjusted
    /// risk per share. A clean stop is about -1.0R and a clean target is the net R:R. Each leg is
    /// charged its own rate — commission and VAT on the buy, plus the 0.10% stock transaction tax
    /// on the sell — because the sell leg is roughly four times the buy leg.
    /// </summary>
    private static decimal NetRealizedR(
        decimal entry,
        decimal exit,
        decimal netRiskPerShare,
        DateOnly? exitDate = null)
    {
        if (entry <= 0m || exit <= 0m)
        {
            return 0m;
        }

        var netPerShare = (exit - entry) -
                          (entry * PseBoardLotService.BuyLegFeeRate) -
                          (exit * PseBoardLotService.SellLegFeeRateOn(exitDate));

        return decimal.Round(netPerShare / netRiskPerShare, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Aggregates the ledger into a scorecard for one horizon: realized win rate,
    /// expectancy, profit factor, Brier calibration and the TRADE / SMALL_SIZE /
    /// WATCH_ONLY breakdown. Picks that are still OPEN are counted but excluded from
    /// the statistics, so an early scorecard never pretends to be a track record. Picks without a
    /// stored forecast (rows persisted before the odds migration) count toward realized performance
    /// but are excluded from the Brier score and the calibration buckets.
    /// </summary>
    public async Task<SignalScorecardDto> BuildScorecardAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken = default)
    {
        var runs = await _repository.GetAllRunsAsync(horizon, cancellationToken);
        var entries = runs
            .SelectMany(run => run.Items.Select(item => (Run: run, Item: item)))
            .ToList();

        var resolved = entries
            .Where(entry => entry.Item.OutcomeStatus != SignalOutcomeStatus.OPEN &&
                            entry.Item.RealizedNetR is decimal)
            .ToList();

        // Only genuinely live picks are "still open". An UNFILLED pick is neither resolved nor
        // open: no position was ever held, so it carries no realized R and must not be counted as
        // an open trade or as a loss.
        var openCount = entries.Count(entry => entry.Item.OutcomeStatus == SignalOutcomeStatus.OPEN);
        var realizedR = resolved.Select(entry => entry.Item.RealizedNetR!.Value).ToList();
        var wins = resolved
            .Where(entry => entry.Item.OutcomeStatus is SignalOutcomeStatus.WIN_TARGET or SignalOutcomeStatus.EXPIRED_WIN)
            .ToList();

        var winRate = resolved.Count == 0
            ? 0m
            : decimal.Round((decimal)wins.Count / resolved.Count, 4, MidpointRounding.AwayFromZero);

        var averageR = realizedR.Count == 0
            ? 0m
            : decimal.Round(realizedR.Average(), 4, MidpointRounding.AwayFromZero);

        var profitFactor = ProfitFactorOf(resolved);

        // Rows persisted before the odds migration carry no forecast at all, so grading their
        // `WinProbability` (0) against the realized result would punish the desk for a number it
        // never produced. They stay in the realized performance stats — their R is real — but they
        // are excluded from the Brier score and the calibration buckets.
        var forecasted = resolved
            .Where(entry => entry.Item.WinProbability > 0m)
            .ToList();

        var brier = BrierScoreOf(forecasted);

        var calibration = new List<CalibrationBucketDto>(5);
        for (var bucket = 0; bucket < 5; bucket++)
        {
            var low = bucket * 0.20m;
            var high = low + 0.20m;
            var members = forecasted
                .Where(entry =>
                {
                    var probability = entry.Item.WinProbability;
                    return probability >= low && (bucket == 4 ? probability <= high : probability < high);
                })
                .ToList();

            if (members.Count == 0)
            {
                continue;
            }

            var predicted = members.Average(entry => entry.Item.WinProbability);
            var actualWins = members.Count(entry =>
                entry.Item.OutcomeStatus is SignalOutcomeStatus.WIN_TARGET or SignalOutcomeStatus.EXPIRED_WIN);

            calibration.Add(new CalibrationBucketDto(
                $"{bucket * 20}-{(bucket + 1) * 20}%",
                decimal.Round(predicted * 100m, 1, MidpointRounding.AwayFromZero),
                decimal.Round((decimal)actualWins / members.Count * 100m, 1, MidpointRounding.AwayFromZero),
                members.Count));
        }



        var verdicts = new List<VerdictBreakdownDto>();
        foreach (var verdict in Enum.GetValues<EdgeVerdict>())
        {
            var group = entries.Where(entry => entry.Item.EdgeVerdict == verdict).ToList();
            var groupResolved = group.Where(entry => entry.Item.RealizedNetR is decimal).ToList();
            var groupWins = groupResolved.Count(entry =>
                entry.Item.OutcomeStatus is SignalOutcomeStatus.WIN_TARGET or SignalOutcomeStatus.EXPIRED_WIN);
            var groupR = groupResolved.Select(entry => entry.Item.RealizedNetR!.Value).ToList();

            verdicts.Add(new VerdictBreakdownDto(
                verdict.ToString(),
                group.Count,
                groupResolved.Count,
                groupResolved.Count == 0
                    ? 0m
                    : decimal.Round((decimal)groupWins / groupResolved.Count, 4, MidpointRounding.AwayFromZero),
                groupR.Count == 0
                    ? 0m
                    : decimal.Round(groupR.Average(), 4, MidpointRounding.AwayFromZero),
                decimal.Round(groupR.Sum(), 4, MidpointRounding.AwayFromZero),
                BrierScoreOf(groupResolved.Where(entry => entry.Item.WinProbability > 0m).ToList())));
        }

        // The endorsed subset: what the desk actually told the reader to take. Everything above is
        // measured over all picks, and a WATCH_ONLY pick is negative-expectancy by construction, so
        // its outcome says nothing about whether following the desk pays.
        var endorsed = entries
            .Where(entry => entry.Item.EdgeVerdict != EdgeVerdict.WATCH_ONLY)
            .ToList();
        var endorsedResolved = endorsed
            .Where(entry => entry.Item.OutcomeStatus != SignalOutcomeStatus.OPEN &&
                            entry.Item.RealizedNetR is decimal)
            .ToList();
        var endorsedForecasted = endorsedResolved
            .Where(entry => entry.Item.WinProbability > 0m)
            .ToList();

        var actionableRecord = endorsedResolved.Count == 0
            ? null
            : new ActionableRecordDto(
                endorsed.Count,
                endorsedResolved.Count,
                WinRateOf(endorsedResolved),
                AverageRealizedROf(endorsedResolved),
                decimal.Round(
                    endorsedResolved.Sum(entry => entry.Item.RealizedNetR!.Value),
                    4,
                    MidpointRounding.AwayFromZero),
                ProfitFactorOf(endorsedResolved),
                endorsedForecasted.Count,
                BrierScoreOf(endorsedForecasted));

        var recentResolved = resolved
            .OrderByDescending(entry => entry.Item.OutcomeDate ?? entry.Run.RunDate)
            .ThenByDescending(entry => entry.Run.RunDate)
            .ThenBy(entry => entry.Item.Ticker, StringComparer.Ordinal)
            .Take(25)
            .Select(entry => new ResolvedSignalDto(
                entry.Item.Ticker,
                entry.Run.RunDate,
                entry.Run.Horizon.ToString(),
                entry.Item.EdgeVerdict.ToString(),
                entry.Item.WinProbability,
                entry.Item.ExpectedValueR,
                entry.Item.OutcomeStatus.ToString(),
                entry.Item.OutcomeDate,
                entry.Item.EntryPrice,
                entry.Item.StopLoss,
                entry.Item.TargetPrice,
                entry.Item.OutcomeExitPrice,
                entry.Item.RealizedNetR,
                entry.Item.BarsHeld))
            .ToList();

        return new SignalScorecardDto(
            horizon.ToString(),
            entries.Count,
            resolved.Count,
            openCount,
            winRate,
            averageR,
            averageR,
            profitFactor,
            brier,
            calibration,
            verdicts,
            recentResolved,
            BuildRankingQuality(runs, resolved),
            actionableRecord);
    }

    /// <summary>
    /// The model-versus-screen read. Two questions only: does the model's order agree with the
    /// quant table it was handed (Spearman over the picks it actually made), and did the model's
    /// top three pay better than the screen's top three among those same picks? The second is
    /// only answerable when the model picked any quant top-three name, which is itself the
    /// interesting fact. Picks stored before the quant columns existed are excluded, so the
    /// comparison never mixes definitions.
    /// </summary>
    private static RankingQualityDto? BuildRankingQuality(
        IReadOnlyList<SignalRun> runs,
        IReadOnlyList<(SignalRun Run, SignalItem Item)> resolved)
    {
        var picksWithQuantRank = runs.Sum(run => run.Items.Count(item => item.QuantRank.HasValue));

        if (picksWithQuantRank == 0)
        {
            return null;
        }

        // A correlation needs at least three observed pairs to mean anything.
        var measuredRuns = runs
            .Select(run => run.Items.Where(item => item.QuantRank.HasValue).ToList())
            .Where(items => items.Count >= 3)
            .ToList();

        var rhos = measuredRuns.Select(SpearmanAgainstQuantOrder).ToList();

        var modelTop3 = resolved.Where(entry => entry.Item.Rank <= 3).ToList();
        var quantTop3 = resolved
            .Where(entry => entry.Item.QuantRank is >= 1 and <= 3)
            .ToList();

        return new RankingQualityDto(
            measuredRuns.Count,
            picksWithQuantRank,
            rhos.Count == 0
                ? null
                : decimal.Round(rhos.Average(), 4, MidpointRounding.AwayFromZero),
            modelTop3.Count,
            WinRateOf(modelTop3),
            AverageRealizedROf(modelTop3),
            quantTop3.Count,
            WinRateOf(quantTop3),
            AverageRealizedROf(quantTop3));
    }

    /// <summary>
    /// Spearman's rho between the model's order (stored rank 1..n) and the screen's order,
    /// re-ranked 1..n within the picks the model actually made. Re-ranking is what keeps the
    /// coefficient a real correlation: comparing a pick's model rank with its position in the
    /// full 25-name candidate table would produce values outside [-1, 1].
    /// </summary>
    private static decimal SpearmanAgainstQuantOrder(IReadOnlyList<SignalItem> items)
    {
        var quantOrder = items
            .OrderBy(item => item.QuantRank!.Value)
            .ThenBy(item => item.Ticker, StringComparer.Ordinal)
            .Select((item, index) => (item.Ticker, Position: index + 1))
            .ToDictionary(entry => entry.Ticker, entry => entry.Position, StringComparer.OrdinalIgnoreCase);

        var squaredDifferences = items.Sum(item =>
        {
            var difference = item.Rank - quantOrder[item.Ticker];
            return (decimal)(difference * difference);
        });

        var n = items.Count;
        var rho = 1m - (6m * squaredDifferences) / (n * ((decimal)n * n - 1m));

        return decimal.Round(rho, 4, MidpointRounding.AwayFromZero);
    }

    private static decimal WinRateOf(IReadOnlyList<(SignalRun Run, SignalItem Item)> picks)
    {
        if (picks.Count == 0)
        {
            return 0m;
        }

        var wins = picks.Count(entry =>
            entry.Item.OutcomeStatus is SignalOutcomeStatus.WIN_TARGET or SignalOutcomeStatus.EXPIRED_WIN);

        return decimal.Round((decimal)wins / picks.Count, 4, MidpointRounding.AwayFromZero);
    }

    private static decimal AverageRealizedROf(IReadOnlyList<(SignalRun Run, SignalItem Item)> picks)
    {
        var values = picks
            .Where(entry => entry.Item.RealizedNetR is decimal)
            .Select(entry => entry.Item.RealizedNetR!.Value)
            .ToList();

        return values.Count == 0
            ? 0m
            : decimal.Round(values.Average(), 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Realized R from winners divided by realized R from losers, rounded to two places. A sample with
    /// losses and no wins reports 0; a sample with wins and no losses reports the 99 cap the scorecard
    /// has always published instead of dividing by zero. Only graded picks with a realized R are passed
    /// in, so the divisors are never empty.
    /// </summary>
    private static decimal ProfitFactorOf(IReadOnlyList<(SignalRun Run, SignalItem Item)> picks)
    {
        var values = picks
            .Where(entry => entry.Item.RealizedNetR is decimal)
            .Select(entry => entry.Item.RealizedNetR!.Value)
            .ToList();

        if (values.Count == 0)
        {
            return 0m;
        }

        var grossWin = values.Where(r => r > 0m).Sum();
        var grossLoss = Math.Abs(values.Where(r => r < 0m).Sum());

        return grossLoss == 0m
            ? (grossWin > 0m ? 99m : 0m)
            : decimal.Round(grossWin / grossLoss, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Mean squared error of the forecast win probability against the realized 0/1 outcome. 0.25 is
    /// the score of a permanent 50/50 guess, so anything below it means the forecast carries
    /// information. An empty sample reports 0 because nothing forecasted has been graded yet, which
    /// every caller renders as "—" rather than as a flattering perfect score.
    /// </summary>
    private static decimal BrierScoreOf(IReadOnlyList<(SignalRun Run, SignalItem Item)> forecasted)
    {
        if (forecasted.Count == 0)
        {
            return 0m;
        }

        var sum = 0m;
        foreach (var entry in forecasted)
        {
            var outcome = entry.Item.OutcomeStatus is SignalOutcomeStatus.WIN_TARGET or SignalOutcomeStatus.EXPIRED_WIN
                ? 1m
                : 0m;
            var difference = entry.Item.WinProbability - outcome;
            sum += difference * difference;
        }

        return decimal.Round(sum / forecasted.Count, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>Minimum graded forecasts before the ledger may nudge the live odds.</summary>
    public const int MinimumCalibrationSamples = 20;

    /// <summary>
    /// The live drift governor's read on this horizon's book. It compares the **rolling**
    /// record of the last <see cref="LiveDriftSnapshot.WindowPicks"/> graded picks with the
    /// record the promoted model was accepted on, throttles new risk when the gap clears
    /// <see cref="LiveDriftPolicy"/>'s two-sigma band, and persists the verdict so a released
    /// throttle cannot flap back on one lucky week.
    /// <para>
    /// A book priced off the structural prior has no promoted record to drift from, so it
    /// stays <see cref="LiveDriftStatus.STABLE"/>; the calibration offset already handles the
    /// prior's own forecast error. The read is deliberately cheap enough to run on every
    /// ticket build: one ledger pass and, only when the verdict or the graded count changed,
    /// one write.
    /// </para>
    /// </summary>
    public async Task<LiveDriftSnapshot> EvaluateLiveDriftAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken = default)
    {
        var runs = await _repository.GetAllRunsAsync(horizon, cancellationToken);

        // Recent form, not a lifetime average: the window is ordered by the session the pick
        // resolved on, so a book that has just turned is judged on what it did since.
        var graded = runs
            .SelectMany(run => run.Items)
            .Where(item => item.OutcomeStatus != SignalOutcomeStatus.OPEN && item.RealizedNetR is decimal)
            .OrderByDescending(item => item.OutcomeDate ?? DateOnly.MinValue)
            .ThenByDescending(item => item.Id)
            .Take(LiveDriftSnapshot.WindowPicks)
            .ToList();

        if (graded.Count == 0)
        {
            return LiveDriftSnapshot.Stable();
        }

        var wins = graded.Count(item =>
            item.OutcomeStatus is SignalOutcomeStatus.WIN_TARGET or SignalOutcomeStatus.EXPIRED_WIN);
        var realizedWinRate = decimal.Round((decimal)wins / graded.Count, 4, MidpointRounding.AwayFromZero);
        var rollingExpectancyR = decimal.Round(
            graded.Average(item => item.RealizedNetR!.Value),
            4,
            MidpointRounding.AwayFromZero);

        var model = await _repository.GetTrainedModelAsync(horizon, cancellationToken);
        if (model is null || !model.IsActive)
        {
            return LiveDriftSnapshot.Stable(graded.Count);
        }

        var status = LiveDriftPolicy.Classify(
            graded.Count,
            realizedWinRate,
            model.ValidationWinRate,
            rollingExpectancyR,
            model.ValidationExpectancyR,
            model.LiveDrift);

        if (model.LiveDrift != status || model.LiveDriftGradedPicks != graded.Count)
        {
            model.LiveDrift = status;
            model.LiveDriftGradedPicks = graded.Count;
            await _repository.SaveTrainedModelAsync(model, cancellationToken);
        }

        // A positive gap means the live book is behind the record it was promoted on.
        var winRateGapPct = decimal.Round(
            (model.ValidationWinRate - realizedWinRate) * 100m,
            2,
            MidpointRounding.AwayFromZero);
        var expectancyGapR = decimal.Round(
            model.ValidationExpectancyR - rollingExpectancyR,
            4,
            MidpointRounding.AwayFromZero);

        return new LiveDriftSnapshot(
            status,
            graded.Count,
            realizedWinRate,
            model.ValidationWinRate,
            rollingExpectancyR,
            model.ValidationExpectancyR,
            winRateGapPct,
            expectancyGapR,
            LiveDriftPolicy.Describe(status, graded.Count, winRateGapPct, expectancyGapR));
    }

    /// <summary>Pseudo-observations that shrink a small calibration sample toward zero.</summary>
    public const int CalibrationPseudoSamples = 20;

    /// <summary>Hard cap on the live calibration offset, in probability points.</summary>
    public const decimal MaximumCalibrationOffsetPct = 10m;

    /// <summary>Resolved trades a sector needs before it counts as a real pattern.</summary>
    public const int MinimumSectorSamples = 2;

    /// <summary>
    /// The desk's own forecast error in probability points: how much better or worse its
    /// graded picks resolved than the probability they were priced at. Returns 0 until
    /// <see cref="MinimumCalibrationSamples"/> forecasts exist, shrinks the raw gap by the
    /// sample size and clamps it, so a short lucky streak cannot rewrite the odds.
    /// </summary>
    public async Task<decimal> ComputeLiveCalibrationOffsetPctAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken = default)
    {
        var runs = await _repository.GetAllRunsAsync(horizon, cancellationToken);

        var graded = runs
            .SelectMany(run => run.Items)
            .Where(item => item.OutcomeStatus != SignalOutcomeStatus.OPEN &&
                           item.RealizedNetR is decimal &&
                           item.WinProbability > 0m)
            .ToList();

        if (graded.Count < MinimumCalibrationSamples)
        {
            return 0m;
        }

        var wins = graded.Count(item =>
            item.OutcomeStatus is SignalOutcomeStatus.WIN_TARGET or SignalOutcomeStatus.EXPIRED_WIN);
        var actual = (decimal)wins / graded.Count;
        var predicted = graded.Average(item => item.WinProbability);
        var weight = (decimal)graded.Count / (graded.Count + CalibrationPseudoSamples);

        return decimal.Round(
            Math.Clamp(
                (actual - predicted) * 100m * weight,
                -MaximumCalibrationOffsetPct,
                MaximumCalibrationOffsetPct),
            2,
            MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// The desk's memory of its own resolved ledger, ready for the prompt and the terminal:
    /// realized win rate, expectancy, calibration bias, the sectors that actually paid versus
    /// the ones that did not, the factors the promoted model leans on and the most recent
    /// stop-outs. Every number is computed from stored picks, never from model claims.
    /// </summary>
    public async Task<DeskMemorySummary> BuildDeskMemoryAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken = default)
    {
        var runs = await _repository.GetAllRunsAsync(horizon, cancellationToken);
        var entries = runs
            .SelectMany(run => run.Items.Select(item => (Run: run, Item: item)))
            .ToList();

        if (entries.Count == 0)
        {
            return DeskMemorySummary.Empty(horizon.ToString());
        }

        var resolved = entries
            .Where(entry => entry.Item.OutcomeStatus != SignalOutcomeStatus.OPEN &&
                            entry.Item.RealizedNetR is decimal)
            .ToList();
        var realizedR = resolved.Select(entry => entry.Item.RealizedNetR!.Value).ToList();
        var wins = resolved.Count(entry =>
            entry.Item.OutcomeStatus is SignalOutcomeStatus.WIN_TARGET or SignalOutcomeStatus.EXPIRED_WIN);

        var winRate = resolved.Count == 0
            ? 0m
            : decimal.Round((decimal)wins / resolved.Count, 4, MidpointRounding.AwayFromZero);
        var expectancy = realizedR.Count == 0
            ? 0m
            : decimal.Round(realizedR.Average(), 4, MidpointRounding.AwayFromZero);

        var forecasted = resolved.Where(entry => entry.Item.WinProbability > 0m).ToList();
        var brierSum = forecasted.Sum(entry =>
        {
            var outcome = entry.Item.OutcomeStatus is SignalOutcomeStatus.WIN_TARGET or SignalOutcomeStatus.EXPIRED_WIN
                ? 1m
                : 0m;
            var difference = entry.Item.WinProbability - outcome;

            return difference * difference;
        });
        var brier = forecasted.Count == 0
            ? 0m
            : decimal.Round(brierSum / forecasted.Count, 4, MidpointRounding.AwayFromZero);
        var bias = forecasted.Count == 0
            ? 0m
            : decimal.Round(
                (winRate - forecasted.Average(entry => entry.Item.WinProbability)) * 100m,
                2,
                MidpointRounding.AwayFromZero);

        var sectors = await LoadSectorMemoryAsync(resolved, cancellationToken);
        var model = await _repository.GetTrainedModelAsync(horizon, cancellationToken);

        var stopOuts = resolved
            .Where(entry => entry.Item.OutcomeStatus == SignalOutcomeStatus.LOSS_STOP)
            .OrderByDescending(entry => entry.Item.OutcomeDate ?? entry.Run.RunDate)
            .Take(5)
            .Select(entry => new LossPostMortemDto(
                entry.Item.Ticker,
                entry.Run.RunDate,
                entry.Item.EntryPrice,
                entry.Item.StopLoss,
                entry.Item.RealizedNetR!.Value,
                entry.Item.BarsHeld ?? 0,
                string.IsNullOrWhiteSpace(entry.Item.Thesis) ? null : entry.Item.Thesis.Trim(),
                string.IsNullOrWhiteSpace(entry.Item.BearCase) ? null : entry.Item.BearCase.Trim()))
            .ToList();

        var recentWinners = resolved
            .Where(entry => entry.Item.OutcomeStatus is SignalOutcomeStatus.WIN_TARGET or SignalOutcomeStatus.EXPIRED_WIN &&
                            entry.Item.RealizedNetR is decimal netR &&
                            netR > 0m)
            .OrderByDescending(entry => entry.Item.OutcomeDate ?? entry.Run.RunDate)
            .Take(3)
            .Select(entry => new WinPostMortemDto(
                entry.Item.Ticker,
                entry.Run.RunDate,
                entry.Item.EntryPrice,
                entry.Item.OutcomeExitPrice ?? entry.Item.TargetPrice,
                entry.Item.RealizedNetR!.Value,
                entry.Item.BarsHeld ?? 0,
                entry.Item.OutcomeStatus.ToString(),
                string.IsNullOrWhiteSpace(entry.Item.Thesis) ? null : entry.Item.Thesis.Trim()))
            .ToList();

        return new DeskMemorySummary(
            horizon.ToString(),
            resolved.Count,
            winRate,
            expectancy,
            brier,
            bias,
            sectors.OrderByDescending(sector => sector.AverageRealizedNetR).Take(3).ToList(),
            sectors.OrderBy(sector => sector.AverageRealizedNetR).Take(3).ToList(),
            TrainedModelPresenter.ToWeightDtos(model).Take(5).ToList(),
            stopOuts,
            recentWinners);
    }

    private async Task<IReadOnlyList<SectorMemoryDto>> LoadSectorMemoryAsync(
        IReadOnlyList<(SignalRun Run, SignalItem Item)> resolved,
        CancellationToken cancellationToken)
    {
        if (resolved.Count == 0)
        {
            return Array.Empty<SectorMemoryDto>();
        }

        var metrics = await _repository.GetMetricsRangeAsync(
            resolved.Min(entry => entry.Run.RunDate),
            cancellationToken);

        var sectorByTicker = metrics
            .Where(metric => !string.IsNullOrWhiteSpace(metric.Sector))
            .GroupBy(metric => metric.Ticker, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(metric => metric.TradeDate).Last().Sector,
                StringComparer.OrdinalIgnoreCase);

        return resolved
            .Where(entry => sectorByTicker.ContainsKey(entry.Item.Ticker))
            .GroupBy(entry => sectorByTicker[entry.Item.Ticker], StringComparer.OrdinalIgnoreCase)
            .Select(group => new SectorMemoryDto(
                group.Key,
                group.Count(),
                decimal.Round(
                    (decimal)group.Count(entry =>
                        entry.Item.OutcomeStatus is SignalOutcomeStatus.WIN_TARGET or SignalOutcomeStatus.EXPIRED_WIN) /
                    group.Count(),
                    4,
                    MidpointRounding.AwayFromZero),
                decimal.Round(group.Average(entry => entry.Item.RealizedNetR!.Value), 4, MidpointRounding.AwayFromZero)))
            .Where(sector => sector.Samples >= MinimumSectorSamples)
            .ToList();
    }
}

