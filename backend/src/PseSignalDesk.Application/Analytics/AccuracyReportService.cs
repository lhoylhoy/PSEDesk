using System.Globalization;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Application.Outcomes;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Application.Analytics;

/// <summary>
/// Builds the cross-horizon accuracy and readiness report from the stored ledger.
/// </summary>
/// <remarks>
/// This service is read-only. It never writes a scorecard, a funnel row, a model or a benchmark, and
/// it never feeds the pricing pipeline — its job is to publish what the desk can and cannot prove
/// about itself. That is why a gate with no evidence is <c>PENDING</c> rather than a pass: the report
/// is allowed to say "not yet", but it is not allowed to guess. Market-direction grading re-runs the
/// deterministic call over the stored tape instead of trusting a call that was persisted with a
/// different code version, so the history is graded by today's rules all the way back.
/// </remarks>
public sealed class AccuracyReportService
{
    /// <summary>Endorsed picks (TRADE + SMALL_SIZE) needed before a win rate means anything.</summary>
    public const int MinimumResolvedEndorsedPicks = 30;

    /// <summary>A profit Brier score at or below this is honest enough to trade.</summary>
    public const decimal MaximumHonestBrierScore = 0.25m;

    /// <summary>Calibration error, in points, above which the stated odds are misleading.</summary>
    public const decimal MaximumHonestCalibrationErrorPct = 10m;

    /// <summary>Graded model top-three picks needed before a live LLM-versus-Quant read counts.</summary>
    public const int MinimumLiveRankingSample = 10;

    private static readonly SignalHorizon[] AllHorizons =
    {
        SignalHorizon.DAY,
        SignalHorizon.WEEK,
        SignalHorizon.MONTH,
        SignalHorizon.YEAR
    };

    // The WEEK book's forward window doubles as the market-direction grading horizon: it is the
    // shortest book long enough to look past a single noisy session. One constant, not four.
    private static readonly int ForwardWindowSessions =
        HorizonProfile.For(SignalHorizon.WEEK).ForwardWindowBars;

    private readonly ISignalRepository _repository;
    private readonly SignalOutcomeService _outcomes;

    public AccuracyReportService(
        ISignalRepository repository,
        SignalOutcomeService outcomes)
    {
        _repository = repository;
        _outcomes = outcomes;
    }

    /// <summary>
    /// Builds the report for every book plus the market-direction read. Scorecards and funnel audits
    /// are rebuilt from stored runs rather than read from a cache, so this is a reporting endpoint,
    /// not a hot path: call it on demand, not per request.
    /// </summary>
    public async Task<AccuracyReportDto> BuildAsync(
        DateOnly asOfDate,
        CancellationToken cancellationToken = default)
    {
        var snapshots = await _repository.GetAllSnapshotsAsync(cancellationToken);
        var models = await LoadLatestModelsAsync(cancellationToken);

        // The cross-horizon sample is a union, not a sum: the same name published in four books on
        // one session is four rows and one bet. Read once, then used by the overall gate.
        var overallBets = await _outcomes.CountIndependentBetsAsync(cancellationToken);

        var rows = new List<HorizonAccuracyRowDto>(AllHorizons.Length);
        foreach (var horizon in AllHorizons)
        {
            rows.Add(await BuildHorizonRowAsync(horizon, models, cancellationToken));
        }

        return new AccuracyReportDto(
            asOfDate,
            DateTime.UtcNow,
            OverallVerdictOf(rows),
            rows,
            BuildOverallGates(rows, overallBets),
            BuildMarketDirection(snapshots));
    }

    private async Task<Dictionary<SignalHorizon, TrainedHorizonModel>> LoadLatestModelsAsync(
        CancellationToken cancellationToken)
    {
        var trained = await _repository.GetTrainedModelsAsync(cancellationToken);

        return trained
            .GroupBy(model => model.Horizon)
            .ToDictionary(
                group => group.Key,
                group => group.OrderByDescending(model => model.TrainedAtUtc).First());
    }

    private async Task<HorizonAccuracyRowDto> BuildHorizonRowAsync(
        SignalHorizon horizon,
        IReadOnlyDictionary<SignalHorizon, TrainedHorizonModel> models,
        CancellationToken cancellationToken)
    {
        var scorecard = await _outcomes.BuildScorecardAsync(horizon, cancellationToken);
        var funnel = await _outcomes.BuildFunnelAuditAsync(horizon, cancellationToken);
        var history = await _repository.GetPromptEvalRunsAsync(horizon, 1, cancellationToken);

        var latestEval = history.Count > 0 ? PromptEvalRunMapper.ToHistoryItem(history[0]) : null;
        var holdout = BuildHoldout(models.TryGetValue(horizon, out var model) ? model : null);
        var lift = BuildFunnelLift(funnel);
        var gates = BuildHorizonGates(scorecard, holdout, latestEval);

        return new HorizonAccuracyRowDto(
            horizon.ToString(),
            scorecard.TotalPicks,
            scorecard.ResolvedCount,
            scorecard.OpenCount,
            scorecard.WinRate,
            scorecard.ExpectancyR,
            scorecard.ProfitFactor,
            scorecard.Reliability?.ForecastedCount ?? 0,
            scorecard.Reliability?.ProfitBrierScore ?? scorecard.BrierScore,
            scorecard.Reliability?.ExpectedCalibrationErrorPct ?? 0m,
            scorecard.ActionableRecord,
            lift,
            holdout,
            latestEval,
            gates,
            VerdictOf(gates));
    }

    private static FunnelLiftDto BuildFunnelLift(SignalFunnelAuditDto funnel) =>
        new(
            funnel.PickedCohort,
            funnel.CandidateNotPickedCohort,
            funnel.ExcludedCohort,
            decimal.Round(
                funnel.PickedCohort.WinRate - funnel.CandidateNotPickedCohort.WinRate,
                1,
                MidpointRounding.AwayFromZero),
            decimal.Round(
                funnel.PickedCohort.AverageRealizedNetR - funnel.CandidateNotPickedCohort.AverageRealizedNetR,
                2,
                MidpointRounding.AwayFromZero),
            decimal.Round(
                funnel.PickedCohort.WinRate - funnel.ExcludedCohort.WinRate,
                1,
                MidpointRounding.AwayFromZero),
            decimal.Round(
                funnel.PickedCohort.AverageRealizedNetR - funnel.ExcludedCohort.AverageRealizedNetR,
                2,
                MidpointRounding.AwayFromZero));

    private static HoldoutAccuracyDto BuildHoldout(TrainedHorizonModel? model)
    {
        if (model is null)
        {
            return new HoldoutAccuracyDto(
                HasModel: false,
                IsActive: false,
                Status: "UNTRAINED",
                TrainedAtUtc: null,
                TrainEndDate: null,
                TrainSampleCount: 0,
                ValidationSampleCount: 0,
                BaselineBrierScore: null,
                TrainedBrierScore: null,
                ValidationExpectancyR: null);
        }

        // A fitted-but-rejected row is documentation, not a failure to hide: status says the prior
        // is still in charge so nobody reads the stored weights as a live edge.
        var status = model.IsActive
            ? "LEARNED"
            : model.TrainSampleCount > 0 ? "PRIOR_FALLBACK" : "UNTRAINED";

        return new HoldoutAccuracyDto(
            HasModel: true,
            model.IsActive,
            status,
            model.TrainedAtUtc,
            model.TrainEndDate,
            model.TrainSampleCount,
            model.ValidationSampleCount,
            model.BaselineBrierScore,
            model.TrainedBrierScore,
            model.ValidationExpectancyR);
    }

    private static IReadOnlyList<ReadinessGateDto> BuildHorizonGates(
        SignalScorecardDto scorecard,
        HoldoutAccuracyDto holdout,
        PromptEvalHistoryItemDto? latestEval) =>
        new[]
        {
            BuildSampleSizeGate(scorecard),
            BuildExpectancyGate(scorecard),
            BuildCalibrationGate(scorecard),
            BuildLlmBeatsQuantGate(scorecard, latestEval),
            BuildHoldoutGate(holdout)
        };

    /// <summary>
    /// The sample gate counts independent bets, not rows. Thirty graded rows can be three companies
    /// over six sessions — the same tape republished into four books — and a win rate over three
    /// ideas is not a win rate. The gate reads the distinct ticker-session count and reports the row
    /// and name counts beside it so the repetition stays visible instead of being corrected away.
    /// </summary>
    private static ReadinessGateDto BuildSampleSizeGate(SignalScorecardDto scorecard)
    {
        var record = scorecard.ActionableRecord;
        var resolvedRows = record?.ResolvedCount ?? 0;
        var names = record?.DistinctResolvedTickers ?? 0;
        var bets = record?.DistinctResolvedTickerSessions ?? 0;
        var legacy = scorecard.LegacyPricingPickCount;
        var status = bets >= MinimumResolvedEndorsedPicks
            ? AccuracyGateStatuses.Pass
            : AccuracyGateStatuses.Pending;

        var legacyNote = legacy == 0
            ? string.Empty
            : $" {legacy} stored pick(s) predate pricing rule {scorecard.PricingRuleVersion} and are reported " +
              "as history, not as evidence for the current rules.";

        var detail = bets == 0
            ? $"No endorsed pick priced under rule {scorecard.PricingRuleVersion} has resolved yet; " +
              $"{MinimumResolvedEndorsedPicks} independent bets are needed before a win rate is evidence." +
              legacyNote
            : $"{bets} independent bet(s) — distinct ticker-session(s) — graded under pricing rule " +
              $"{scorecard.PricingRuleVersion}, from {resolvedRows} endorsed row(s) across {names} name(s); " +
              $"{MinimumResolvedEndorsedPicks} needed. Repeated names and repeated sessions are correlated " +
              $"rows, not independent bets.{legacyNote}";

        return new ReadinessGateDto(AccuracyGateNames.SampleSize, status, detail);
    }

    private static ReadinessGateDto BuildExpectancyGate(SignalScorecardDto scorecard)
    {
        var record = scorecard.ActionableRecord;
        if (record is null || record.ResolvedCount == 0)
        {
            return new ReadinessGateDto(
                AccuracyGateNames.PositiveExpectancy,
                AccuracyGateStatuses.Pending,
                "No endorsed pick has resolved yet, so there is no expectancy to judge.");
        }

        var passed = record.AverageRealizedNetR > 0m;
        var detail =
            $"{FormatR(record.AverageRealizedNetR)} R per endorsed pick after fees across " +
            $"{record.ResolvedCount} graded pick(s).";

        return new ReadinessGateDto(
            AccuracyGateNames.PositiveExpectancy,
            passed ? AccuracyGateStatuses.Pass : AccuracyGateStatuses.Fail,
            detail);
    }

    private static ReadinessGateDto BuildCalibrationGate(SignalScorecardDto scorecard)
    {
        var record = scorecard.ActionableRecord;
        var forecasted = record?.ForecastedCount ?? 0;
        if (record is null || forecasted == 0)
        {
            return new ReadinessGateDto(
                AccuracyGateNames.CalibrationHonest,
                AccuracyGateStatuses.Pending,
                "No endorsed pick has carried a stored probability forecast yet.");
        }

        var brier = record.BrierScore;

        // Both legs are measured on the endorsed subset: the question is whether the number the desk
        // told a reader to act on was honest, not whether the WATCH_ONLY rows it told them to skip
        // were. The whole-book error is quoted beside it so the two readings cannot be confused.
        var endorsedEce = record.ExpectedCalibrationErrorPct;
        var bookEce = scorecard.Reliability?.ExpectedCalibrationErrorPct ?? 0m;
        var passed = brier <= MaximumHonestBrierScore && endorsedEce <= MaximumHonestCalibrationErrorPct;
        var detail =
            $"{FormatScore(brier)} profit Brier on {forecasted} endorsed forecast(s) and " +
            $"{FormatPct(endorsedEce)}pp calibration error on the same endorsed set " +
            $"({FormatPct(bookEce)}pp across the whole book). Honest means " +
            $"Brier <= {FormatScore(MaximumHonestBrierScore)} and error <= " +
            $"{FormatPct(MaximumHonestCalibrationErrorPct)}pp.";

        return new ReadinessGateDto(
            AccuracyGateNames.CalibrationHonest,
            passed ? AccuracyGateStatuses.Pass : AccuracyGateStatuses.Fail,
            detail);
    }

    private static ReadinessGateDto BuildLlmBeatsQuantGate(
        SignalScorecardDto scorecard,
        PromptEvalHistoryItemDto? latestEval)
    {
        // A stored benchmark is the strongest evidence available because it replays real historical
        // sessions causally; the live ranking read is the fallback until one has been run.
        if (latestEval is not null)
        {
            if (latestEval.SessionsEvaluated == 0)
            {
                return new ReadinessGateDto(
                    AccuracyGateNames.LlmBeatsQuant,
                    AccuracyGateStatuses.Pending,
                    "The latest stored benchmark graded no session.");
            }

            var llm = latestEval.LlmSummary;
            var quant = latestEval.QuantBaselineSummary;
            if (llm.Top3Resolved == 0 && quant.Top3Resolved == 0)
            {
                return new ReadinessGateDto(
                    AccuracyGateNames.LlmBeatsQuant,
                    AccuracyGateStatuses.Pending,
                    "The latest stored benchmark filled no top-three pick, so the ranking read is silent.");
            }

            var passed = latestEval.DeltaMeanRealizedNetR >= 0m && llm.Top3WinRate >= quant.Top3WinRate;
            var detail =
                $"Stored benchmark {latestEval.EvaluatedAtUtc:yyyy-MM-dd} over " +
                $"{latestEval.SessionsEvaluated} session(s): LLM top-three " +
                $"{FormatRate(llm.Top3WinRate)}% / {FormatR(llm.Top3MeanRealizedNetR)} R vs Quant " +
                $"{FormatRate(quant.Top3WinRate)}% / {FormatR(quant.Top3MeanRealizedNetR)} R.";

            return new ReadinessGateDto(
                AccuracyGateNames.LlmBeatsQuant,
                passed ? AccuracyGateStatuses.Pass : AccuracyGateStatuses.Fail,
                detail);
        }

        var ranking = scorecard.RankingQuality;
        if (ranking is null ||
            ranking.ModelTop3Resolved < MinimumLiveRankingSample ||
            ranking.QuantTop3Resolved == 0)
        {
            return new ReadinessGateDto(
                AccuracyGateNames.LlmBeatsQuant,
                AccuracyGateStatuses.Pending,
                $"No stored benchmark and fewer than {MinimumLiveRankingSample} live top-three " +
                "picks graded. Run the LLM-versus-Quant benchmark in the AI tab.");
        }

        var livePassed = ranking.ModelTop3AverageRealizedNetR >= ranking.QuantTop3AverageRealizedNetR &&
                         ranking.ModelTop3WinRate >= ranking.QuantTop3WinRate;
        var liveDetail =
            $"Live ledger: model top-three {FormatRate(ranking.ModelTop3WinRate)}% / " +
            $"{FormatR(ranking.ModelTop3AverageRealizedNetR)} R over {ranking.ModelTop3Resolved} " +
            $"pick(s) vs quant {FormatRate(ranking.QuantTop3WinRate)}% / " +
            $"{FormatR(ranking.QuantTop3AverageRealizedNetR)} R over {ranking.QuantTop3Resolved}.";

        return new ReadinessGateDto(
            AccuracyGateNames.LlmBeatsQuant,
            livePassed ? AccuracyGateStatuses.Pass : AccuracyGateStatuses.Fail,
            liveDetail);
    }

    private static ReadinessGateDto BuildHoldoutGate(HoldoutAccuracyDto holdout)
    {
        if (!holdout.HasModel)
        {
            return new ReadinessGateDto(
                AccuracyGateNames.HoldoutEdge,
                AccuracyGateStatuses.Pending,
                "No five-year holdout model has been fitted for this book; the prior is still in charge.");
        }

        if (holdout.IsActive)
        {
            return new ReadinessGateDto(
                AccuracyGateNames.HoldoutEdge,
                AccuracyGateStatuses.Pass,
                $"Promoted {holdout.TrainedAtUtc:yyyy-MM-dd} on held-out Brier " +
                $"{FormatScore(holdout.TrainedBrierScore ?? 0m)} vs neutral prior " +
                $"{FormatScore(holdout.BaselineBrierScore ?? 0m)} across " +
                $"{holdout.ValidationSampleCount} held-out trade(s).");
        }

        return new ReadinessGateDto(
            AccuracyGateNames.HoldoutEdge,
            AccuracyGateStatuses.Fail,
            $"Fitted {holdout.TrainedAtUtc:yyyy-MM-dd} but not promoted: held-out Brier " +
            $"{FormatScore(holdout.TrainedBrierScore ?? 0m)} vs neutral prior " +
            $"{FormatScore(holdout.BaselineBrierScore ?? 0m)} across " +
            $"{holdout.ValidationSampleCount} held-out trade(s). The prior prices this book.");
    }

    private static IReadOnlyList<ReadinessGateDto> BuildOverallGates(
        IReadOnlyList<HorizonAccuracyRowDto> rows,
        IndependentBetCount overallBets) =>
        new[]
        {
            BuildOverallSampleSizeGate(overallBets),
            BuildOverallExpectancyGate(rows),
            BuildOverallCalibrationGate(rows),
            CombineGate(rows, AccuracyGateNames.LlmBeatsQuant, "model-versus-quant proof"),
            CombineGate(rows, AccuracyGateNames.HoldoutEdge, "five-year holdout edge")
        };

    /// <summary>
    /// The cross-horizon sample: the union of ticker-sessions the four books share, not the sum of
    /// their rows. One session's tape republished into DAY, WEEK, MONTH and YEAR is one bet in four
    /// places, and summing the books is exactly the arithmetic that made a thin ledger look wide.
    /// </summary>
    private static ReadinessGateDto BuildOverallSampleSizeGate(IndependentBetCount bets)
    {
        // Only explain the gap when there is one: a ledger whose rows and bets agree needs no
        // arithmetic lesson, and an empty ledger has nothing to sum.
        var repetitionNote = bets.ResolvedPicks > bets.ResolvedTickerSessions
            ? $" {bets.ResolvedPicks} graded rows over {bets.ResolvedTickerSessions} bet(s) is the same tape " +
              "counted in more than one book, which is why the two figures differ."
            : string.Empty;

        return new ReadinessGateDto(
            AccuracyGateNames.SampleSize,
            bets.ResolvedTickerSessions >= MinimumResolvedEndorsedPicks
                ? AccuracyGateStatuses.Pass
                : AccuracyGateStatuses.Pending,
            $"{bets.ResolvedTickerSessions} independent bet(s) graded across all four books " +
            $"({bets.ResolvedPicks} endorsed row(s) across {bets.DistinctTickers} name(s)).{repetitionNote} " +
            $"{MinimumResolvedEndorsedPicks} independent bets are needed.");
    }

    private static ReadinessGateDto BuildOverallExpectancyGate(IReadOnlyList<HorizonAccuracyRowDto> rows)
    {
        var resolved = rows.Sum(row => row.Endorsed?.ResolvedCount ?? 0);
        if (resolved == 0)
        {
            return new ReadinessGateDto(
                AccuracyGateNames.PositiveExpectancy,
                AccuracyGateStatuses.Pending,
                "No endorsed pick has resolved on any book yet.");
        }

        var totalRealizedR = rows.Sum(row => row.Endorsed?.TotalRealizedNetR ?? 0m);
        var expectancy = decimal.Round(totalRealizedR / resolved, 2, MidpointRounding.AwayFromZero);

        return new ReadinessGateDto(
            AccuracyGateNames.PositiveExpectancy,
            expectancy > 0m ? AccuracyGateStatuses.Pass : AccuracyGateStatuses.Fail,
            $"{FormatR(expectancy)} R per endorsed pick after fees across {resolved} graded pick(s).");
    }

    private static ReadinessGateDto BuildOverallCalibrationGate(IReadOnlyList<HorizonAccuracyRowDto> rows)
    {
        var forecasted = rows.Sum(row => row.Endorsed?.ForecastedCount ?? 0);
        if (forecasted == 0)
        {
            return new ReadinessGateDto(
                AccuracyGateNames.CalibrationHonest,
                AccuracyGateStatuses.Pending,
                "No endorsed pick has carried a stored probability forecast yet.");
        }

        // Weight by the number of forecasts behind each book, so a four-forecast book cannot outvote
        // a forty-forecast one.
        var weightedBrier = rows.Sum(
            row => (row.Endorsed?.BrierScore ?? 0m) * (row.Endorsed?.ForecastedCount ?? 0)) / forecasted;
        weightedBrier = decimal.Round(weightedBrier, 4, MidpointRounding.AwayFromZero);

        // The endorsed error, not the book error: the gate is about the odds the desk published for
        // the picks it told a reader to take.
        var worstEce = rows
            .Where(row => (row.Endorsed?.ForecastedCount ?? 0) > 0)
            .Select(row => row.Endorsed!.ExpectedCalibrationErrorPct)
            .DefaultIfEmpty(0m)
            .Max();

        var passed = weightedBrier <= MaximumHonestBrierScore &&
                     worstEce <= MaximumHonestCalibrationErrorPct;

        return new ReadinessGateDto(
            AccuracyGateNames.CalibrationHonest,
            passed ? AccuracyGateStatuses.Pass : AccuracyGateStatuses.Fail,
            $"{FormatScore(weightedBrier)} profit Brier across {forecasted} endorsed forecast(s); " +
            $"worst book-level endorsed calibration error {FormatPct(worstEce)}pp.");
    }

    private static ReadinessGateDto CombineGate(
        IReadOnlyList<HorizonAccuracyRowDto> rows,
        string gateName,
        string subject)
    {
        var perBook = rows
            .Select(row => (row.Horizon, Gate: row.Gates.FirstOrDefault(gate => gate.Gate == gateName)))
            .Where(pair => pair.Gate is not null)
            .ToList();

        var failed = perBook
            .Where(pair => pair.Gate!.Status == AccuracyGateStatuses.Fail)
            .Select(pair => pair.Horizon)
            .ToList();
        if (failed.Count > 0)
        {
            return new ReadinessGateDto(
                gateName,
                AccuracyGateStatuses.Fail,
                $"{subject} fails on {string.Join(", ", failed)} — the evidence exists and it is negative.");
        }

        var pending = perBook
            .Where(pair => pair.Gate!.Status == AccuracyGateStatuses.Pending)
            .Select(pair => pair.Horizon)
            .ToList();
        if (pending.Count > 0)
        {
            return new ReadinessGateDto(
                gateName,
                AccuracyGateStatuses.Pending,
                $"{subject} is still missing on {string.Join(", ", pending)}.");
        }

        return new ReadinessGateDto(
            gateName,
            AccuracyGateStatuses.Pass,
            $"{subject} passes on all {perBook.Count} books.");
    }

    private static string VerdictOf(IReadOnlyList<ReadinessGateDto> gates)
    {
        if (gates.Any(gate => gate.Status == AccuracyGateStatuses.Fail))
        {
            return AccuracyVerdicts.Failing;
        }

        return gates.All(gate => gate.Status == AccuracyGateStatuses.Pass)
            ? AccuracyVerdicts.Proven
            : AccuracyVerdicts.Unproven;
    }

    private static string OverallVerdictOf(IReadOnlyList<HorizonAccuracyRowDto> rows)
    {
        if (rows.All(row => row.Verdict == AccuracyVerdicts.Proven))
        {
            return AccuracyVerdicts.Proven;
        }

        return rows.Any(row => row.Verdict == AccuracyVerdicts.Failing)
            ? AccuracyVerdicts.Failing
            : AccuracyVerdicts.Unproven;
    }

    /// <summary>
    /// Grades every stored market call against the benchmark return a fixed window of sessions
    /// later. The call is re-evaluated here rather than read from a stored forecast, so a change to
    /// the deterministic rules re-grades the whole tape instead of leaving two vintages of history in
    /// the same table.
    /// </summary>
    /// <remarks>
    /// The forward return is compounded from each stored session's own benchmark return
    /// (<see cref="DailyMarketSnapshot.IndexReturn1dPct"/>) and only falls back to the PSEi level
    /// ratio when both closes are reported. That matters because Yahoo stopped publishing
    /// <c>PSEI.PS</c> history: the stored level is <c>0</c> on every recent session, so a
    /// level-based grade silently resolved nothing and the report printed <c>0.0%</c> over
    /// <c>0</c> calls — a score of zero for a question nobody had measured. When no benchmark return
    /// exists the report now says <c>UNMEASURABLE</c> and names why.
    /// </remarks>
    private static MarketDirectionAccuracyDto BuildMarketDirection(
        IReadOnlyList<DailyMarketSnapshot> snapshots)
    {
        var ordered = snapshots.OrderBy(snapshot => snapshot.TradeDate).ToList();
        var buckets = new Dictionary<string, CallBucketAccumulator>(StringComparer.Ordinal)
        {
            [MarketDirectionService.RideTheWave] = new CallBucketAccumulator(),
            [MarketDirectionService.BeSelective] = new CallBucketAccumulator(),
            [MarketDirectionService.StayInCash] = new CallBucketAccumulator()
        };

        var sessionsWithBenchmarkReturn = ordered.Count(snapshot => snapshot.IndexReturn1dPct is not null);
        var insideForwardWindow = 0;

        for (var index = 0; index < ordered.Count; index++)
        {
            var snapshot = ordered[index];
            var forecast = MarketDirectionService.Evaluate(snapshot);

            if (!buckets.TryGetValue(forecast.Call, out var bucket))
            {
                bucket = new CallBucketAccumulator();
                buckets[forecast.Call] = bucket;
            }

            var forwardIndex = index + ForwardWindowSessions;
            if (forwardIndex >= ordered.Count)
            {
                // Still inside the forward window: there is not enough stored tape after this call.
                insideForwardWindow++;
                bucket.Add(null);
                continue;
            }

            bucket.Add(ComputeForwardBenchmarkReturnPct(ordered, index, forwardIndex));
        }

        var calls = buckets
            .Select(pair => pair.Value.ToDto(pair.Key))
            .OrderByDescending(row => row.Calls)
            .ThenBy(row => row.Call, StringComparer.Ordinal)
            .ToList();

        // BE_SELECTIVE is a "do less" call, not a directional bet, so it is excluded from the
        // accuracy headline instead of being scored as though it were a forecast.
        var directional = calls.Where(row => !row.IsNeutral).ToList();
        var resolved = directional.Sum(row => row.ResolvedCalls);
        var correct = directional.Sum(row => row.CorrectCalls);
        var accuracy = resolved == 0
            ? 0m
            : decimal.Round((decimal)correct / resolved * 100m, 1, MidpointRounding.AwayFromZero);

        return new MarketDirectionAccuracyDto(
            ForwardWindowSessions,
            ordered.Count,
            resolved,
            correct,
            accuracy,
            calls,
            resolved > 0
                ? MarketDirectionMeasurementStatus.Measured
                : MarketDirectionMeasurementStatus.Unmeasurable,
            BuildMeasurementNote(
                ordered.Count,
                sessionsWithBenchmarkReturn,
                insideForwardWindow,
                resolved),
            sessionsWithBenchmarkReturn);
    }

    /// <summary>
    /// The benchmark's move across the window a call is graded on: compounding each stored session's
    /// own return is the honest read, because the stored levels are 0 while the PSEi history feed is
    /// dark. The level ratio stays as a fallback for older tapes that carry real index closes but no
    /// per-session return.
    /// </summary>
    private static decimal? ComputeForwardBenchmarkReturnPct(
        IReadOnlyList<DailyMarketSnapshot> ordered,
        int fromIndex,
        int toIndex)
    {
        var compounded = 1m;
        var compoundedSessions = 0;

        for (var index = fromIndex + 1; index <= toIndex; index++)
        {
            if (ordered[index].IndexReturn1dPct is not decimal sessionReturn)
            {
                continue;
            }

            compounded *= 1m + (sessionReturn / 100m);
            compoundedSessions++;
        }

        if (compoundedSessions == ForwardWindowSessions)
        {
            return decimal.Round((compounded - 1m) * 100m, 2, MidpointRounding.AwayFromZero);
        }

        var start = ordered[fromIndex].PseiClose;
        var end = ordered[toIndex].PseiClose;

        return start > 0m && end > 0m
            ? decimal.Round((end - start) / start * 100m, 2, MidpointRounding.AwayFromZero)
            : null;
    }

    /// <summary>
    /// Why the market-direction score is what it is. An unmeasured call and a wrong call both print
    /// 0%, and the difference between them is the difference between "we do not know" and "we are
    /// bad at this", so the note always separates them.
    /// </summary>
    private static string BuildMeasurementNote(
        int totalSnapshots,
        int sessionsWithBenchmarkReturn,
        int insideForwardWindow,
        int resolved)
    {
        if (resolved > 0)
        {
            return $"{resolved} directional call(s) graded on a compounded benchmark return over " +
                   $"{ForwardWindowSessions} stored session(s); {sessionsWithBenchmarkReturn} of " +
                   $"{totalSnapshots} snapshot(s) carry a benchmark return.";
        }

        if (totalSnapshots == 0)
        {
            return "No market snapshot is stored yet, so no market call can be graded.";
        }

        if (sessionsWithBenchmarkReturn < ForwardWindowSessions + 1)
        {
            return $"{totalSnapshots} snapshot(s) stored but only {sessionsWithBenchmarkReturn} carry a " +
                   $"benchmark return; grading needs {ForwardWindowSessions + 1} consecutive reported " +
                   "sessions. The calls are unmeasured, not wrong.";
        }

        return $"{totalSnapshots} snapshot(s) stored, but every directional call sits inside the " +
               $"{ForwardWindowSessions}-session forward window ({insideForwardWindow} of them), so there " +
               "is no forward return to grade against yet.";
    }

    private static string FormatR(decimal value) =>
        value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string FormatScore(decimal value) =>
        value.ToString("0.0000", CultureInfo.InvariantCulture);

    private static string FormatPct(decimal value) =>
        value.ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>
    /// A rate stored as a fraction (0.66) printed as a percentage (66.0). Cohorts store fractions and
    /// calibration error stores points, so the two formatters must never be swapped.
    /// </summary>
    private static string FormatRate(decimal fraction) =>
        (fraction * 100m).ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>
    /// One market call's forward returns. Calls and graded calls are counted separately: a call made
    /// in the last window sessions has no forward return yet and must not be graded by default.
    /// </summary>
    private sealed class CallBucketAccumulator
    {
        private readonly List<decimal> _forwardReturns = new();
        private int _calls;

        public void Add(decimal? forwardReturn)
        {
            _calls++;

            if (forwardReturn is decimal value)
            {
                _forwardReturns.Add(value);
            }
        }

        public MarketDirectionCallBucketDto ToDto(string call)
        {
            var resolved = _forwardReturns.Count;
            var isNeutral = call == MarketDirectionService.BeSelective;

            var correct = 0;
            if (!isNeutral && call == MarketDirectionService.RideTheWave)
            {
                correct = _forwardReturns.Count(value => value > 0m);
            }
            else if (!isNeutral && call == MarketDirectionService.StayInCash)
            {
                correct = _forwardReturns.Count(value => value < 0m);
            }

            var accuracy = isNeutral || resolved == 0
                ? 0m
                : decimal.Round((decimal)correct / resolved * 100m, 1, MidpointRounding.AwayFromZero);
            var positiveShare = resolved == 0
                ? 0m
                : decimal.Round(
                    (decimal)_forwardReturns.Count(value => value > 0m) / resolved * 100m,
                    1,
                    MidpointRounding.AwayFromZero);
            var averageReturn = resolved == 0
                ? 0m
                : decimal.Round(_forwardReturns.Average(), 2, MidpointRounding.AwayFromZero);

            return new MarketDirectionCallBucketDto(
                call,
                _calls,
                resolved,
                correct,
                accuracy,
                averageReturn,
                positiveShare,
                isNeutral);
        }
    }
}
