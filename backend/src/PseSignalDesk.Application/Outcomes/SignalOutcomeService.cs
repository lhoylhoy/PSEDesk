using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;
using PseSignalDesk.Application.Analytics;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Application.Outcomes;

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

        // The refused half of every screen is graded on the same pass and with the same ladder. A row
        // without a reference plan (no usable close or ATR on the run date) stays OPEN forever and is
        // excluded from every statistic: the desk does not grade an entry it could not have taken.
        var openFunnel = runs
            .SelectMany(run => run.Funnel
                .Where(entry => entry.OutcomeStatus == SignalOutcomeStatus.OPEN &&
                                entry.ReferenceEntryPrice is not null &&
                                entry.ReferenceStopLoss is not null &&
                                entry.ReferenceTargetPrice is not null)
                .Select(entry => (Run: run, Entry: entry)))
            .ToList();

        if (open.Count == 0 && openFunnel.Count == 0)
        {
            return 0;
        }

        var earliest = open.Select(entry => entry.Run.RunDate)
            .Concat(openFunnel.Select(entry => entry.Run.RunDate))
            .Min();
        var metrics = await _repository.GetMetricsRangeAsync(earliest, cancellationToken);

        var seriesByTicker = metrics
            .GroupBy(metric => metric.Ticker, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<StockDailyMetric>)group.OrderBy(metric => metric.TradeDate).ToList(),
                StringComparer.OrdinalIgnoreCase);

        var resolved = new List<SignalItem>();

        // Sector prices are averaged once up front: attributing a loss to its cluster needs the
        // sector's own move over the holding window, and the tape already has every peer's close.
        var sectorCloses = BuildSectorCloseIndex(metrics);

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
                    useSma50Trail: profile.UsesSma50Trail,
                    diagnosis: BuildDiagnosisContext(series, run, sectorCloses, profile)))
            {
                resolved.Add(item);
            }
        }

        if (resolved.Count > 0)
        {
            await _repository.UpdateResolvedOutcomesAsync(resolved, cancellationToken);
        }

        var gradedFunnel = new List<SignalFunnelEntry>();
        foreach (var (run, entry) in openFunnel)
        {
            if (!seriesByTicker.TryGetValue(entry.Ticker, out var series))
            {
                continue;
            }

            var forward = series
                .Where(metric => metric.TradeDate > run.RunDate)
                .ToList();

            var profile = HorizonProfile.For(run.Horizon);

            if (ResolveFunnelEntry(
                    entry,
                    forward,
                    profile.ForwardWindowBars,
                    maxEntryWaitBars: profile.MaxEntryWaitBars,
                    useSma50Trail: profile.UsesSma50Trail,
                    diagnosis: BuildDiagnosisContext(series, run, sectorCloses, profile)))
            {
                gradedFunnel.Add(entry);
            }
        }

        if (gradedFunnel.Count > 0)
        {
            await _repository.UpdateResolvedFunnelAsync(gradedFunnel, cancellationToken);
        }

        return resolved.Count;
    }

    /// <summary>
    /// Grades one funnel row's reference plan against the sessions that followed its run date, writing
    /// the outcome back onto the row. Returns true when the row changed.
    /// </summary>
    /// <remarks>
    /// The plan is handed to the very same <see cref="ResolveItem"/> a published pick goes through, on a
    /// detached item. That is the whole point of the funnel: the control group is measured with one
    /// ladder, one entry-wait window and one set of exit rules, so a difference between the picked and
    /// the refused cohort is a difference in the screen — never in the arithmetic.
    /// </remarks>
    public static bool ResolveFunnelEntry(
        SignalFunnelEntry entry,
        IReadOnlyList<StockDailyMetric> forwardSessions,
        int forwardWindowBars,
        int? maxEntryWaitBars = null,
        bool useSma50Trail = false,
        SignalDiagnosisContext? diagnosis = null)
    {
        if (entry.ReferenceEntryPrice is not decimal entryPrice ||
            entry.ReferenceStopLoss is not decimal stopLoss ||
            entry.ReferenceTargetPrice is not decimal targetPrice)
        {
            return false;
        }

        var probe = new SignalItem
        {
            Ticker = entry.Ticker,
            EntryPrice = entryPrice,
            StopLoss = stopLoss,
            TargetPrice = targetPrice,
            OutcomeStatus = SignalOutcomeStatus.OPEN,
            OutcomeCause = SignalOutcomeCause.NONE
        };

        if (!ResolveItem(probe, forwardSessions, forwardWindowBars, maxEntryWaitBars, useSma50Trail, diagnosis))
        {
            return false;
        }

        entry.OutcomeStatus = probe.OutcomeStatus;
        entry.OutcomeDate = probe.OutcomeDate;
        entry.OutcomeExitPrice = probe.OutcomeExitPrice;
        entry.RealizedNetR = probe.RealizedNetR;
        entry.BarsHeld = probe.BarsHeld;
        entry.OutcomeCause = probe.OutcomeCause;
        return true;
    }

    /// <summary>
    /// Average close of every sector on every stored session, so a loss can be told apart from a
    /// sector-wide move. Tickers with no sector are pooled under <c>PSE</c>: an unknown sector
    /// still gets a market-wide baseline rather than a free pass.
    /// </summary>
    private static Dictionary<string, Dictionary<DateOnly, decimal>> BuildSectorCloseIndex(
        IReadOnlyList<StockDailyMetric> metrics)
    {
        var buckets = new Dictionary<string, Dictionary<DateOnly, (decimal Sum, int Count)>>(StringComparer.OrdinalIgnoreCase);

        foreach (var metric in metrics)
        {
            if (metric.ClosePrice <= 0m)
            {
                continue;
            }

            var sector = string.IsNullOrWhiteSpace(metric.Sector) ? "PSE" : metric.Sector.Trim();

            if (!buckets.TryGetValue(sector, out var byDate))
            {
                byDate = [];
                buckets[sector] = byDate;
            }

            byDate.TryGetValue(metric.TradeDate, out var running);
            byDate[metric.TradeDate] = (running.Sum + metric.ClosePrice, running.Count + 1);
        }

        return buckets.ToDictionary(
            bucket => bucket.Key,
            bucket => bucket.Value.ToDictionary(
                day => day.Key,
                day => day.Value.Sum / day.Value.Count),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The point-in-time evidence the diagnosis needs but the plan does not carry: the ATR the stop
    /// had to respect at issuance (read as of the run date, never from later bars), the sessions a
    /// hard trap was filed after the run, and a sector-return lookup over the holding window.
    /// </summary>
    private static SignalDiagnosisContext BuildDiagnosisContext(
        IReadOnlyList<StockDailyMetric> series,
        SignalRun run,
        Dictionary<string, Dictionary<DateOnly, decimal>> sectorCloses,
        HorizonProfile profile)
    {
        var asOf = series.LastOrDefault(metric => metric.TradeDate <= run.RunDate);
        var sector = asOf?.Sector;

        var trapDates = new List<DateOnly>();
        foreach (var metric in series.Where(metric => metric.TradeDate > run.RunDate))
        {
            var disclosures = MarketDataMapper.DeserializeDisclosures(metric.RecentDisclosuresJson);
            if (disclosures.Any(disclosure => PseDisclosureClassifier.IsHardDisqualifier(
                    PseDisclosureClassifier.Classify(disclosure.Headline).TrapFlag)))
            {
                trapDates.Add(metric.TradeDate);
            }
        }

        return new SignalDiagnosisContext(
            AtrAtIssue: asOf?.Atr14 ?? 0m,
            AtrStopMultiplier: profile.AtrStopMultiplier,
            HardTrapFilingDates: trapDates,
            SectorReturnBetween: string.IsNullOrWhiteSpace(sector) || !sectorCloses.ContainsKey(sector)
                ? null
                : (from, to) => SectorReturnBetween(sectorCloses, sector, from, to));
    }

    /// <summary>Percentage move of the sector's average close between two sessions, if both exist.</summary>
    private static decimal? SectorReturnBetween(
        Dictionary<string, Dictionary<DateOnly, decimal>> sectorCloses,
        string sector,
        DateOnly from,
        DateOnly to)
    {
        if (!sectorCloses.TryGetValue(sector, out var closes) ||
            !closes.TryGetValue(from, out var start) ||
            !closes.TryGetValue(to, out var end) ||
            start <= 0m ||
            end <= 0m)
        {
            return null;
        }

        return decimal.Round((end - start) / start * 100m, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Grades one pick against its forward sessions. Returns true when the item changed.
    /// The entry is a limit order, so nothing is graded until the tape actually trades at or
    /// through it. Once filled, the stop is checked before the target on every bar: with daily
    /// OHLC a session that touched both cannot be ordered, and the conservative accounting
    /// assumes the loss filled first. Every resolution also records a
    /// <see cref="SignalItem.OutcomeCause"/> — the deterministic reason the pick ended that way.
    /// </summary>
    /// <param name="diagnosis">
    /// The evidence the diagnosis needs beyond the plan: ATR at issuance, hard-trap filings after
    /// the run, and a sector-return lookup. Omit it (tests, replays) and the cause still describes
    /// the exit mechanics — it just cannot call a stop "too tight" or a loss a sector move.
    /// </param>
    public static bool ResolveItem(
        SignalItem item,
        IReadOnlyList<StockDailyMetric> forwardSessions,
        int forwardWindowBars,
        int? maxEntryWaitBars = null,
        bool useSma50Trail = false,
        SignalDiagnosisContext? diagnosis = null)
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
                barsHeld: entryWaitLimit,
                cause: SignalOutcomeCause.UNFILLED);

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

                // A stop that settles above the fee-paid break-even is a managed win whichever stop
                // produced the fill, so it never enters the loss diagnosis.
                if (stopR > 0m)
                {
                    ApplyResolution(
                        item,
                        SignalOutcomeStatus.EXPIRED_WIN,
                        session.TradeDate,
                        stopExitPrice,
                        stopR,
                        index + 1,
                        SignalOutcomeCause.TRAIL_EXIT_PROFIT);
                }
                else
                {
                    ApplyResolution(
                        item,
                        SignalOutcomeStatus.LOSS_STOP,
                        session.TradeDate,
                        stopExitPrice,
                        stopR,
                        index + 1,
                        DiagnoseStopOut(
                            item,
                            exitPrice: stopExitPrice,
                            // Only the resolver can tell an opening gap from a resting-stop fill.
                            gappedThroughStop: stopExitPrice < currentStop,
                            trailedStopUsed: currentStop != item.StopLoss,
                            entrySessionDate,
                            session.TradeDate,
                            diagnosis));
                }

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
                    index + 1,
                    SignalOutcomeCause.TARGET_HIT);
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
            window.Count,
            // Nothing was trailed out here: the horizon's own close is the exit, so a ratcheted
            // stop that was never touched does not turn this into a trail exit.
            expiryR > 0m ? SignalOutcomeCause.EXPIRY_PROFIT : SignalOutcomeCause.EXPIRY_LOSS);

        return true;
    }

    /// <summary>
    /// Names why a stop-out happened. The resolver is the only place that knows whether the fill
    /// came from an opening gap or from the resting stop, so it passes that fact in rather than
    /// letting the diagnosis infer it from prices.
    /// </summary>
    private static SignalOutcomeCause DiagnoseStopOut(
        SignalItem item,
        decimal exitPrice,
        bool gappedThroughStop,
        bool trailedStopUsed,
        DateOnly entrySessionDate,
        DateOnly outcomeDate,
        SignalDiagnosisContext? diagnosis)
    {
        var facts = new SignalDiagnosisFacts(
            SignalOutcomeStatus.LOSS_STOP,
            item.EntryPrice,
            // The published stop, not the ratcheted one: "too tight" is a statement about issuance.
            item.StopLoss,
            exitPrice,
            diagnosis?.AtrAtIssue ?? 0m,
            diagnosis?.AtrStopMultiplier ?? 0m,
            TrailedStopUsed: trailedStopUsed,
            GappedThroughStop: gappedThroughStop,
            TickerReturnPct: SignalOutcomeDiagnosis.TickerReturnPct(item.EntryPrice, exitPrice),
            SectorAverageReturnPct: diagnosis?.SectorReturnBetween?.Invoke(entrySessionDate, outcomeDate),
            HardTrapFiledAfterEntry: diagnosis?.HasHardTrapBetween(entrySessionDate, outcomeDate) ?? false);

        return SignalOutcomeDiagnosis.Classify(facts);
    }

    private static void ApplyResolution(
        SignalItem item,
        SignalOutcomeStatus status,
        DateOnly outcomeDate,
        decimal? exitPrice,
        decimal? realizedNetR,
        int barsHeld,
        SignalOutcomeCause cause)
    {
        item.OutcomeStatus = status;
        item.OutcomeDate = outcomeDate;
        item.OutcomeExitPrice = exitPrice;
        item.RealizedNetR = realizedNetR;
        item.BarsHeld = barsHeld;
        item.OutcomeCause = cause;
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
            .Where(entry => SignalOutcomeSemantics.IsProfitable(entry.Item.OutcomeStatus))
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
            var actualWins = members.Count(entry => SignalOutcomeSemantics.IsProfitable(entry.Item.OutcomeStatus));
            var (lower, upper) = WilsonIntervalPct(actualWins, members.Count);

            calibration.Add(new CalibrationBucketDto(
                $"{bucket * 20}-{(bucket + 1) * 20}%",
                decimal.Round(predicted * 100m, 1, MidpointRounding.AwayFromZero),
                decimal.Round((decimal)actualWins / members.Count * 100m, 1, MidpointRounding.AwayFromZero),
                members.Count,
                lower,
                upper));
        }

        var verdicts = new List<VerdictBreakdownDto>();
        foreach (var verdict in Enum.GetValues<EdgeVerdict>())
        {
            var group = entries.Where(entry => entry.Item.EdgeVerdict == verdict).ToList();
            var groupResolved = group.Where(entry => entry.Item.RealizedNetR is decimal).ToList();
            var groupWins = groupResolved.Count(entry => SignalOutcomeSemantics.IsProfitable(entry.Item.OutcomeStatus));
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
        //
        // It is also restricted to the pricing rule set that issues today's book. The rules moved
        // underneath the ledger (the bear-tape gate, the expected-value noise floor, the ATR stop
        // floor), so a pick taken before them is evidence about a different desk: averaging the two
        // populations into one number is how a scorecard stops being a measurement. The excluded
        // rows are counted and published instead of being quietly dropped.
        var endorsed = entries
            .Where(entry => entry.Item.EdgeVerdict != EdgeVerdict.WATCH_ONLY &&
                            PricingRules.IsCurrent(entry.Item.PricingRuleVersion))
            .ToList();
        var legacyPricingPickCount = entries.Count(entry =>
            !PricingRules.IsCurrent(entry.Item.PricingRuleVersion));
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
                BrierScoreOf(endorsedForecasted),
                DistinctTickerCount(endorsed),
                DistinctTickerCount(endorsedResolved),
                ExpectedCalibrationErrorPct(endorsedForecasted),
                DistinctTickerSessionCount(endorsed),
                DistinctTickerSessionCount(endorsedResolved));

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
                entry.Item.BarsHeld,
                entry.Item.OutcomeCause.ToString()))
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
            actionableRecord,
            BuildReliability(forecasted),
            BuildCauseBreakdown(resolved),
            PricingRules.CurrentVersion,
            legacyPricingPickCount);
    }

    /// <summary>
    /// Publishes the other half of every screen: the names it evaluated and refused. The scorecard
    /// grades only what the desk bought, so on its own the PHP 5M turnover floor, the hard-trap
    /// screen, the 25-name candidate cap and the model's own ranking are unfalsifiable — a filter
    /// can only be judged against the names it refused.
    /// </summary>
    /// <remarks>
    /// Nothing computed here feeds a published statistic. A funnel row is never a bet: it does not
    /// enter the scorecard's counts, the Brier score, the calibration offset, the verdict
    /// breakdown, <c>ActionableRecord</c> or the prompt's track record, and these figures are
    /// published under their own DTO for exactly that reason. Every cohort is graded in R with the
    /// ladder a pick is graded with, so the comparison is like-for-like. A refused name whose
    /// reference limit never traded is reported as unfilled rather than as a loss.
    /// </remarks>
    public async Task<SignalFunnelAuditDto> BuildFunnelAuditAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken = default)
    {
        var runs = await _repository.GetAllRunsAsync(horizon, cancellationToken);
        var rows = runs
            .SelectMany(run => run.Funnel.Select(entry => (Run: run, Entry: entry)))
            .ToList();

        var picked = rows
            .Where(row => row.Entry.Disposition == ScreenDisposition.PICKED)
            .ToList();

        // Ranked by the model and inside the cap, but not bought: the model's own rejection or a
        // failed gate. This is the cohort a ranking has to beat.
        var candidateNotPicked = rows
            .Where(row => row.Entry.Disposition is ScreenDisposition.CANDIDATE_NOT_PICKED
                or ScreenDisposition.MODEL_DISCARDED_NO_THESIS
                or ScreenDisposition.MODEL_DISCARDED_NET_RR)
            .ToList();

        // Refused before or outside the model's table: the screen's own decisions.
        var excluded = rows
            .Where(row => row.Entry.Disposition is ScreenDisposition.EXCLUDED_LIQUIDITY
                or ScreenDisposition.EXCLUDED_HARD_TRAP
                or ScreenDisposition.EXCLUDED_RANK_CAP
                or ScreenDisposition.EXCLUDED_STOP_OUT_COOLDOWN
                or ScreenDisposition.EXCLUDED_ALREADY_RESOLVED)
            .ToList();

        var byDisposition = Enum.GetValues<ScreenDisposition>()
            .Select(disposition => (
                Disposition: disposition,
                Rows: rows.Where(row => row.Entry.Disposition == disposition).ToList()))
            .Where(group => group.Rows.Count > 0)
            .Select(group =>
            {
                var metrics = FunnelMetricsOf(group.Rows);
                var withPlan = group.Rows.Count(row => row.Entry.ReferenceEntryPrice is decimal);

                // The three reasons that most often put a name here. Reasons are deterministic
                // server-written sentences, so identical refusals collapse into one line with a
                // count the reader can weigh.
                var topReasons = group.Rows
                    .Select(row => row.Entry.Reason)
                    .Where(reason => !string.IsNullOrWhiteSpace(reason))
                    .GroupBy(reason => reason, StringComparer.Ordinal)
                    .OrderByDescending(reasonGroup => reasonGroup.Count())
                    .ThenBy(reasonGroup => reasonGroup.Key, StringComparer.Ordinal)
                    .Take(3)
                    .Select(reasonGroup => reasonGroup.Key)
                    .ToList();

                return new FunnelDispositionSummaryDto(
                    group.Disposition.ToString(),
                    group.Rows.Count,
                    withPlan,
                    metrics.GradedCount,
                    metrics.OpenCount,
                    metrics.UnfilledCount,
                    metrics.WinRate,
                    metrics.AverageRealizedNetR,
                    metrics.TotalRealizedNetR,
                    metrics.AvgPreScore,
                    topReasons);
            })
            .ToList();

        var liquidityBands = rows
            .Select(row => (Row: row, Turnover: LiquidityBucketTurnoverOf(row.Entry)))
            .ToList();

        var liquidityFloorSensitivity = LiquidityFloorBands
            .Select(band =>
            {
                var members = liquidityBands
                    .Where(member => member.Turnover >= band.Lower && member.Turnover < band.Upper)
                    .Select(member => member.Row)
                    .ToList();
                var metrics = FunnelMetricsOf(members);

                return new LiquidityBucketAuditDto(
                    band.Label,
                    members.Count,
                    metrics.GradedCount,
                    metrics.WinRate,
                    metrics.AverageRealizedNetR);
            })
            .ToList();

        var refused = rows
            .Where(row => row.Entry.Disposition != ScreenDisposition.PICKED)
            .Where(row => SignalOutcomeSemantics.IsGraded(row.Entry.OutcomeStatus, row.Entry.RealizedNetR))
            .ToList();

        var biggestAvoidedLosses = refused
            .Where(row => row.Entry.RealizedNetR!.Value < 0m)
            .OrderBy(row => row.Entry.RealizedNetR!.Value)
            .ThenBy(row => row.Entry.Ticker, StringComparer.Ordinal)
            .Take(5)
            .Select(row => ToFunnelHighlight(row.Run, row.Entry))
            .ToList();

        var biggestMissedWinners = refused
            .Where(row => row.Entry.RealizedNetR!.Value > 0m)
            .OrderByDescending(row => row.Entry.RealizedNetR!.Value)
            .ThenBy(row => row.Entry.Ticker, StringComparer.Ordinal)
            .Take(5)
            .Select(row => ToFunnelHighlight(row.Run, row.Entry))
            .ToList();

        return new SignalFunnelAuditDto(
            horizon.ToString(),
            runs.Count,
            rows.Count,
            rows.Count(row => row.Entry.ReferenceEntryPrice is decimal),
            rows.Count(row => SignalOutcomeSemantics.IsGraded(row.Entry.OutcomeStatus, row.Entry.RealizedNetR)),
            rows.Count(row => row.Entry.OutcomeStatus == SignalOutcomeStatus.OPEN),
            BuildCohort(picked),
            BuildCohort(candidateNotPicked),
            BuildCohort(excluded),
            byDisposition,
            liquidityFloorSensitivity,
            biggestAvoidedLosses,
            biggestMissedWinners);
    }

    private static FunnelCohortMetricsDto BuildCohort(
        IReadOnlyList<(SignalRun Run, SignalFunnelEntry Entry)> rows)
    {
        var metrics = FunnelMetricsOf(rows);

        return new FunnelCohortMetricsDto(
            rows.Count,
            metrics.GradedCount,
            metrics.UnfilledCount,
            metrics.WinRate,
            metrics.AverageRealizedNetR,
            metrics.TotalRealizedNetR);
    }

    /// <summary>
    /// The shared grading math for one slice of the funnel: how many names it held, how many were
    /// graded, and how they resolved in R. Grading goes through
    /// <see cref="SignalOutcomeSemantics.IsGraded"/> so an unfilled limit — a name the desk never
    /// bought — is never scored as a loss, and the win rate uses the same <c>IsProfitable</c>
    /// definition the scorecard's published win probability is calibrated against.
    /// </summary>
    private static FunnelMetrics FunnelMetricsOf(
        IReadOnlyList<(SignalRun Run, SignalFunnelEntry Entry)> rows)
    {
        var graded = rows
            .Where(row => SignalOutcomeSemantics.IsGraded(row.Entry.OutcomeStatus, row.Entry.RealizedNetR))
            .ToList();
        var realized = graded.Select(row => row.Entry.RealizedNetR!.Value).ToList();
        var wins = graded.Count(row => SignalOutcomeSemantics.IsProfitable(row.Entry.OutcomeStatus));

        return new FunnelMetrics(
            graded.Count,
            rows.Count(row => row.Entry.OutcomeStatus == SignalOutcomeStatus.OPEN),
            rows.Count(row => row.Entry.OutcomeStatus == SignalOutcomeStatus.UNFILLED),
            graded.Count == 0
                ? 0m
                : decimal.Round((decimal)wins / graded.Count, 4, MidpointRounding.AwayFromZero),
            realized.Count == 0
                ? 0m
                : decimal.Round(realized.Average(), 4, MidpointRounding.AwayFromZero),
            decimal.Round(realized.Sum(), 4, MidpointRounding.AwayFromZero),
            rows.Count == 0
                ? 0m
                : decimal.Round((decimal)rows.Average(row => row.Entry.QuantPreScore), 1, MidpointRounding.AwayFromZero));
    }

    private static FunnelHighlightDto ToFunnelHighlight(SignalRun run, SignalFunnelEntry entry) =>
        new(
            entry.Ticker,
            run.RunDate,
            entry.Disposition.ToString(),
            entry.Reason,
            entry.QuantPreScore,
            entry.QuantRank,
            entry.RealizedNetR,
            entry.OutcomeStatus.ToString(),
            entry.OutcomeCause.ToString());

    /// <summary>
    /// The turnover bands a name is placed in. A name is classified by the weaker of its average
    /// and median turnover, because the floor demands both clear PHP 5,000,000 — so a name with a
    /// huge average and a thin median belongs to the band its median puts it in, and that is
    /// precisely the band the floor is rejecting today.
    /// </summary>
    private static readonly (string Label, decimal Lower, decimal Upper)[] LiquidityFloorBands =
    {
        ("< ₱1M", 0m, 1_000_000m),
        ("₱1M–₱3M", 1_000_000m, 3_000_000m),
        ("₱3M–₱5M", 3_000_000m, 5_000_000m),
        ("≥ ₱5M", 5_000_000m, decimal.MaxValue)
    };

    private static decimal LiquidityBucketTurnoverOf(SignalFunnelEntry entry) =>
        Math.Min(entry.AvgTurnover20dPhp, entry.MedianTurnover20dPhp);

    /// <summary>The per-slice grading figures, before they are shaped into a published DTO.</summary>
    private readonly record struct FunnelMetrics(
        int GradedCount,
        int OpenCount,
        int UnfilledCount,
        decimal WinRate,
        decimal AverageRealizedNetR,
        decimal TotalRealizedNetR,
        decimal AvgPreScore);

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

        // Funnel-inclusive Quant Top-3: evaluates #1-#3 quant candidates even when the LLM
        // skipped them, without leaking funnel rows into SignalScorecardDto headline KPIs.
        var funnelQuantTop3 = runs
            .SelectMany(run => run.Funnel)
            .Where(entry => entry.QuantRank is >= 1 and <= 3 &&
                            SignalOutcomeSemantics.IsGraded(entry.OutcomeStatus, entry.RealizedNetR))
            .ToList();
        var funnelQuantWins = funnelQuantTop3.Count(entry => SignalOutcomeSemantics.IsProfitable(entry.OutcomeStatus));
        var funnelQuantWinRate = funnelQuantTop3.Count == 0
            ? 0m
            : decimal.Round((decimal)funnelQuantWins / funnelQuantTop3.Count, 4, MidpointRounding.AwayFromZero);
        var funnelQuantAvgR = funnelQuantTop3.Count == 0
            ? 0m
            : decimal.Round(funnelQuantTop3.Average(entry => entry.RealizedNetR!.Value), 4, MidpointRounding.AwayFromZero);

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
            AverageRealizedROf(quantTop3),
            funnelQuantTop3.Count,
            funnelQuantWinRate,
            funnelQuantAvgR);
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

    /// <summary>
    /// How many different companies a slice of the ledger actually represents. The desk republishes
    /// the same tape in four books and on consecutive sessions, so counting rows overstates the
    /// evidence: AEV in DAY, WEEK and YEAR on one run date is three rows and one bet. The accuracy
    /// report quotes both numbers so a reader can see the difference instead of inferring it.
    /// </summary>
    private static int DistinctTickerCount(IReadOnlyList<(SignalRun Run, SignalItem Item)> picks) =>
        picks
            .Select(entry => entry.Item.Ticker)
            .Where(ticker => !string.IsNullOrWhiteSpace(ticker))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

    /// <summary>
    /// How many independent bets a slice of the ledger represents. A name printed twice in one book
    /// on one session (a duplicate row) and the same name printed on two consecutive sessions are
    /// both one idea: the count keys on <c>ticker + run date</c>, which is the ticker-session the
    /// desk actually acted on. It is still an upper bound on independence — two sessions a week
    /// apart share most of their forward bars — so the gate reports it as the sample and never as a
    /// confidence interval.
    /// </summary>
    private static int DistinctTickerSessionCount(IReadOnlyList<(SignalRun Run, SignalItem Item)> picks) =>
        picks
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Item.Ticker))
            .Select(entry => (
                Ticker: entry.Item.Ticker.ToUpperInvariant(),
                Date: entry.Run.RunDate))
            .Distinct()
            .Count();

    /// <summary>
    /// The independent-bet count across every book at once, for the cross-horizon sample gate. The
    /// same ticker on the same session published in DAY, WEEK, MONTH and YEAR is four rows and one
    /// bet, so the union — not the sum of the four books — is the honest sample size.
    /// </summary>
    public async Task<IndependentBetCount> CountIndependentBetsAsync(
        CancellationToken cancellationToken = default)
    {
        var runs = await _repository.GetAllRunsAsync(horizon: null, cancellationToken);
        var endorsed = runs
            .SelectMany(run => run.Items.Select(item => (Run: run, Item: item)))
            .Where(entry => entry.Item.EdgeVerdict != EdgeVerdict.WATCH_ONLY &&
                            PricingRules.IsCurrent(entry.Item.PricingRuleVersion))
            .ToList();

        var resolved = endorsed
            .Where(entry => entry.Item.OutcomeStatus != SignalOutcomeStatus.OPEN &&
                            entry.Item.RealizedNetR is decimal)
            .ToList();

        return new IndependentBetCount(
            DistinctTickerSessionCount(endorsed),
            DistinctTickerSessionCount(resolved),
            endorsed.Count,
            resolved.Count,
            DistinctTickerCount(endorsed));
    }

    private static decimal WinRateOf(IReadOnlyList<(SignalRun Run, SignalItem Item)> picks)
    {
        var graded = picks
            .Where(entry => SignalOutcomeSemantics.IsGraded(entry.Item.OutcomeStatus, entry.Item.RealizedNetR))
            .ToList();

        if (graded.Count == 0)
        {
            return 0m;
        }

        var wins = graded.Count(entry => SignalOutcomeSemantics.IsProfitable(entry.Item.OutcomeStatus));

        return decimal.Round((decimal)wins / graded.Count, 4, MidpointRounding.AwayFromZero);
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
    /// Mean squared error of the forecast win probability against the realized 0/1 outcome, where
    /// the outcome is <b>profitable after fees</b> — the exact event the published probability
    /// describes (see <see cref="SignalOutcomeSemantics"/>). 0.25 is the score of a permanent 50/50
    /// guess, so anything below it means the forecast carries information. An empty sample reports
    /// 0 because nothing forecasted has been graded yet, which every caller renders as "—" rather
    /// than as a flattering perfect score.
    /// </summary>
    private static decimal BrierScoreOf(IReadOnlyList<(SignalRun Run, SignalItem Item)> forecasted)
    {
        var graded = forecasted
            .Where(entry => SignalOutcomeSemantics.IsGraded(entry.Item.OutcomeStatus, entry.Item.RealizedNetR))
            .ToList();

        return graded.Count == 0
            ? 0m
            : BrierAgainst(graded, SignalOutcomeSemantics.IsProfitable);
    }

    /// <summary>
    /// Brier score of the stored forecast against an arbitrary 0/1 event. The scorecard runs it
    /// twice: once against <see cref="SignalOutcomeSemantics.IsProfitable"/> (what the number is
    /// published as) and once against <see cref="SignalOutcomeSemantics.IsTargetHit"/> on the
    /// barrier-resolved subset, so the gap between the two is visible instead of hidden.
    /// </summary>
    private static decimal BrierAgainst(
        IReadOnlyList<(SignalRun Run, SignalItem Item)> picks,
        Func<SignalOutcomeStatus, bool> isEvent)
    {
        if (picks.Count == 0)
        {
            return 0m;
        }

        var sum = 0m;
        foreach (var entry in picks)
        {
            var outcome = isEvent(entry.Item.OutcomeStatus) ? 1m : 0m;
            var difference = entry.Item.WinProbability - outcome;
            sum += difference * difference;
        }

        return decimal.Round(sum / picks.Count, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Does the printed probability mean what it says? The profit Brier grades the published number
    /// against the event it actually names; the target Brier grades the same forecasts against the
    /// narrower barrier event on the picks a barrier actually decided. <c>ManagedExitSharePct</c> is
    /// the share of wins that never reached the target — the honest size of the desk's "we win, but
    /// not the way the plan says" record.
    /// </summary>
    private static ForecastReliabilityDto? BuildReliability(
        IReadOnlyList<(SignalRun Run, SignalItem Item)> forecasted)
    {
        var graded = forecasted
            .Where(entry => SignalOutcomeSemantics.IsGraded(entry.Item.OutcomeStatus, entry.Item.RealizedNetR))
            .ToList();

        if (graded.Count == 0)
        {
            return null;
        }

        var wins = graded.Count(entry => SignalOutcomeSemantics.IsProfitable(entry.Item.OutcomeStatus));
        var (lower, upper) = WilsonIntervalPct(wins, graded.Count);

        // A managed exit is censored with respect to the target, so it cannot answer "would the
        // target have been touched?" — only the barrier-resolved picks can.
        var barrierResolved = graded
            .Where(entry => SignalOutcomeSemantics.IsBarrierResolved(entry.Item.OutcomeStatus))
            .ToList();

        var targetHits = graded.Count(entry => SignalOutcomeSemantics.IsTargetHit(entry.Item.OutcomeStatus));
        var managedWins = wins - targetHits;

        return new ForecastReliabilityDto(
            graded.Count,
            BrierAgainst(graded, SignalOutcomeSemantics.IsProfitable),
            barrierResolved.Count,
            barrierResolved.Count == 0
                ? null
                : BrierAgainst(barrierResolved, SignalOutcomeSemantics.IsTargetHit),
            ExpectedCalibrationErrorPct(graded),
            decimal.Round((decimal)wins / graded.Count, 4, MidpointRounding.AwayFromZero),
            lower,
            upper,
            wins == 0
                ? 0m
                : decimal.Round((decimal)managedWins / wins * 100m, 1, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Sample-weighted mean gap between predicted and realized across the same five buckets the
    /// calibration table prints, in probability points. Unlike the table, empty buckets contribute
    /// nothing rather than a zero row.
    /// </summary>
    private static decimal ExpectedCalibrationErrorPct(
        IReadOnlyList<(SignalRun Run, SignalItem Item)> forecasted)
    {
        if (forecasted.Count == 0)
        {
            return 0m;
        }

        var weightedGap = 0m;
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
            var actual = (decimal)members.Count(entry => SignalOutcomeSemantics.IsProfitable(entry.Item.OutcomeStatus))
                         / members.Count;

            weightedGap += Math.Abs(actual - predicted) * members.Count;
        }

        return decimal.Round(weightedGap / forecasted.Count * 100m, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// 95% Wilson score interval for a realized rate, in percent. The ledger's own sample sizes are
    /// small enough that a raw rate reads as far more certain than it is; the interval is the
    /// antidote, and it is why the scorecard prints a band rather than a point.
    /// </summary>
    private static (decimal LowerPct, decimal UpperPct) WilsonIntervalPct(int wins, int total)
    {
        if (total <= 0)
        {
            return (0m, 100m);
        }

        const decimal z = 1.96m;
        var n = (decimal)total;
        var p = (decimal)wins / n;
        var denominator = 1m + (z * z) / n;
        var centre = (p + (z * z) / (2m * n)) / denominator;
        var margin = z * (decimal)Math.Sqrt((double)((p * (1m - p) / n) + (z * z) / (4m * n * n))) / denominator;

        return (
            decimal.Round(Math.Clamp(centre - margin, 0m, 1m) * 100m, 1, MidpointRounding.AwayFromZero),
            decimal.Round(Math.Clamp(centre + margin, 0m, 1m) * 100m, 1, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Groups the graded book by diagnosed cause: how often each mechanism occurred and what it
    /// paid in realized R, ordered worst-total first. This is the table that turns "the book loses
    /// money" into "the book loses money to gaps and to stops inside their own ATR floor".
    /// </summary>
    private static IReadOnlyList<OutcomeCauseBreakdownDto> BuildCauseBreakdown(
        IReadOnlyList<(SignalRun Run, SignalItem Item)> resolved)
    {
        return resolved
            .Where(entry => entry.Item.OutcomeCause != SignalOutcomeCause.NONE)
            .GroupBy(entry => entry.Item.OutcomeCause)
            .Select(group =>
            {
                var realized = group
                    .Where(entry => entry.Item.RealizedNetR is decimal)
                    .Select(entry => entry.Item.RealizedNetR!.Value)
                    .ToList();

                return new OutcomeCauseBreakdownDto(
                    group.Key.ToString(),
                    group.Count(),
                    realized.Count,
                    realized.Count == 0
                        ? 0m
                        : decimal.Round(realized.Average(), 4, MidpointRounding.AwayFromZero),
                    decimal.Round(realized.Sum(), 4, MidpointRounding.AwayFromZero));
            })
            .OrderBy(row => row.TotalRealizedNetR)
            .ThenByDescending(row => row.Count)
            .ThenBy(row => row.Cause, StringComparer.Ordinal)
            .ToList();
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

        var wins = graded.Count(item => SignalOutcomeSemantics.IsProfitable(item.OutcomeStatus));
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
            // Graded only: an UNFILLED pick never held a position, so it cannot testify about the
            // odds the desk published.
            .Where(item => SignalOutcomeSemantics.IsGraded(item.OutcomeStatus, item.RealizedNetR) &&
                           item.WinProbability > 0m)
            .ToList();

        if (graded.Count < MinimumCalibrationSamples)
        {
            return 0m;
        }

        var wins = graded.Count(item => SignalOutcomeSemantics.IsProfitable(item.OutcomeStatus));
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
            .Where(entry => SignalOutcomeSemantics.IsGraded(entry.Item.OutcomeStatus, entry.Item.RealizedNetR))
            .ToList();
        var realizedR = resolved.Select(entry => entry.Item.RealizedNetR!.Value).ToList();
        var wins = resolved.Count(entry => SignalOutcomeSemantics.IsProfitable(entry.Item.OutcomeStatus));

        var winRate = resolved.Count == 0
            ? 0m
            : decimal.Round((decimal)wins / resolved.Count, 4, MidpointRounding.AwayFromZero);
        var expectancy = realizedR.Count == 0
            ? 0m
            : decimal.Round(realizedR.Average(), 4, MidpointRounding.AwayFromZero);

        var forecasted = resolved.Where(entry => entry.Item.WinProbability > 0m).ToList();
        var brier = forecasted.Count == 0
            ? 0m
            : BrierAgainst(forecasted, SignalOutcomeSemantics.IsProfitable);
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
                string.IsNullOrWhiteSpace(entry.Item.BearCase) ? null : entry.Item.BearCase.Trim(),
                entry.Item.OutcomeCause == SignalOutcomeCause.NONE
                    ? null
                    : entry.Item.OutcomeCause.ToString()))
            .ToList();

        var recentWinners = resolved
            .Where(entry => SignalOutcomeSemantics.IsProfitable(entry.Item.OutcomeStatus) &&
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
            recentWinners,
            BuildFunnelFeedback(runs));
    }

    /// <summary>
    /// The names this book stopped out on inside the horizon's own entry window, mapped to the session
    /// that ended the plan. The screen refuses those names until the window elapses.
    /// </summary>
    /// <remarks>
    /// A stop-out is a resolved fact about the plan the desk just issued, not a neutral observation
    /// about the next session: re-issuing the same setup the day after it was proven wrong repeats a
    /// bet whose edge has just been contradicted. The live ledger shows what that costs — its worst
    /// name was re-picked on five consecutive sessions after its first stop, all eight plans losing.
    /// <para>
    /// Cooldowns are per book, like hysteresis: the DAY mandate and the YEAR mandate are not the same
    /// bet, so a DAY stop-out has no say over a YEAR entry. Only graded stop-outs count — an open plan
    /// and a target that was never reached say nothing about the name's next entry.
    /// </para>
    /// </remarks>
    /// <param name="horizon">The book being priced.</param>
    /// <param name="runDate">The session being priced.</param>
    /// <param name="sessions">
    /// The cooldown length in trading sessions, holidays excluded. The pipeline passes the horizon's own
    /// entry window so the wait is the same length as the patience the plan itself asks for.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<IReadOnlyDictionary<string, DateOnly>> BuildStopOutCooldownAsync(
        SignalHorizon horizon,
        DateOnly runDate,
        int sessions,
        CancellationToken cancellationToken = default)
    {
        var cooldown = new Dictionary<string, DateOnly>(StringComparer.OrdinalIgnoreCase);
        if (sessions <= 0)
        {
            return cooldown;
        }

        var runs = await _repository.GetAllRunsAsync(horizon, cancellationToken);

        foreach (var (run, item) in runs.SelectMany(run => run.Items.Select(item => (Run: run, Item: item))))
        {
            if (item.OutcomeStatus != SignalOutcomeStatus.LOSS_STOP || item.RealizedNetR is null)
            {
                continue;
            }

            // The stop is dated when the tape touched it, which is the session the desk must wait out.
            var stoppedOn = item.OutcomeDate ?? run.RunDate;
            if (PseTradingSessionRules.TradingSessionsBetween(stoppedOn, runDate) >= sessions)
            {
                continue;
            }

            if (!cooldown.TryGetValue(item.Ticker, out var existing) || stoppedOn > existing)
            {
                cooldown[item.Ticker] = stoppedOn;
            }
        }

        return cooldown;
    }

    private static FunnelMemoryFeedbackDto? BuildFunnelFeedback(IReadOnlyList<SignalRun> runs)
    {
        var gradedFunnel = runs
            .SelectMany(run => run.Funnel)
            .Where(entry => SignalOutcomeSemantics.IsGraded(entry.OutcomeStatus, entry.RealizedNetR))
            .ToList();

        var skipped = gradedFunnel
            .Where(entry => entry.Disposition is ScreenDisposition.CANDIDATE_NOT_PICKED
                or ScreenDisposition.MODEL_DISCARDED_NO_THESIS
                or ScreenDisposition.MODEL_DISCARDED_NET_RR)
            .ToList();

        if (skipped.Count == 0)
        {
            return null;
        }

        var picked = gradedFunnel
            .Where(entry => entry.Disposition == ScreenDisposition.PICKED)
            .ToList();

        var pickedAvgR = picked.Count == 0
            ? 0m
            : decimal.Round(picked.Average(entry => entry.RealizedNetR!.Value), 2, MidpointRounding.AwayFromZero);
        var skippedAvgR = decimal.Round(skipped.Average(entry => entry.RealizedNetR!.Value), 2, MidpointRounding.AwayFromZero);

        var missedWinners = skipped
            .Where(entry => entry.RealizedNetR > 0m)
            .OrderByDescending(entry => entry.RealizedNetR!.Value)
            .ThenBy(entry => entry.QuantRank ?? int.MaxValue)
            .Take(2)
            .Select(FormatFunnelExample)
            .ToList();

        var avoidedLosses = skipped
            .Where(entry => entry.RealizedNetR < 0m)
            .OrderBy(entry => entry.RealizedNetR!.Value)
            .ThenBy(entry => entry.QuantRank ?? int.MaxValue)
            .Take(2)
            .Select(FormatFunnelExample)
            .ToList();

        return new FunnelMemoryFeedbackDto(
            picked.Count,
            pickedAvgR,
            skipped.Count,
            skippedAvgR,
            missedWinners,
            avoidedLosses);
    }

    private static string FormatFunnelExample(SignalFunnelEntry entry)
    {
        var r = entry.RealizedNetR!.Value;
        var rText = r.ToString("+0.00;-0.00;0.00", System.Globalization.CultureInfo.InvariantCulture);
        return entry.QuantRank is int rank
            ? $"{entry.Ticker} ({rText}R, rank #{rank})"
            : $"{entry.Ticker} ({rText}R)";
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
                    (decimal)group.Count(entry => SignalOutcomeSemantics.IsProfitable(entry.Item.OutcomeStatus)) /
                    group.Count(),
                    4,
                    MidpointRounding.AwayFromZero),
                decimal.Round(group.Average(entry => entry.Item.RealizedNetR!.Value), 4, MidpointRounding.AwayFromZero)))
            .Where(sector => sector.Samples >= MinimumSectorSamples)
            .ToList();
    }
}

