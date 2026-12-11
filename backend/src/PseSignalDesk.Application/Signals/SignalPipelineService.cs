using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;
using PseSignalDesk.Application.AI;
using PseSignalDesk.Application.Analytics;
using PseSignalDesk.Application.Knowledge;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Outcomes;
using PseSignalDesk.Application.Portfolio;
using PseSignalDesk.Application.Research;

namespace PseSignalDesk.Application.Signals;

/// <summary>
/// Orchestrates one daily signal run: market data, quant filtering, LLM ranking,
/// deterministic post-processing and an atomic persistence step.
/// </summary>
public sealed class SignalPipelineService
{
    /// <summary>
    /// Notional position budget used to translate a plan into whole board lots for the
    /// UI. It is a display convention, not a recommendation: the desk never tells a user
    /// how much of their own capital to commit.
    /// </summary>
    public const decimal DefaultPositionBudgetPhp = 100_000m;

    private static readonly JsonSerializerOptions AuditJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IMarketDataProvider _marketDataProvider;
    private readonly QuantitativeFilterService _quantFilter;
    private readonly IOllamaSignalEngine _signalEngine;

    /// <summary>
    /// The same engine seen through the session contract. A test double — or any engine that only
    /// knows the single-book contract — leaves this null, and a session is priced one book at a time.
    /// </summary>
    private readonly IOllamaSignalSessionEngine? _sessionEngine;
    private readonly ISignalRepository _repository;
    private readonly ILogger<SignalPipelineService> _logger;
    private readonly IKnowledgeRetrievalService? _knowledge;
    private readonly ProbabilisticEdgeService _edge;
    private readonly SignalOutcomeService _outcomes;
    private readonly PortfolioService? _portfolio;

    public SignalPipelineService(
        IMarketDataProvider marketDataProvider,
        QuantitativeFilterService quantFilter,
        IOllamaSignalEngine signalEngine,
        ISignalRepository repository,
        ILogger<SignalPipelineService> logger,
        IKnowledgeRetrievalService? knowledge = null,
        ProbabilisticEdgeService? edgeService = null,
        SignalOutcomeService? outcomeService = null,
        PortfolioService? portfolioService = null)
    {
        _marketDataProvider = marketDataProvider;
        _quantFilter = quantFilter;
        _signalEngine = signalEngine;
        _sessionEngine = signalEngine as IOllamaSignalSessionEngine;
        _repository = repository;
        _logger = logger;
        _knowledge = knowledge;
        _edge = edgeService ?? new ProbabilisticEdgeService();
        _outcomes = outcomeService ?? new SignalOutcomeService(repository);
        _portfolio = portfolioService;
    }

    /// <summary>
    /// Runs (or reuses) one horizon's book. A book already stored for the (date, horizon) pair
    /// is returned from storage instead of paying for another ranking: pressing Run twice would
    /// otherwise spend the same model budget twice and change nothing.
    /// </summary>
    public Task<SignalRunDto> RunAsync(
        DateOnly runDate,
        SignalHorizon horizon,
        CancellationToken cancellationToken = default) =>
        RunAsync(runDate, horizon, force: false, cancellationToken);

    /// <summary>
    /// Runs one horizon's book. <paramref name="force"/> <c>true</c> regenerates a stored book —
    /// the terminal's deliberate "re-run this day" — while the default reuses what is stored.
    /// </summary>
    public async Task<SignalRunDto> RunAsync(
        DateOnly runDate,
        SignalHorizon horizon,
        bool force,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await _repository.GetSnapshotAsync(runDate, cancellationToken);
        IReadOnlyList<StockDailyMetric> metrics = snapshot is null
            ? Array.Empty<StockDailyMetric>()
            : await _repository.GetMetricsAsync(runDate, cancellationToken);

        // A stored book is finished work. Checking before the fetch keeps a repeat press from
        // re-downloading the tape as well as from re-ranking it.
        if (!force &&
            await TryBuildStoredRunAsync(runDate, horizon, snapshot, metrics, cancellationToken) is { } storedRun)
        {
            return storedRun;
        }

        var tape = await LoadTapeAsync(runDate, horizon, snapshot, metrics, cancellationToken);

        // A Saturday request is served by Friday's close, so the feed re-dates the run. If that
        // resolved session already has a book, reuse it: the tape was just re-downloaded, but paying
        // the model to rewrite the same session would add nothing.
        if (!force && tape.FreshFetch &&
            await TryBuildStoredRunAsync(tape.RunDate, horizon, tape.Snapshot, tape.Metrics, cancellationToken) is { } resolvedRun)
        {
            return resolvedRun;
        }

        var prepared = await PrepareBookAsync(tape, horizon, cancellationToken);
        var result = await _signalEngine.GenerateSignalAsync(prepared.Request, cancellationToken);

        return await FinalizeBookAsync(prepared, result, cancellationToken);
    }

    /// <summary>
    /// Produces the whole session — the same four books the scheduler stamps after the close, in the
    /// desk's reporting order (DAY, WEEK, MONTH, YEAR). Each book already stored is reused, so a
    /// second call resumes a partial session instead of paying for the finished books again.
    /// <para>
    /// The books that still need pricing are ranked together in one model call when the engine
    /// supports it: the tape, the regime, the breadth and the macro dials are then bought once
    /// instead of once per book. A book the session did not produce — or a session call that failed
    /// outright — is re-asked on its own, so one bad book never costs the other three. One horizon
    /// failing still leaves the completed books stored; the caller retries and only the missing one
    /// is paid for.
    /// </para>
    /// </summary>
    public async Task<IReadOnlyList<SignalRunDto>> RunAllAsync(
        DateOnly runDate,
        bool force = false,
        CancellationToken cancellationToken = default)
    {
        var horizons = ProbabilisticEdgeService.AllHorizons;
        var snapshot = await _repository.GetSnapshotAsync(runDate, cancellationToken);
        IReadOnlyList<StockDailyMetric> metrics = snapshot is null
            ? Array.Empty<StockDailyMetric>()
            : await _repository.GetMetricsAsync(runDate, cancellationToken);

        var runs = new Dictionary<SignalHorizon, SignalRunDto>(horizons.Count);
        var pending = new List<SignalHorizon>(horizons.Count);

        foreach (var horizon in horizons)
        {
            if (!force &&
                await TryBuildStoredRunAsync(runDate, horizon, snapshot, metrics, cancellationToken) is { } stored)
            {
                runs[horizon] = stored;
                continue;
            }

            pending.Add(horizon);
        }

        if (pending.Count == 0)
        {
            return horizons.Select(horizon => runs[horizon]).ToList();
        }

        // One tape for the whole session: the same snapshot, the same metrics, the same breadth.
        var tape = await LoadTapeAsync(runDate, horizons[0], snapshot, metrics, cancellationToken);

        if (tape.FreshFetch && tape.RunDate != runDate)
        {
            var stillPending = new List<SignalHorizon>(pending.Count);

            foreach (var horizon in pending)
            {
                if (!force &&
                    await TryBuildStoredRunAsync(tape.RunDate, horizon, tape.Snapshot, tape.Metrics, cancellationToken) is { } resolved)
                {
                    runs[horizon] = resolved;
                    continue;
                }

                stillPending.Add(horizon);
            }

            pending = stillPending;
        }

        var prepared = new List<PreparedBook>(pending.Count);
        var failures = new List<Exception>();

        foreach (var horizon in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                prepared.Add(await PrepareBookAsync(tape, horizon, cancellationToken));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // A horizon that cannot even be screened must not cost the other three their run.
                failures.Add(ex);
                _logger.LogError(ex, "The {Horizon} book could not be prepared for {Date}.", horizon, runDate);
            }
        }

        if (prepared.Count > 0)
        {
            foreach (var (book, result) in await GenerateBooksAsync(prepared, failures, cancellationToken))
            {
                try
                {
                    runs[book.Horizon] = await FinalizeBookAsync(book, result, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failures.Add(ex);
                    _logger.LogError(
                        ex,
                        "The {Horizon} book failed after its ranking came back for {Date}.",
                        book.Horizon,
                        runDate);
                }
            }
        }

        if (failures.Count > 0)
        {
            // The books that did complete are already stored, so the caller's retry only pays for the
            // ones that failed; the first error is still reported as the session's error.
            ExceptionDispatchInfo.Capture(failures[0]).Throw();
        }

        return horizons.Select(horizon => runs[horizon]).ToList();
    }

    /// <summary>
    /// One day's market state as the desk sees it. <see cref="FreshFetch"/> says the tape came off
    /// the wire during this call (so the session date may have been re-dated by the feed), and
    /// <see cref="BarrierStatsByTicker"/> is only valid for <see cref="FanoutHorizon"/>: barrier
    /// geometry is a function of the horizon, and a book never grades itself on another book's bars.
    /// <see cref="OutcomesGraded"/> makes the forward-outcome pass idempotent across the four books
    /// a session prices, so one tape grades the ledger once.
    /// </summary>
    private sealed record SessionTape(
        DateOnly RunDate,
        DailyMarketSnapshot Snapshot,
        IReadOnlyList<StockDailyMetric> Metrics,
        bool FreshFetch,
        SignalHorizon FanoutHorizon,
        IReadOnlyDictionary<string, BarrierStatistics>? BarrierStatsByTicker)
    {
        /// <summary>True once the ledger has been graded against this tape.</summary>
        public bool OutcomesGraded { get; set; }
    }

    /// <summary>
    /// One book, fully prepared: its own disclosure window, candidate screen, playbooks, track record
    /// and order-ticket context, plus the request the engine will see. Prepared before any model call,
    /// so a session can ask for all four books at once and still build each from its own inputs.
    /// </summary>
    private sealed record PreparedBook(
        DateOnly RunDate,
        SignalHorizon Horizon,
        DailyMarketSnapshot Snapshot,
        IReadOnlyList<StockDailyMetric> HorizonMetrics,
        IReadOnlyList<StockDailyMetric> Candidates,
        IReadOnlyList<ScreenDecision> ScreenDecisions,
        SignalRun? PreviousRun,
        IReadOnlyList<KnowledgeSnippet> Playbooks,
        MarketBreadth Breadth,
        IReadOnlyList<SectorRotationDto> SectorRotation,
        LearnedEdgeModel? LearnedModel,
        decimal CalibrationOffsetPct,
        IReadOnlyDictionary<string, BarrierStatistics>? BarrierStatsByTicker,
        IReadOnlyDictionary<string, StockFundamentalsDto> Fundamentals,
        IReadOnlyDictionary<string, InsiderActivitySummaryDto> Insiders,
        IReadOnlyDictionary<string, ForeignFlowStreakDto> ForeignStreaks,
        IReadOnlyDictionary<string, TickerResearchNoteSummaryDto> ResearchNotes,
        IReadOnlyDictionary<string, PeerValuationContextDto> PeerValuation,
        IReadOnlyList<string> DataQualityWarnings,
        BookSizingSnapshot? Book,
        OllamaSignalRequest Request);

    /// <summary>
    /// The day's tape: the stored snapshot and metrics when the desk already has them, otherwise one
    /// live fetch that is attributed, merged with the rolling disclosure history and persisted.
    /// Shared by every book of a session, so the exchange is read once per call —
    /// <paramref name="fanoutHorizon"/> is the horizon whose screen orders the per-company disclosure
    /// fan-out, exactly as the per-horizon loop did for its first book.
    /// </summary>
    private async Task<SessionTape> LoadTapeAsync(
        DateOnly requestedDate,
        SignalHorizon fanoutHorizon,
        DailyMarketSnapshot? snapshot,
        IReadOnlyList<StockDailyMetric> metrics,
        CancellationToken cancellationToken)
    {
        var runDate = requestedDate;
        var freshFetch = false;
        IReadOnlyDictionary<string, BarrierStatistics>? barrierStatsByTicker = null;

        if (snapshot is null || metrics.Count == 0)
        {
            var batch = await _marketDataProvider.FetchAsync(runDate, cancellationToken);
            if (batch.Stocks.Count == 0)
            {
                throw new MarketDataUnavailableException(
                    $"No live PSE market data is available for {runDate:yyyy-MM-dd}. Try another trading day once the exchange session has closed.");
            }

            // The feed dates the batch by the session it actually returned (the newest PSEI bar),
            // not by the calendar day that was requested. A Saturday request is served by Friday's
            // close, so the run, the snapshot and every downstream grade must carry Friday's date;
            // otherwise a run is stored under a day that never traded and the drift chain breaks.
            if (batch.TradeDate != runDate)
            {
                _logger.LogWarning(
                    "Requested the {Requested:yyyy-MM-dd} session but the live feed returned {Session:yyyy-MM-dd}; the run is dated by the exchange session.",
                    runDate,
                    batch.TradeDate);

                runDate = batch.TradeDate;
            }

            metrics = _quantFilter.EvaluateBatch(batch);
            if (metrics.Count == 0)
            {
                throw new MarketDataUnavailableException(
                    $"None of the {batch.Stocks.Count} live tickers had enough history to compute the 200-day trend for {runDate:yyyy-MM-dd}.");
            }

            var fetchProfile = HorizonProfile.For(fanoutHorizon);
            barrierStatsByTicker = batch.Stocks
                .Where(stock => stock.Bars.Count >= ProbabilisticEdgeService.MinimumHistoryBars)
                .ToDictionary(
                    stock => stock.Ticker,
                    stock => ProbabilisticEdgeService.ComputeBarrierStatistics(stock.Bars, fetchProfile),
                    StringComparer.OrdinalIgnoreCase);

            // Attribution before disqualification: the market-wide Edge page has no company
            // column, so the screened names are re-read through their own company listing. This
            // is what puts a rights offering or a tender offer in front of the trap screen
            // instead of leaving it dependent on a headline that names its issuer.
            //
            // The fan-out is ordered by the same rank score the candidate list will use, so the
            // institutional sleeve cannot promote a name past the fan-out limit and leave its own
            // filings unread. This context only orders that fetch; the authoritative one for
            // ranking and pricing is loaded after today's metrics are persisted.
            var fanoutOrderingContext = await LoadPreScreenInstitutionalContextAsync(runDate, metrics, cancellationToken);
            metrics = await EnrichCompanyDisclosuresAsync(
                runDate,
                fanoutHorizon,
                metrics,
                fanoutOrderingContext,
                cancellationToken);

            // A one-day Edge page rolls over. Merge what is stored for the tickers into today's
            // filings before persisting, so an active rights offering or tender offer keeps
            // disqualifying the name for the following sessions.
            metrics = await MergeRollingDisclosuresAsync(runDate, metrics, cancellationToken);
            freshFetch = true;

            // Breadth is derived from the metrics that were just computed, so the snapshot,
            // the prompt and every pick in this run share one number.
            var breadth = QuantitativeFilterService.ComputeMarketBreadth(metrics);
            batch = batch with
            {
                Breadth = breadth,
                SectorRotation = SectorRotationService.Compute(metrics)
            };

            await _repository.SaveMarketDataAsync(batch, metrics, cancellationToken);
            snapshot = MarketDataMapper.ToSnapshot(batch);

            _logger.LogInformation(
                "Market data for {Date} stored from {Source} ({Tickers} tickers, {Metrics} metrics).",
                runDate,
                batch.Source,
                batch.Stocks.Count,
                metrics.Count);
        }

        if (!freshFetch)
        {
            // Stored sessions keep the full rolling history on their own rows; rebuild the view
            // so an old session still shows the filings that were in force on that day.
            metrics = await MergeRollingDisclosuresAsync(runDate, metrics, cancellationToken);
        }

        return new SessionTape(
            runDate,
            snapshot!,
            metrics,
            freshFetch,
            fanoutHorizon,
            barrierStatsByTicker);
    }

    /// <summary>
    /// Grades every open pick and funnel row in the ledger against the sessions now stored, for all
    /// four horizons. Runs at most once per session tape and never fails the run: a grading error is
    /// logged and the ledger stays open rather than costing the desk its live book.
    /// </summary>
    /// <remarks>
    /// The horizon argument is deliberately <c>null</c>. Grading per horizon is what let three of the
    /// four books go ungraded while only the WEEK book ran: the tape had resolved those picks, but no
    /// pass ever asked. The cost is bounded — one read of the runs, one read of the stored metrics
    /// from the earliest open row, and one write per changed row — and it is paid once per session.
    /// </remarks>
    private async Task GradeOpenOutcomesAsync(SessionTape tape, CancellationToken cancellationToken)
    {
        if (tape.OutcomesGraded)
        {
            return;
        }

        tape.OutcomesGraded = true;

        try
        {
            var graded = await _outcomes.ResolveOpenSignalsAsync(horizon: null, cancellationToken);

            if (graded > 0)
            {
                _logger.LogInformation(
                    "Graded {Count} open pick(s) across all four books against the {Date} session.",
                    graded,
                    tape.RunDate);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Forward-outcome grading failed before the {Date} run; the ledger stays open.",
                tape.RunDate);
        }
    }

    /// <summary>
    /// Everything one book needs before the model is asked: its own disclosure window, its candidate
    /// screen, its playbooks, its own track record and its order-ticket context, assembled into the
    /// request the engine sees. Pure reads apart from the enrichment calls, so preparing four books
    /// costs no model budget.
    /// </summary>
    private async Task<PreparedBook> PrepareBookAsync(
        SessionTape tape,
        SignalHorizon horizon,
        CancellationToken cancellationToken)
    {
        var runDate = tape.RunDate;
        var snapshot = tape.Snapshot;
        var metrics = tape.Metrics;
        var profile = HorizonProfile.For(horizon);

        // The persisted row keeps the full 120-day history. Each book only sees its own window,
        // so a DAY run is not blocked by a rights offering that expired a month ago, while a
        // YEAR run still carries the whole quarter's corporate actions.
        var horizonMetrics = metrics
            .Select(metric => metric.WithDisclosures(MarketDataMapper.SerializeDisclosures(
                QuantitativeFilterService.ScopeDisclosures(
                    MarketDataMapper.DeserializeDisclosures(metric.RecentDisclosuresJson),
                    runDate,
                    profile.DisclosureLookbackDays))))
            .ToList();

        // A stored session may predate breadth tracking; recompute it from its own metrics
        // so the prompt and the UI never fall back to a blank tape.
        var computedBreadth = QuantitativeFilterService.ComputeMarketBreadth(metrics);
        snapshot.BreadthAboveSma50Pct ??= computedBreadth.AboveSma50Pct;
        snapshot.BreadthAboveSma200Pct ??= computedBreadth.AboveSma200Pct;
        snapshot.Stage2Count ??= computedBreadth.Stage2Count;
        snapshot.EvaluatedStockCount ??= computedBreadth.EvaluatedStockCount;

        // Sector rotation is a pure function of today's metrics, so it is always recomputed
        // for the run and only persisted when the stored session has no rotation yet. That
        // keeps a re-run of an old session consistent with its own metrics.
        var sectorRotation = SectorRotationService.Compute(metrics);
        snapshot.SectorRotationJson ??= MarketDataMapper.SerializeSectorRotation(sectorRotation);

        var marketBreadth = new MarketBreadth(
            snapshot.BreadthAboveSma50Pct,
            snapshot.BreadthAboveSma200Pct,
            snapshot.Stage2Count ?? 0,
            snapshot.EvaluatedStockCount ?? metrics.Count);

        // Before grading today's list, grade every earlier pick that now has forward history —
        // across all four books, not only the one being priced. A desk that runs its WEEK book
        // every day would otherwise leave its DAY/MONTH/YEAR rows frozen on the day that book last
        // ran, and a frozen row is not neutral evidence: it hides an outcome the stored tape has
        // already decided. The pass runs once per tape, because a session prices up to four books.
        await GradeOpenOutcomesAsync(tape, cancellationToken);

        var preScreenContext = await LoadPreScreenInstitutionalContextAsync(runDate, horizonMetrics, cancellationToken);

        // Two stateful refusals sit in front of the ranking. The hard-trap memory is read from the full
        // stored history rather than this book's news window, so a tender offer or a rights issue keeps
        // disqualifying the name after the window has rolled past it. The cooldown refuses a name this
        // book just stopped out on, for as many sessions as the horizon's own entry window.
        var hardTrapMemory = QuantitativeFilterService.BuildHardTrapMemory(metrics);
        var stopOutCooldown = await LoadStopOutCooldownAsync(runDate, horizon, profile, cancellationToken);

        // One screen call, two outputs: the capped candidate list the model sees and the disposition
        // of every name it did not. The second is what makes the filter itself gradeable.
        var screen = _quantFilter.Screen(
            horizonMetrics,
            horizon,
            QuantitativeFilterService.MaxCandidates,
            preScreenContext.Count > 0 ? preScreenContext : null,
            hardTrapMemory,
            stopOutCooldown);
        var candidates = screen.Candidates;
        if (candidates.Count == 0)
        {
            throw new MarketDataUnavailableException(
                "No ticker cleared the PHP 5,000,000 average 20-day turnover floor and the structural trap " +
                "screen (rights offerings, tender offers, trading halts) for this trading day.");
        }

        var previousRun = await _repository.GetPreviousRunAsync(runDate, horizon, cancellationToken);
        var playbooks = await RetrievePlaybooksAsync(horizon, candidates, cancellationToken);
        var dataQualityWarnings = BuildDataQualityWarnings(snapshot, horizonMetrics);
        var learnedModel = await LoadLearnedEdgeModelAsync(horizon, cancellationToken);
        var calibrationOffsetPct = await LoadCalibrationOffsetPctAsync(horizon, cancellationToken);

        var (fundamentalsByTicker, insidersByTicker, foreignStreaksByTicker, upcomingMacroEvents, researchNotesByTicker, peerValuationByTicker, disclosureExcerptsByTicker) =
            await LoadInstitutionalContextAsync(runDate, horizon, candidates, horizonMetrics, snapshot.UsdPhp, cancellationToken);

        // The fresh barriers belong to the horizon whose screen ordered the fan-out. Every other book
        // restores its own geometry from its stored row, exactly as a no-fetch run always did.
        var barrierStatsByTicker = tape.FanoutHorizon == horizon ? tape.BarrierStatsByTicker : null;

        if (barrierStatsByTicker is null)
        {
            var restored = new Dictionary<string, BarrierStatistics>(StringComparer.OrdinalIgnoreCase);
            foreach (var candidate in candidates)
            {
                var stats = MarketDataMapper.DeserializeBarrierStats(candidate.BarrierStatsJson, horizon);
                if (stats is { Trials: > 0 })
                {
                    restored[candidate.Ticker] = stats;
                }
            }

            if (restored.Count > 0)
            {
                barrierStatsByTicker = restored;
            }
        }

        BookSizingSnapshot? book = null;
        if (_portfolio is not null)
        {
            try
            {
                book = await _portfolio.GetBookSizingSnapshotAsync(cancellationToken, horizon);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Order-ticket context unavailable for this run; prompt and picks omit live book state.");
            }
        }

        var request = BuildRequest(
            snapshot,
            horizon,
            candidates,
            previousRun,
            playbooks,
            marketBreadth,
            sectorRotation,
            await LoadDeskMemoryAsync(horizon, cancellationToken),
            await LoadTrainedModelSummaryAsync(horizon, cancellationToken),
            dataQualityWarnings,
            learnedModel,
            calibrationOffsetPct,
            barrierStatsByTicker,
            fundamentalsByTicker,
            insidersByTicker,
            foreignStreaksByTicker,
            upcomingMacroEvents,
            researchNotesByTicker,
            peerValuationByTicker,
            disclosureExcerptsByTicker,
            book?.ToPromptContext(),
            book);

        return new PreparedBook(
            runDate,
            horizon,
            snapshot,
            horizonMetrics,
            candidates,
            screen.Decisions,
            previousRun,
            playbooks,
            marketBreadth,
            sectorRotation,
            learnedModel,
            calibrationOffsetPct,
            barrierStatsByTicker,
            fundamentalsByTicker,
            insidersByTicker,
            foreignStreaksByTicker,
            researchNotesByTicker,
            peerValuationByTicker,
            dataQualityWarnings,
            book,
            request);
    }

    /// <summary>
    /// The names this book stopped out on inside the horizon's own entry window, mapped to the session
    /// that ended the plan. A failed read must not cost a live run: the screen then runs without the
    /// cooldown, exactly as it did before the rule existed, and the omission is logged rather than
    /// silently treated as "no stop-outs".
    /// </summary>
    private async Task<IReadOnlyDictionary<string, DateOnly>?> LoadStopOutCooldownAsync(
        DateOnly runDate,
        SignalHorizon horizon,
        HorizonProfile profile,
        CancellationToken cancellationToken)
    {
        try
        {
            var cooldown = await _outcomes.BuildStopOutCooldownAsync(
                horizon,
                runDate,
                profile.MaxEntryWaitBars,
                cancellationToken);

            return cooldown.Count == 0 ? null : cooldown;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Stop-out cooldown unavailable for the {Date} {Horizon} run; the screen runs without it.",
                runDate,
                horizon);

            return null;
        }
    }

    /// Builds the run from one book's answer, stamps its provenance and stores it. The deterministic
    /// tail — plan normalisation, the fee-adjusted reward gate, the server-owned odds, drift and
    /// drops — is identical whether the answer came from a one-book call or from a session batch.
    /// </summary>
    private async Task<SignalRunDto> FinalizeBookAsync(
        PreparedBook book,
        OllamaSignalResult result,
        CancellationToken cancellationToken)
    {
        var run = BuildRun(
            book.RunDate,
            book.Horizon,
            book.HorizonMetrics,
            book.Candidates,
            book.ScreenDecisions,
            book.PreviousRun,
            result.Output,
            book.Playbooks,
            book.Snapshot.MarketRegime,
            book.Breadth,
            book.SectorRotation,
            book.Snapshot.Us10YClosePct,
            book.Snapshot.NetForeignFlowPhp,
            book.LearnedModel,
            book.CalibrationOffsetPct,
            book.BarrierStatsByTicker,
            book.Snapshot.PseiRealizedVol20dPct,
            book.Fundamentals,
            book.Insiders,
            book.ForeignStreaks,
            book.PeerValuation);

        // Provenance travels with the book: which model, which prompt, which sampling settings
        // and what it cost. Without it a ranking can never be compared with another one.
        ApplyModelProvenance(run, result.Metadata);
        await _repository.SaveSignalRunAsync(run, cancellationToken);

        _logger.LogInformation(
            "Signal run {Date} {Horizon} completed with {Engine}{Batch}: {Items} picks and {Drops} drops.",
            book.RunDate,
            book.Horizon,
            _signalEngine.EngineName,
            result.Metadata.PromptBatchId is null
                ? string.Empty
                : $" (session batch of {result.Metadata.PromptBatchSize})",
            run.Items.Count,
            run.Drops.Count);

        var metricsByTicker = book.HorizonMetrics.ToDictionary(m => m.Ticker, StringComparer.OrdinalIgnoreCase);

        return SignalRunMapper.ToDto(
            run,
            metricsByTicker,
            book.Book,
            book.DataQualityWarnings,
            book.Fundamentals,
            book.Insiders,
            book.ForeignStreaks,
            book.ResearchNotes);
    }

    /// <summary>
    /// Asks the model for every prepared book. More than one book is sent as a single session call
    /// when the engine supports it, and the books the session did not produce are re-asked on their
    /// own. A session call that fails outright falls back to the per-book loop, so batching can only
    /// ever save tokens — never a book.
    /// </summary>
    private async Task<IReadOnlyList<(PreparedBook Book, OllamaSignalResult Result)>> GenerateBooksAsync(
        IReadOnlyList<PreparedBook> books,
        List<Exception> failures,
        CancellationToken cancellationToken)
    {
        if (books.Count == 1 || _sessionEngine is null)
        {
            return await GenerateEachBookAsync(books, failures, cancellationToken);
        }

        try
        {
            var requests = books.Select(book => book.Request).ToList();
            var session = await _sessionEngine.GenerateSessionAsync(
                new OllamaSessionRequest(books[0].RunDate, requests),
                cancellationToken);

            var results = new List<(PreparedBook Book, OllamaSignalResult Result)>(books.Count);
            var missing = new List<PreparedBook>();

            foreach (var book in books)
            {
                if (session.Books.TryGetValue(book.Horizon, out var output))
                {
                    results.Add((book, new OllamaSignalResult(output, session.Metadata)));
                    continue;
                }

                missing.Add(book);
            }

            if (missing.Count > 0)
            {
                _logger.LogWarning(
                    "The session call did not produce {Missing} book(s); they are priced one at a time.",
                    string.Join(", ", missing.Select(book => book.Horizon)));

                results.AddRange(await GenerateEachBookAsync(missing, failures, cancellationToken));
            }

            return results;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OllamaConfigurationException)
        {
            // A missing key (or an unusable endpoint) is not something a smaller prompt can fix.
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "The one-call session failed; the {Count} books of this session are priced one at a time instead.",
                books.Count);

            return await GenerateEachBookAsync(books, failures, cancellationToken);
        }
    }

    private async Task<IReadOnlyList<(PreparedBook Book, OllamaSignalResult Result)>> GenerateEachBookAsync(
        IReadOnlyList<PreparedBook> books,
        List<Exception> failures,
        CancellationToken cancellationToken)
    {
        var results = new List<(PreparedBook Book, OllamaSignalResult Result)>(books.Count);

        foreach (var book in books)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                results.Add((book, await _signalEngine.GenerateSignalAsync(book.Request, cancellationToken)));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // One book's model failure does not stop the others: its error is reported and the
                // rest are still priced and stored.
                failures.Add(ex);
                _logger.LogError(
                    ex,
                    "The {Horizon} book could not be priced on its own for {Date}.",
                    book.Horizon,
                    book.RunDate);
            }
        }

        return results;
    }

    /// <summary>
    /// The stored book for this (date, horizon), mapped into the same DTO a fresh run returns, or
    /// <c>null</c> when the desk has not priced that session yet. The order-ticket context is
    /// best-effort: a blotter read failure hides the tickets instead of failing a stored run.
    /// </summary>
    private async Task<SignalRunDto?> TryBuildStoredRunAsync(
        DateOnly runDate,
        SignalHorizon horizon,
        DailyMarketSnapshot? snapshot,
        IReadOnlyList<StockDailyMetric> metrics,
        CancellationToken cancellationToken)
    {
        var stored = await _repository.GetRunAsync(runDate, horizon, cancellationToken);

        if (stored is null)
        {
            return null;
        }

        _logger.LogInformation(
            "The {Date} {Horizon} book already exists (run {RunId}); returning it instead of calling the model again. Pass force=true to regenerate.",
            stored.RunDate,
            horizon,
            stored.Id);

        BookSizingSnapshot? book = null;

        if (_portfolio is not null)
        {
            try
            {
                book = await _portfolio.GetBookSizingSnapshotAsync(cancellationToken, horizon);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Order-ticket context unavailable for the stored {Horizon} run.", horizon);
            }
        }

        var metricsByTicker = metrics.ToDictionary(m => m.Ticker, StringComparer.OrdinalIgnoreCase);

        return SignalRunMapper.ToDto(
            stored,
            metricsByTicker,
            book,
            BuildDataQualityWarnings(snapshot, metrics),
            reused: true);
    }

    public static IReadOnlyList<string> BuildDataQualityWarnings(
        DailyMarketSnapshot? snapshot,
        IReadOnlyList<StockDailyMetric> metrics)
    {
        var warnings = new List<string>(3);

        if (snapshot is not null && (snapshot.PseiClose <= 0m || snapshot.PseiSma50 <= 0m))
        {
            warnings.Add(snapshot.IndexVsSma50Pct.HasValue
                ? "PSEi index level/averages are unreported; trend regime is read from the 12-heavyweight proxy."
                : "PSEi level or moving averages are unreported (proxy fallback active); treat index trend signals cautiously.");
        }

        if (snapshot is not null && snapshot.NetForeignFlowPhp is null)
        {
            warnings.Add(
                "Official PSE Daily Quotation Report foreign flow is unreported for this session; do not infer foreign buying or selling.");
        }

        if (metrics.Count > 0 &&
            metrics.All(metric => MarketDataMapper.DeserializeDisclosures(metric.RecentDisclosuresJson).Count == 0))
        {
            warnings.Add(
                "Zero PSE Edge disclosures were attributed this session; disclosure-based trap flags are unenforced.");
        }

        return warnings;
    }

    /// <summary>
    /// Pulls the mandatory PSE guardrails plus the best horizon/sector/trap-matched
    /// playbook sections for this run. Retrieval is an enhancement: if the knowledge base
    /// is unavailable the run continues ungrounded rather than failing a live signal.
    /// </summary>
    private async Task<IReadOnlyList<KnowledgeSnippet>> RetrievePlaybooksAsync(
        SignalHorizon horizon,
        IReadOnlyList<StockDailyMetric> candidates,
        CancellationToken cancellationToken)
    {
        if (_knowledge is null)
        {
            return Array.Empty<KnowledgeSnippet>();
        }

        var profile = HorizonProfile.For(horizon);
        var tickers = string.Join(", ", candidates.Take(8).Select(c => $"{c.Ticker} ({c.Sector})"));
        var trapFlags = candidates
            .SelectMany(candidate => PseDisclosureClassifier.DetectTrapFlags(
                MarketDataMapper.DeserializeDisclosures(candidate.RecentDisclosuresJson)))
            .Distinct()
            .ToList();

        var query = new KnowledgeQuery(
            $"{profile.Mission} Candidates: {tickers}.",
            horizon,
            candidates.Count > 0 ? candidates[0].Sector : null,
            trapFlags,
            Tickers: candidates.Take(12).Select(c => c.Ticker).ToList());

        try
        {
            var snippets = await _knowledge.RetrieveAsync(query, cancellationToken);

            _logger.LogInformation(
                "Retrieved {Snippets} knowledge-base sections for the {Horizon} run.",
                snippets.Count,
                horizon);

            return snippets;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Knowledge-base retrieval failed for the {Horizon} run; the prompt will carry no playbook citations.",
                horizon);
            return Array.Empty<KnowledgeSnippet>();
        }
    }

    private OllamaSignalRequest BuildRequest(
        DailyMarketSnapshot snapshot,
        SignalHorizon horizon,
        IReadOnlyList<StockDailyMetric> candidates,
        SignalRun? previousRun,
        IReadOnlyList<KnowledgeSnippet> playbooks,
        MarketBreadth breadth,
        IReadOnlyList<SectorRotationDto> sectorRotation,
        DeskMemorySummary? deskMemory = null,
        TrainedModelSummaryDto? learnedModelSummary = null,
        IReadOnlyList<string>? dataQualityWarnings = null,
        LearnedEdgeModel? learnedEdge = null,
        decimal calibrationOffsetPct = 0m,
        IReadOnlyDictionary<string, BarrierStatistics>? barrierStatsByTicker = null,
        IReadOnlyDictionary<string, StockFundamentalsDto>? fundamentalsByTicker = null,
        IReadOnlyDictionary<string, InsiderActivitySummaryDto>? insidersByTicker = null,
        IReadOnlyDictionary<string, ForeignFlowStreakDto>? foreignStreaksByTicker = null,
        IReadOnlyList<MacroCalendarEventDto>? upcomingMacroEvents = null,
        IReadOnlyDictionary<string, TickerResearchNoteSummaryDto>? researchNotesByTicker = null,
        IReadOnlyDictionary<string, PeerValuationContextDto>? peerValuationByTicker = null,
        IReadOnlyDictionary<string, IReadOnlyList<DisclosureExcerptDto>>? disclosureExcerptsByTicker = null,
        PromptBookContextDto? bookContext = null,
        BookSizingSnapshot? bookSnapshot = null)
    {
        var profile = HorizonProfile.For(horizon);
        var yesterday = previousRun is null
            ? new List<PriorSignalInput>()
            : previousRun.Items
                .OrderBy(i => i.Rank)
                .Select(i => new PriorSignalInput(
                    i.Ticker,
                    i.Rank,
                    i.ConvictionScore,
                    i.EntryPrice,
                    i.StopLoss,
                    i.TargetPrice,
                    i.Thesis))
                .ToList();

        var sectorScoreByName = sectorRotation
            .ToDictionary(s => s.Sector, s => s.CompositeScore, StringComparer.OrdinalIgnoreCase);

        var candidateInputs = candidates.Select(candidate =>
        {
            var quadrant = SectorRotationService.QuadrantFor(sectorRotation, candidate.Sector);
            StockFundamentalsDto? candidateFundamentals = null;
            fundamentalsByTicker?.TryGetValue(candidate.Ticker, out candidateFundamentals);
            InsiderActivitySummaryDto? candidateInsiders = null;
            insidersByTicker?.TryGetValue(candidate.Ticker, out candidateInsiders);
            ForeignFlowStreakDto? candidateStreak = null;
            foreignStreaksByTicker?.TryGetValue(candidate.Ticker, out candidateStreak);
            TickerResearchNoteSummaryDto? candidateNotes = null;
            researchNotesByTicker?.TryGetValue(candidate.Ticker, out candidateNotes);
            PeerValuationContextDto? candidatePeerVal = null;
            peerValuationByTicker?.TryGetValue(candidate.Ticker, out candidatePeerVal);
            IReadOnlyList<DisclosureExcerptDto>? candidateExcerpts = null;
            disclosureExcerptsByTicker?.TryGetValue(candidate.Ticker, out candidateExcerpts);

            // One context drives both the score printed in the prompt and the edge request below,
            // so the model cannot read a rank that disagrees with the order it was given.
            var institutionalContext = BuildFundamentalEdgeContext(
                candidateFundamentals,
                candidatePeerVal,
                candidateInsiders,
                candidateStreak);

            var input = MarketDataMapper.ToCandidate(
                candidate,
                quadrant,
                profile,
                candidateFundamentals,
                candidateInsiders,
                candidateStreak,
                candidateNotes,
                candidatePeerVal,
                candidateExcerpts,
                institutionalContext);

            if (input.ReferenceEntryPrice is decimal refEntry &&
                input.ReferenceStopLoss is decimal refStop &&
                input.ReferenceTargetPrice is decimal refTarget &&
                refEntry > 0m)
            {
                var tickSpreadPct = PseBoardLotService.ComputeTickSpreadRate(refEntry) * 100m;
                var effectiveFeeRate = PseBoardLotService.ComputeEffectiveRoundTripFeeRate(
                    refEntry,
                    DefaultPositionBudgetPhp,
                    candidate.AvgTurnover20dPhp,
                    candidate.AtrPct);
                var foreignRatio = candidate.NetForeignTodayPhp is decimal netForeign &&
                                   candidate.AvgTurnover20dPhp > 0m
                    ? netForeign / candidate.AvgTurnover20dPhp
                    : (decimal?)null;
                var sectorScore = sectorScoreByName.TryGetValue(candidate.Sector, out var sc) ? sc : (decimal?)null;

                BarrierStatistics? bStats = null;
                if (barrierStatsByTicker is not null &&
                    barrierStatsByTicker.TryGetValue(candidate.Ticker, out var resolvedStats) &&
                    resolvedStats.Trials > 0)
                {
                    bStats = resolvedStats;
                }

                var assessment = _edge.EvaluateSetup(new SetupEdgeRequest(
                    refEntry,
                    refStop,
                    refTarget,
                    ConvictionScore: 50m,
                    snapshot.MarketRegime,
                    profile,
                    candidate.EmpiricalWinRateFor(horizon),
                    candidate.RelativeStrength63d,
                    candidate.VolatilityContractionRatio,
                    candidate.WeinsteinStage,
                    breadth.AboveSma50Pct,
                    PseDisclosureClassifier.DetectTrapFlags(
                        MarketDataMapper.DeserializeDisclosures(candidate.RecentDisclosuresJson)),
                    candidate.AtrPct,
                    candidate.TrailingDividendYieldPct,
                    quadrant,
                    tickSpreadPct,
                    candidate.UpDownVolumeRatio20d,
                    CalibrationOffsetPct: calibrationOffsetPct,
                    SlippageInclusiveFeeRate: effectiveFeeRate,
                    NetForeignTurnoverRatio: foreignRatio,
                    Us10YClosePct: snapshot.Us10YClosePct,
                    Sector: candidate.Sector,
                    LearnedModel: learnedEdge,
                    LearnedFeatures: TrainedModelFeatures.FromMetric(
                        candidate,
                        breadth.AboveSma50Pct,
                        snapshot.PseiRealizedVol20dPct,
                        sectorScore),
                    BarrierStats: bStats,
                    InstitutionalContext: institutionalContext));

                input = input with
                {
                    ServerWinProbability = assessment.WinProbability,
                    ServerExpectedValueR = assessment.ExpectedValueR,
                    ServerEdgeVerdict = assessment.Verdict.ToString(),
                    PortfolioConstraintNote = bookSnapshot?.DescribeConstraintForPrompt(candidate.Ticker)
                };
            }
            else if (bookSnapshot?.DescribeConstraintForPrompt(candidate.Ticker) is string constraintNote)
            {
                input = input with { PortfolioConstraintNote = constraintNote };
            }

            return input;
        }).ToList();

        return new OllamaSignalRequest(
            snapshot.TradeDate,
            horizon,
            snapshot.MarketRegime,
            snapshot.RegimeNote,
            snapshot.PseiClose,
            snapshot.NetForeignFlowPhp,
            snapshot.UsdPhp,
            candidateInputs,
            yesterday,
            playbooks,
            Breadth: breadth,
            SectorRotation: sectorRotation,
            Us10YClosePct: snapshot.Us10YClosePct,
            Us10YChange20dBps: snapshot.Us10YChange20dBps,
            BrentUsd: snapshot.BrentUsd,
            BrentChange20dPct: snapshot.BrentChange20dPct,
            EpheCloseUsd: snapshot.EpheCloseUsd,
            EpheChange20dPct: snapshot.EpheChange20dPct,
            ForeignFlowSource: snapshot.ForeignFlowSource,
            DeskMemory: deskMemory,
            LearnedModel: learnedModelSummary,
            DataQualityWarnings: dataQualityWarnings,
            DxyClose: snapshot.DxyClose,
            DxyChange20dPct: snapshot.DxyChange20dPct,
            VixClose: snapshot.VixClose,
            VixChange20dPct: snapshot.VixChange20dPct,
            Us3MYieldPct: snapshot.Us3MYieldPct,
            Us10Y3MSpreadBps: snapshot.Us10Y3MSpreadBps,
            EmbCloseUsd: snapshot.EmbCloseUsd,
            EmbChange20dPct: snapshot.EmbChange20dPct,
            GoldUsd: snapshot.GoldUsd,
            GoldChange20dPct: snapshot.GoldChange20dPct,
            CopperUsd: snapshot.CopperUsd,
            CopperChange20dPct: snapshot.CopperChange20dPct,
            UpcomingMacroEvents: upcomingMacroEvents,
            BookContext: bookContext);
    }

    /// <summary>
    /// Best-effort Tier 1 &amp; Tier 5 enrichment: PSE Edge fundamentals, Form 13-1 insider
    /// filings (skipping already-stored EdgeNos), trailing 20D foreign-flow streaks and
    /// upcoming 10-day macro calendar catalysts. Never fails a run.
    /// </summary>
    private async Task<(
        IReadOnlyDictionary<string, StockFundamentalsDto> Fundamentals,
        IReadOnlyDictionary<string, InsiderActivitySummaryDto> Insiders,
        IReadOnlyDictionary<string, ForeignFlowStreakDto> ForeignStreaks,
        IReadOnlyList<MacroCalendarEventDto> UpcomingMacroEvents,
        IReadOnlyDictionary<string, TickerResearchNoteSummaryDto> ResearchNotes,
        IReadOnlyDictionary<string, PeerValuationContextDto> PeerValuation,
        IReadOnlyDictionary<string, IReadOnlyList<DisclosureExcerptDto>> DisclosureExcerpts)> LoadInstitutionalContextAsync(
        DateOnly runDate,
        SignalHorizon horizon,
        IReadOnlyList<StockDailyMetric> candidates,
        IReadOnlyList<StockDailyMetric> universeMetrics,
        decimal usdPhp,
        CancellationToken cancellationToken)
    {
        var fundamentals = new Dictionary<string, StockFundamentalsDto>(StringComparer.OrdinalIgnoreCase);
        var insiders = new Dictionary<string, InsiderActivitySummaryDto>(StringComparer.OrdinalIgnoreCase);
        var streaks = new Dictionary<string, ForeignFlowStreakDto>(StringComparer.OrdinalIgnoreCase);
        var researchNotes = new Dictionary<string, TickerResearchNoteSummaryDto>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyDictionary<string, PeerValuationContextDto> peerValuation =
            new Dictionary<string, PeerValuationContextDto>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyDictionary<string, IReadOnlyList<DisclosureExcerptDto>> disclosureExcerpts =
            new Dictionary<string, IReadOnlyList<DisclosureExcerptDto>>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<MacroCalendarEventDto> macroEvents = Array.Empty<MacroCalendarEventDto>();

        var tickers = candidates.Select(c => c.Ticker).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var universeTickers = universeMetrics
            .Select(m => m.Ticker)
            .Concat(tickers)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var closeByTicker = candidates.ToDictionary(c => c.Ticker, c => c.ClosePrice, StringComparer.OrdinalIgnoreCase);

        if (tickers.Count > 0)
        {
            try
            {
                var fetchedFundamentals = await _marketDataProvider.FetchCompanyFundamentalsAsync(
                    tickers,
                    runDate,
                    usdPhp,
                    closeByTicker,
                    cancellationToken);

                if (fetchedFundamentals.Count > 0)
                {
                    await _repository.SaveFundamentalsAsync(fetchedFundamentals.Values.ToList(), cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Live fundamentals enrichment failed for {Date}; falling back to stored snapshots.", runDate);
            }

            try
            {
                var storedUniverseFundamentals = await _repository.GetLatestFundamentalsAsync(universeTickers, runDate, cancellationToken);
                var universeDtos = storedUniverseFundamentals.ToDictionary(
                    kvp => kvp.Key,
                    kvp => FundamentalValuationCalculator.ToDto(kvp.Value),
                    StringComparer.OrdinalIgnoreCase);

                foreach (var ticker in tickers)
                {
                    if (universeDtos.TryGetValue(ticker, out var dto))
                    {
                        fundamentals[ticker] = dto;
                    }
                }

                peerValuation = FundamentalValuationCalculator.ComputePeerValuationByTicker(universeMetrics, universeDtos);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not load stored fundamentals for {Date}.", runDate);
            }

            try
            {
                var newInsiderRows = new List<InsiderTransaction>();
                foreach (var candidate in candidates)
                {
                    var disclosures = MarketDataMapper.DeserializeDisclosures(candidate.RecentDisclosuresJson);
                    var hasForm13_1 = disclosures.Any(d =>
                        !string.IsNullOrWhiteSpace(d.EdgeNo) &&
                        PseDisclosureClassifier.Classify(d.Headline).Category == DisclosureCategory.FORM_13_1);
                    if (!hasForm13_1)
                    {
                        continue;
                    }

                    var knownEdgeNos = await _repository.GetKnownInsiderEdgeNosAsync(candidate.Ticker, cancellationToken);
                    var fetchedRows = await _marketDataProvider.FetchInsiderTransactionsAsync(
                        candidate.Ticker,
                        disclosures,
                        runDate,
                        knownEdgeNos,
                        cancellationToken);

                    if (fetchedRows.Count > 0)
                    {
                        newInsiderRows.AddRange(fetchedRows);
                    }
                }

                if (newInsiderRows.Count > 0)
                {
                    await _repository.SaveInsiderTransactionsAsync(newInsiderRows, cancellationToken);
                }

                var storedInsiders = await _repository.GetInsiderTransactionsAsync(
                    tickers,
                    runDate.AddDays(-90),
                    runDate,
                    cancellationToken);

                foreach (var (ticker, summary) in FundamentalValuationCalculator.SummarizeInsidersByTicker(storedInsiders, runDate))
                {
                    insiders[ticker] = summary;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Insider Form 13-1 enrichment failed for {Date}; continuing without insider summary.", runDate);
            }

            try
            {
                var trailingMetrics = await _repository.GetMetricsRangeAsync(runDate.AddDays(-35), cancellationToken);
                foreach (var (ticker, streak) in FundamentalValuationCalculator.ComputeForeignFlowStreaksByTicker(trailingMetrics, runDate))
                {
                    streaks[ticker] = streak;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Foreign flow streak load failed for {Date}.", runDate);
            }

            // Filing bodies are read for the ten names this horizon ranks highest. The ranking
            // happens here — after the insider and foreign-flow lookups the sleeve depends on —
            // and uses the same composite score the candidate list used, so the excerpts belong to
            // the names the prompt actually sees near the top.
            try
            {
                var profile = HorizonProfile.For(horizon);
                var topDisclosuresByTicker = candidates
                    .OrderByDescending(c => QuantitativeFilterService.ComputeRankScore(
                        c,
                        profile,
                        BuildFundamentalEdgeContext(
                            fundamentals.GetValueOrDefault(c.Ticker),
                            peerValuation.GetValueOrDefault(c.Ticker),
                            insiders.GetValueOrDefault(c.Ticker),
                            streaks.GetValueOrDefault(c.Ticker))))
                    .Take(10)
                    .ToDictionary(
                        c => c.Ticker,
                        c => (IReadOnlyList<StockDisclosure>)MarketDataMapper.DeserializeDisclosures(c.RecentDisclosuresJson),
                        StringComparer.OrdinalIgnoreCase);

                disclosureExcerpts = await _marketDataProvider.FetchDisclosureExcerptsAsync(
                    topDisclosuresByTicker,
                    runDate,
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Material filing body extraction skipped for {Date}.", runDate);
            }

            try
            {
                var vaultNotes = await _repository.GetResearchNotesForTickersAsync(tickers, runDate, cancellationToken);
                foreach (var (ticker, summary) in FundamentalValuationCalculator.SummarizeResearchNotesByTicker(vaultNotes, runDate))
                {
                    researchNotes[ticker] = summary;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Ticker research vault load failed for {Date}.", runDate);
            }
        }

        try
        {
            var upcoming = await _repository.GetMacroEventsAsync(runDate, runDate.AddDays(10), cancellationToken);
            macroEvents = FundamentalValuationCalculator.ToMacroEventDtos(upcoming, runDate);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Macro calendar load failed for {Date}.", runDate);
        }

        return (fundamentals, insiders, streaks, macroEvents, researchNotes, peerValuation, disclosureExcerpts);
    }

    private async Task<IReadOnlyDictionary<string, FundamentalEdgeContext>> LoadPreScreenInstitutionalContextAsync(
        DateOnly runDate,
        IReadOnlyList<StockDailyMetric> universeMetrics,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, FundamentalEdgeContext>(StringComparer.OrdinalIgnoreCase);
        var liquidTickers = universeMetrics
            .Where(m => QuantitativeFilterService.MeetsLiquidityFloor(
                m.AvgTurnover20dPhp,
                m.MedianTurnover20dPhp,
                m.ActiveTradingDays20d))
            .Select(m => m.Ticker)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (liquidTickers.Count == 0)
        {
            return result;
        }

        var fundamentalsByTicker = new Dictionary<string, StockFundamentalsDto>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyDictionary<string, PeerValuationContextDto> peerByTicker =
            new Dictionary<string, PeerValuationContextDto>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyDictionary<string, InsiderActivitySummaryDto> insidersByTicker =
            new Dictionary<string, InsiderActivitySummaryDto>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyDictionary<string, ForeignFlowStreakDto> streaksByTicker =
            new Dictionary<string, ForeignFlowStreakDto>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var stored = await _repository.GetLatestFundamentalsAsync(liquidTickers, runDate, cancellationToken);
            foreach (var (ticker, snap) in stored)
            {
                fundamentalsByTicker[ticker] = FundamentalValuationCalculator.ToDto(snap);
            }

            if (fundamentalsByTicker.Count > 0)
            {
                peerByTicker = FundamentalValuationCalculator.ComputePeerValuationByTicker(universeMetrics, fundamentalsByTicker);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Pre-screen stored fundamentals load skipped for {Date}.", runDate);
        }

        try
        {
            var storedInsiders = await _repository.GetInsiderTransactionsAsync(
                liquidTickers,
                runDate.AddDays(-90),
                runDate,
                cancellationToken);
            insidersByTicker = FundamentalValuationCalculator.SummarizeInsidersByTicker(storedInsiders, runDate);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Pre-screen stored insider load skipped for {Date}.", runDate);
        }

        try
        {
            var trailingMetrics = await _repository.GetMetricsRangeAsync(runDate.AddDays(-35), cancellationToken);
            streaksByTicker = FundamentalValuationCalculator.ComputeForeignFlowStreaksByTicker(trailingMetrics, runDate);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Pre-screen foreign flow streak load skipped for {Date}.", runDate);
        }

        foreach (var ticker in liquidTickers)
        {
            var ctx = BuildFundamentalEdgeContext(
                fundamentalsByTicker.GetValueOrDefault(ticker),
                peerByTicker.GetValueOrDefault(ticker),
                insidersByTicker.GetValueOrDefault(ticker),
                streaksByTicker.GetValueOrDefault(ticker));

            if (ctx is not null)
            {
                result[ticker] = ctx;
            }
        }

        return result;
    }

    private static FundamentalEdgeContext? BuildFundamentalEdgeContext(
        StockFundamentalsDto? fundamentals,
        PeerValuationContextDto? peerValuation,
        InsiderActivitySummaryDto? insiders,
        ForeignFlowStreakDto? foreignStreak) =>
        fundamentals is null && peerValuation is null && insiders is null && foreignStreak is null
            ? null
            : new FundamentalEdgeContext(fundamentals, peerValuation, insiders, foreignStreak);

    /// <summary>
    /// Re-reads each screened name's disclosures from the exchange's per-company listing and folds
    /// them into the metric that will be screened and persisted.
    /// <para>
    /// The market-wide page carries no company column, so a filing whose subject does not name its
    /// issuer cannot be attributed at all — and the structural trap screen (rights offering,
    /// tender offer, halt) then passes a name it should have rejected, without an error anywhere.
    /// The fan-out is bounded by the provider (one GET per name, at most
    /// <see cref="QuantitativeFilterService.MaxCandidates"/> of them) and entirely best-effort:
    /// a provider that cannot answer leaves the market-wide attribution in place.
    /// </para>
    /// </summary>
    private async Task<IReadOnlyList<StockDailyMetric>> EnrichCompanyDisclosuresAsync(
        DateOnly runDate,
        SignalHorizon horizon,
        IReadOnlyList<StockDailyMetric> metrics,
        IReadOnlyDictionary<string, FundamentalEdgeContext>? institutionalContext,
        CancellationToken cancellationToken)
    {
        try
        {
            var tickers = _quantFilter.SelectDisclosureFanout(
                metrics,
                horizon,
                QuantitativeFilterService.MaxCandidates,
                institutionalContext);

            if (tickers.Count == 0)
            {
                return metrics;
            }

            var attributed = await _marketDataProvider.FetchCompanyDisclosuresAsync(
                tickers,
                runDate,
                cancellationToken);

            if (attributed.Count == 0)
            {
                return metrics;
            }

            return metrics
                .Select(metric => attributed.TryGetValue(metric.Ticker, out var filings) && filings.Count > 0
                    ? metric.WithDisclosures(MarketDataMapper.SerializeDisclosures(
                        QuantitativeFilterService.MergeRollingDisclosures(
                            MarketDataMapper.DeserializeDisclosures(metric.RecentDisclosuresJson),
                            filings,
                            runDate)))
                    : metric)
                .ToList();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "The per-company disclosure lookup failed for the {Horizon} run; the market-wide scrape stays in force.",
                horizon);

            return metrics;
        }
    }

    /// <summary>
    /// Builds the rolling disclosure view for this run. The stored ticker rows over the
    /// maximum window are folded into today's filings, deduplicated and capped. History is an
    /// enhancement: a repository failure logs and leaves the day's own filings in place.
    /// </summary>
    private async Task<IReadOnlyList<StockDailyMetric>> MergeRollingDisclosuresAsync(
        DateOnly runDate,
        IReadOnlyList<StockDailyMetric> metrics,
        CancellationToken cancellationToken)
    {
        if (metrics.Count == 0)
        {
            return metrics;
        }

        try
        {
            var history = await _repository.GetMetricsRangeAsync(
                runDate.AddDays(-QuantitativeFilterService.MaxRollingDisclosureLookbackDays),
                cancellationToken);

            var historyByTicker = history
                .Where(metric => metric.TradeDate < runDate)
                .GroupBy(metric => metric.Ticker, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group => (IReadOnlyList<StockDisclosure>)group
                        .SelectMany(metric => MarketDataMapper.DeserializeDisclosures(metric.RecentDisclosuresJson))
                        .ToList(),
                    StringComparer.OrdinalIgnoreCase);

            return metrics
                .Select(metric => metric.WithDisclosures(MarketDataMapper.SerializeDisclosures(
                    QuantitativeFilterService.MergeRollingDisclosures(
                        MarketDataMapper.DeserializeDisclosures(metric.RecentDisclosuresJson),
                        historyByTicker.GetValueOrDefault(metric.Ticker),
                        runDate))))
                .ToList();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Rolling disclosure history unavailable for {Date}; the run sees only that session's filings.",
                runDate);

            return metrics;
        }
    }

    /// <summary>
    /// The desk's own track record for the prompt. A repository failure means the prompt simply
    /// omits the block instead of claiming a record the desk cannot prove.
    /// </summary>
    private async Task<DeskMemorySummary?> LoadDeskMemoryAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken)
    {
        try
        {
            var memory = await _outcomes.BuildDeskMemoryAsync(horizon, cancellationToken);

            return memory.ResolvedCount == 0 ? null : memory;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "{Horizon}: the desk's own track record could not be read; the prompt omits it.",
                horizon);

            return null;
        }
    }

    /// <summary>
    /// The model's public report card for the prompt: status, held-out score and top factors.
    /// </summary>
    private async Task<TrainedModelSummaryDto?> LoadTrainedModelSummaryAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken)
    {
        try
        {
            var model = await _repository.GetTrainedModelAsync(horizon, cancellationToken);

            return model is null ? null : TrainedModelPresenter.ToDto(model, horizon.ToString());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "{Horizon}: the trained model summary could not be read; the prompt omits it.",
                horizon);

            return null;
        }
    }

    /// <summary>
    /// Loads the promoted money-manager model for the horizon. No model, or one that failed
    /// its held-out gate, is the normal case; a repository failure must never block a live
    /// run, so it degrades to the deterministic prior and says so in the log.
    /// </summary>
    private async Task<LearnedEdgeModel?> LoadLearnedEdgeModelAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken)
    {
        try
        {
            var model = await _repository.GetTrainedModelAsync(horizon, cancellationToken);
            var learned = LearnedEdgeModel.FromActive(model);

            if (learned is not null)
            {
                _logger.LogInformation(
                    "{Horizon}: pricing this run with the learned money-manager model (held-out Brier {Brier} vs {Baseline} baseline).",
                    horizon,
                    model!.TrainedBrierScore,
                    model.BaselineBrierScore);
            }

            return learned;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "{Horizon}: the trained model could not be read, so the structural prior prices this run.",
                horizon);

            return null;
        }
    }

    /// <summary>
    /// The desk's own forecast error for this book, in probability points. Zero until enough
    /// picks have been graded, and never able to block a run.
    /// </summary>
    private async Task<decimal> LoadCalibrationOffsetPctAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _outcomes.ComputeLiveCalibrationOffsetPctAsync(horizon, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "{Horizon}: the live calibration offset could not be computed, so the odds stay uncalibrated.",
                horizon);

            return 0m;
        }
    }

    private SignalRun BuildRun(
        DateOnly runDate,
        SignalHorizon horizon,
        IReadOnlyList<StockDailyMetric> metrics,
        IReadOnlyList<StockDailyMetric> candidates,
        IReadOnlyList<ScreenDecision> screenDecisions,
        SignalRun? previousRun,
        OllamaSignalOutput output,
        IReadOnlyList<KnowledgeSnippet> playbooks,
        MarketRegime regime,
        MarketBreadth breadth,
        IReadOnlyList<SectorRotationDto> sectorRotation,
        decimal? us10YClosePct,
        decimal? marketNetForeignFlowPhp,
        LearnedEdgeModel? learnedModel,
        decimal calibrationOffsetPct,
        IReadOnlyDictionary<string, BarrierStatistics>? barrierStatsByTicker = null,
        decimal? pseiRealizedVol20dPct = null,
        IReadOnlyDictionary<string, StockFundamentalsDto>? fundamentalsByTicker = null,
        IReadOnlyDictionary<string, InsiderActivitySummaryDto>? insidersByTicker = null,
        IReadOnlyDictionary<string, ForeignFlowStreakDto>? foreignStreaksByTicker = null,
        IReadOnlyDictionary<string, PeerValuationContextDto>? peerValuationByTicker = null)
    {
        var profile = HorizonProfile.For(horizon);
        var metricByTicker = metrics.ToDictionary(m => m.Ticker, StringComparer.OrdinalIgnoreCase);
        var candidateByTicker = candidates.ToDictionary(c => c.Ticker, StringComparer.OrdinalIgnoreCase);
        var sectorScoreByName = sectorRotation
            .ToDictionary(s => s.Sector, s => s.CompositeScore, StringComparer.OrdinalIgnoreCase);

        // Preserve the exact horizon-adjusted screen order (ComputeHorizonScore, then turnover,
        // then ticker) that the prompt prints, so QuantRank agrees with the table the model saw.
        var quantRankByTicker = candidates
            .Select((candidate, index) => (candidate.Ticker, Rank: index + 1))
            .ToDictionary(entry => entry.Ticker, entry => entry.Rank, StringComparer.OrdinalIgnoreCase);
        var priorByTicker = previousRun?.Items.ToDictionary(i => i.Ticker, StringComparer.OrdinalIgnoreCase)
                            ?? new Dictionary<string, SignalItem>(StringComparer.OrdinalIgnoreCase);

        // The funnel is the run's denominator: one row per name the screen evaluated, carrying the
        // reason it left. The dispositions below are rewritten as the model's answer is processed, so
        // a refused candidate stays gradable against the pick it never became.
        var funnelByTicker = BuildFunnel(screenDecisions, metricByTicker, profile);
        var bearCaseByTicker = (output.Top10 ?? new List<OllamaTopPick>())
            .Where(pick => !string.IsNullOrWhiteSpace(pick.BearCase))
            .GroupBy(pick => (pick.Ticker ?? string.Empty).Trim().ToUpperInvariant(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().BearCase!.Trim(), StringComparer.OrdinalIgnoreCase);
        var modelDeviationByTicker = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        var usedTickers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<SignalItem>();

        foreach (var pick in output.Top10 ?? new List<OllamaTopPick>())
        {
            if (items.Count >= 10)
            {
                break;
            }

            var ticker = (pick.Ticker ?? string.Empty).Trim().ToUpperInvariant();
            if (ticker.Length == 0 || usedTickers.Contains(ticker))
            {
                continue;
            }

            if (!candidateByTicker.TryGetValue(ticker, out var candidate))
            {
                _logger.LogWarning("Discarding {Ticker} from the model response: not in the liquid candidate set.", ticker);
                continue;
            }

            if (string.IsNullOrWhiteSpace(pick.Thesis))
            {
                RecordFunnel(
                    funnelByTicker,
                    ticker,
                    ScreenDisposition.MODEL_DISCARDED_NO_THESIS,
                    "the model ranked it without a thesis");
                _logger.LogWarning("Discarding {Ticker} from the model response: the pick has no thesis.", ticker);
                continue;
            }

            if (priorByTicker.TryGetValue(ticker, out var priorItem) &&
                IsResolvedPosition(candidate, priorItem, out var hitTarget))
            {
                RecordFunnel(
                    funnelByTicker,
                    ticker,
                    ScreenDisposition.EXCLUDED_ALREADY_RESOLVED,
                    $"yesterday's {(hitTarget ? "target" : "stop")} was already reached at {candidate.ClosePrice}");
                _logger.LogInformation(
                    "Excluding {Ticker}: yesterday's {Level} was already reached ({Close}).",
                    ticker,
                    hitTarget ? "target" : "stop",
                    candidate.ClosePrice);
                continue;
            }

            // DAY ideas must live inside the exchange's static +/- band, so they are
            // clamped before the tick grid is applied. Longer horizons keep the model's
            // levels but the violations are still audited into the log.
            var plan = profile.Horizon == SignalHorizon.DAY
                ? PseBoardLotService.NormalizeTradePlanWithinStaticLimits(
                    candidate.ClosePrice,
                    pick.EntryPrice,
                    pick.StopLoss,
                    pick.TargetPrice)
                : PseBoardLotService.NormalizeTradePlan(pick.EntryPrice, pick.StopLoss, pick.TargetPrice);

            // A stop closer to its entry than the horizon's ATR distance is taken out by the
            // instrument's own noise instead of by the thesis failing, and the barrier statistics the
            // desk prices its odds from are measured at exactly that ATR distance — so a tighter plan
            // would be graded against a trade it does not own. The floor only ever widens; a
            // structure-based stop further away is left exactly where the model put it.
            var flooredStop = PseBoardLotService.ApplyAtrStopFloor(
                plan.Entry,
                plan.StopLoss,
                candidate.Atr14,
                profile.AtrStopMultiplier);

            if (flooredStop < plan.StopLoss)
            {
                _logger.LogInformation(
                    "{Ticker}: stop widened from {Original} to {Floored} so {Horizon} risk is at least " +
                    "{Multiple}x ATR14 of {Atr}.",
                    ticker,
                    plan.StopLoss,
                    flooredStop,
                    horizon,
                    profile.AtrStopMultiplier,
                    candidate.Atr14);

                plan = profile.Horizon == SignalHorizon.DAY
                    ? PseBoardLotService.NormalizeTradePlanWithinStaticLimits(
                        candidate.ClosePrice,
                        plan.Entry,
                        flooredStop,
                        plan.Target)
                    : PseBoardLotService.NormalizeTradePlan(plan.Entry, flooredStop, plan.Target);
            }

            foreach (var violation in PseBoardLotService.ValidateAgainstStaticThresholds(
                         candidate.ClosePrice,
                         plan.Entry,
                         plan.StopLoss,
                         plan.Target))
            {
                _logger.LogWarning("{Ticker}: {Violation}", ticker, violation);
            }

            if (profile.RequireNetRewardRisk)
            {
                var netRiskReward = PseBoardLotService.ComputeNetRiskReward(plan.Entry, plan.StopLoss, plan.Target);
                if (netRiskReward < profile.MinimumNetRiskReward)
                {
                    RecordFunnel(
                        funnelByTicker,
                        ticker,
                        ScreenDisposition.MODEL_DISCARDED_NET_RR,
                        $"the {horizon} fee-adjusted reward-to-risk gate rejected it",
                        gateDetail: string.Format(
                            System.Globalization.CultureInfo.InvariantCulture,
                            "net R:R {0:0.00} < {1:0.00}",
                            netRiskReward,
                            profile.MinimumNetRiskReward));
                    _logger.LogInformation(
                        "Discarding {Ticker}: net reward-to-risk {NetRiskReward} after round-trip fees is below the " +
                        "{Horizon} gate of {Gate}.",
                        ticker,
                        netRiskReward,
                        horizon,
                        profile.MinimumNetRiskReward);
                    continue;
                }
            }

            usedTickers.Add(ticker);
            modelDeviationByTicker[ticker] = pick.DeviationReason;
            RecordFunnel(funnelByTicker, ticker, ScreenDisposition.PICKED, "ranked and published in the book");
            items.Add(CreateItem(
                candidate,
                items.Count + 1,
                pick.ConvictionScore,
                plan,
                pick.Thesis,
                pick.DeviationReason,
                priorByTicker,
                BuildCitations(pick.CitedRules, playbooks),
                quantRankByTicker.TryGetValue(ticker, out var quantRank) ? quantRank : null));
        }

        // Anything still at CANDIDATE never became a pick: the model either ranked it below the
        // ten-pick ceiling or did not rank it at all. Both are failures of the ranking to convert its
        // own candidate list, and a graded funnel is the only thing that can tell them apart.
        var rankedTickers = (output.Top10 ?? new List<OllamaTopPick>())
            .Select(pick => (pick.Ticker ?? string.Empty).Trim().ToUpperInvariant())
            .Where(ranked => ranked.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in funnelByTicker.Values.Where(row => row.Disposition == ScreenDisposition.CANDIDATE))
        {
            entry.Disposition = ScreenDisposition.CANDIDATE_NOT_PICKED;
            entry.Reason = rankedTickers.Contains(entry.Ticker)
                ? "the model ranked it below the desk's ten-pick ceiling"
                : "the model did not rank this candidate";
        }

        if (items.Count == 0)
        {
            throw new SignalGenerationException(
                "The model response did not contain any tradeable ticker from the liquid candidate set. " +
                "No quant-only picks are added: the buy list is either model-ranked or it fails.");
        }
        // The probability, the expected value, the Quarter-Kelly stake, the verdict and the
        // pre-mortem are all server-owned: the model never gets to write its own odds.
        foreach (var item in items)
        {
            var metric = metricByTicker[item.Ticker];
            var sectorQuadrant = SectorRotationService.QuadrantFor(sectorRotation, metric.Sector);
            var sectorScore = sectorScoreByName.TryGetValue(metric.Sector, out var sc) ? sc : (decimal?)null;
            var tickSpreadPct = item.EntryPrice > 0m
                ? PseBoardLotService.ComputeTickSpreadRate(item.EntryPrice) * 100m
                : 0m;

            // The desk sizes its published clips against the default notional budget, so the
            // probability is graded on the same all-in fee rate (0.690% + spread + impact) the
            // ticket will charge instead of the fee-only round trip.
            var effectiveFeeRate = PseBoardLotService.ComputeEffectiveRoundTripFeeRate(
                item.EntryPrice,
                DefaultPositionBudgetPhp,
                metric.AvgTurnover20dPhp,
                metric.AtrPct);

            // Net foreign flow expressed against the name's own 20-day turnover: the desk's
            // scale-free read on whether institutions were accumulating or distributing.
            var foreignTurnoverRatio = metric.NetForeignTodayPhp is decimal netForeign &&
                                       metric.AvgTurnover20dPhp > 0m
                ? netForeign / metric.AvgTurnover20dPhp
                : (decimal?)null;

            BarrierStatistics? barrierStats = null;
            if (barrierStatsByTicker is not null &&
                barrierStatsByTicker.TryGetValue(item.Ticker, out var resolvedStats) &&
                resolvedStats.Trials > 0)
            {
                barrierStats = resolvedStats;
            }
            else
            {
                barrierStats = MarketDataMapper.DeserializeBarrierStats(metric.BarrierStatsJson, horizon);
            }

            var institutionalContext = BuildFundamentalEdgeContext(
                fundamentalsByTicker?.GetValueOrDefault(item.Ticker),
                peerValuationByTicker?.GetValueOrDefault(item.Ticker),
                insidersByTicker?.GetValueOrDefault(item.Ticker),
                foreignStreaksByTicker?.GetValueOrDefault(item.Ticker));

            var assessment = _edge.EvaluateSetup(new SetupEdgeRequest(
                item.EntryPrice,
                item.StopLoss,
                item.TargetPrice,
                item.ConvictionScore,
                regime,
                profile,
                // The pick is graded against its own book's base rate, not the WEEK rate.
                metric.EmpiricalWinRateFor(horizon),
                metric.RelativeStrength63d,
                metric.VolatilityContractionRatio,
                metric.WeinsteinStage,
                breadth.AboveSma50Pct,
                PseDisclosureClassifier.DetectTrapFlags(
                    MarketDataMapper.DeserializeDisclosures(metric.RecentDisclosuresJson)),
                metric.AtrPct,
                metric.TrailingDividendYieldPct,
                sectorQuadrant,
                tickSpreadPct,
                metric.UpDownVolumeRatio20d,
                CalibrationOffsetPct: calibrationOffsetPct,
                SlippageInclusiveFeeRate: effectiveFeeRate,
                NetForeignTurnoverRatio: foreignTurnoverRatio,
                Us10YClosePct: us10YClosePct,
                Sector: metric.Sector,
                LearnedModel: learnedModel,
                LearnedFeatures: TrainedModelFeatures.FromMetric(
                    metric,
                    breadth.AboveSma50Pct,
                    pseiRealizedVol20dPct,
                    sectorScore),
                BarrierStats: barrierStats,
                InstitutionalContext: institutionalContext));

            item.NetRiskRewardRatio = assessment.NetRiskReward;
            item.WinProbability = assessment.WinProbability;
            item.BreakEvenWinRate = assessment.BreakEvenWinRate;
            item.ExpectedValueR = assessment.ExpectedValueR;
            item.QuarterKellyFraction = assessment.QuarterKellyFraction;
            item.EdgeVerdict = assessment.Verdict;
            item.BearCase = ResolveBearCase(
                bearCaseByTicker.GetValueOrDefault(item.Ticker),
                item,
                assessment,
                metric);

            if (item.EdgeVerdict == EdgeVerdict.WATCH_ONLY)
            {
                _logger.LogInformation(
                    "{Ticker}: WATCH_ONLY. Expected value {ExpectedValueR}R at {WinProbability:P0} win probability " +
                    "against a {BreakEven:P0} break-even rate.",
                    item.Ticker,
                    item.ExpectedValueR,
                    item.WinProbability,
                    item.BreakEvenWinRate);
            }
        }

        // Verdict-tiered ordering: TRADE precedes SMALL_SIZE, which precedes WATCH_ONLY,
        // preserving the LLM's relative rank within each tier so positive-EV setups are never
        // buried beneath negative-EV names.
        items = items
            .Select((item, index) => (Item: item, LlmIndex: index))
            .OrderBy(entry => VerdictTier(entry.Item.EdgeVerdict))
            .ThenBy(entry => entry.LlmIndex)
            .Select(entry => entry.Item)
            .ToList();

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var finalRank = i + 1;
            var metric = metricByTicker[item.Ticker];
            priorByTicker.TryGetValue(item.Ticker, out var prior);
            var drift = prior is null
                ? DriftStatus.NEW
                : finalRank < prior.Rank
                    ? DriftStatus.UPGRADED
                    : finalRank > prior.Rank
                        ? DriftStatus.DOWNGRADED
                        : DriftStatus.HELD;

            item.Rank = finalRank;
            item.DriftStatus = drift;
            item.PreviousRank = prior?.Rank;
            item.DeviationReason = BuildDeviationReason(
                metric,
                finalRank,
                drift,
                prior,
                modelDeviationByTicker.GetValueOrDefault(item.Ticker));
        }

        var tradeCount = items.Count(item => item.EdgeVerdict == EdgeVerdict.TRADE);
        var smallSizeCount = items.Count(item => item.EdgeVerdict == EdgeVerdict.SMALL_SIZE);

        var drops = BuildDrops(previousRun, items, metricByTicker, output);

        // The stamp is written once, here, and copied onto every row of the book. A pick's pricing
        // rule version has to be the version that issued it, not the version reading it later: the
        // scorecard refuses to grade an old pick with new edge numbers, and a re-run of this method
        // after a rules change stamps the new version rather than rewriting history.
        var pricingRuleVersion = PricingRules.CurrentVersion;
        foreach (var item in items)
        {
            item.PricingRuleVersion = pricingRuleVersion;
        }

        return new SignalRun
        {
            RunDate = runDate,
            Horizon = horizon,
            PricingRuleVersion = pricingRuleVersion,
            CreatedAtUtc = DateTime.UtcNow,
            RawModelResponseJson = JsonSerializer.Serialize(output, AuditJsonOptions),
            Items = items,
            Drops = drops,
            Funnel = funnelByTicker.Values
                .OrderBy(entry => entry.QuantRank ?? int.MaxValue)
                .ThenBy(entry => entry.Ticker, StringComparer.Ordinal)
                .ToList(),
            RecommendedCashPct = ProbabilisticEdgeService.ComputeRecommendedCashPct(
                regime,
                breadth.AboveSma50Pct,
                tradeCount,
                smallSizeCount,
                marketNetForeignFlowPhp),
            BreadthAboveSma50Pct = breadth.AboveSma50Pct,
            BreadthAboveSma200Pct = breadth.AboveSma200Pct,
            Stage2Count = breadth.Stage2Count,
            EvaluatedStockCount = breadth.EvaluatedStockCount
        };
    }

    /// <summary>
    /// Turns the screen's decisions into the rows persisted alongside the picks. Every entry gets the
    /// reason it left the funnel and, when the tape allows one, the same reference ATR plan a pick is
    /// issued — so the refused cohort can be graded in R on the same ladder rather than merely counted.
    /// </summary>
    private static Dictionary<string, SignalFunnelEntry> BuildFunnel(
        IReadOnlyList<ScreenDecision> decisions,
        IReadOnlyDictionary<string, StockDailyMetric> metricByTicker,
        HorizonProfile profile)
    {
        var funnel = new Dictionary<string, SignalFunnelEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var decision in decisions)
        {
            var entry = new SignalFunnelEntry
            {
                Ticker = decision.Ticker,
                Disposition = decision.Disposition,
                Reason = decision.Reason,
                QuantPreScore = decision.QuantPreScore,
                QuantRank = decision.QuantRank,
                HorizonScore = decision.HorizonScore,
                TrapFlagsCsv = decision.TrapFlags.Count == 0 ? null : string.Join(", ", decision.TrapFlags),
                AvgTurnover20dPhp = decision.AvgTurnover20dPhp,
                MedianTurnover20dPhp = decision.MedianTurnover20dPhp,
                ActiveTradingDays20d = decision.ActiveTradingDays20d,
                OutcomeStatus = SignalOutcomeStatus.OPEN,
                OutcomeCause = SignalOutcomeCause.NONE
            };

            if (metricByTicker.TryGetValue(decision.Ticker, out var metric) &&
                ReferenceAtrPlanBuilder.Build(metric, profile) is { } plan)
            {
                entry.ReferenceEntryPrice = plan.Entry;
                entry.ReferenceStopLoss = plan.StopLoss;
                entry.ReferenceTargetPrice = plan.Target;
                entry.ReferenceNetRiskReward = plan.NetRiskReward;
            }

            funnel[decision.Ticker] = entry;
        }

        return funnel;
    }

    /// <summary>
    /// Rewrites one funnel row with the model's verdict. A ticker the screen never saw is ignored on
    /// purpose: an invented name is a hallucination, not a candidate the desk refused, and giving it a
    /// row would let the model pad its own denominator.
    /// </summary>
    private static void RecordFunnel(
        Dictionary<string, SignalFunnelEntry> funnel,
        string ticker,
        ScreenDisposition disposition,
        string reason,
        string? gateDetail = null)
    {
        if (!funnel.TryGetValue(ticker, out var entry))
        {
            return;
        }

        entry.Disposition = disposition;
        entry.Reason = reason;
        entry.GateDetail = gateDetail;
    }

    /// <summary>
    /// The pre-mortem is mandatory. The model's own words are kept when they are short
    /// enough to be actionable; otherwise the server states the invalidation level and the
    /// overhead supply in one deterministic sentence.
    /// </summary>
    private static string ResolveBearCase(
        string? modelBearCase,
        SignalItem item,
        EdgeAssessment assessment,
        StockDailyMetric metric)
    {
        var trimmed = (modelBearCase ?? string.Empty).Trim();

        if (trimmed.Length > 0 && trimmed.Length <= 200 && trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 30)
        {
            return trimmed;
        }

        var resistance = metric.ResistanceLevel > 0m
            ? PseBoardLotService.RoundToValidTick(metric.ResistanceLevel)
            : item.TargetPrice;
        var stage = string.IsNullOrWhiteSpace(metric.WeinsteinStage) ? "trend" : metric.WeinsteinStage.Replace('_', ' ');

        return
            $"A close below PHP {FormatMoney(item.StopLoss)} invalidates the {stage.ToLowerInvariant()} setup — sell there to limit losses. " +
            $"Sellers near PHP {FormatMoney(resistance)} may block a rebound, and the win probability of {assessment.WinProbability:P0} " +
            "is only a shrunk estimate, not a promise.";
    }

    /// <summary>
    /// A pick whose prior stop or target has already been touched is a closed trade:
    /// it is excluded from today's buy list (the drop is classified as INVALIDATED or
    /// TARGET_HIT) instead of being re-recommended.
    /// </summary>
    private static bool IsResolvedPosition(
        StockDailyMetric metric,
        SignalItem prior,
        out bool hitTarget)
    {
        hitTarget = false;

        var hasSanePlan = prior.TargetPrice > prior.EntryPrice && prior.StopLoss < prior.EntryPrice;
        if (!hasSanePlan)
        {
            return false;
        }

        if (metric.ClosePrice >= prior.TargetPrice)
        {
            hitTarget = true;
            return true;
        }

        return metric.ClosePrice <= prior.StopLoss;
    }

    /// <summary>
    /// Copies the engine's provenance onto the run before it is persisted, so the stored book
    /// always says how it was produced. Kept separate from <see cref="BuildRun"/> because the
    /// run's content must be a pure function of the server inputs and the parsed output.
    /// </summary>
    private static void ApplyModelProvenance(SignalRun run, OllamaGenerationMetadata metadata)
    {
        run.EngineName = metadata.EngineName;
        run.ModelName = metadata.Model;
        run.PromptHash = metadata.PromptHash;
        run.ModelTemperature = metadata.Temperature;
        run.ModelSeed = metadata.Seed;
        run.ModelRetryCount = metadata.RetryCount;
        run.ModelLatencyMs = metadata.LatencyMs;
        run.PromptTokens = metadata.PromptTokens;
        run.CompletionTokens = metadata.CompletionTokens;
        run.PromptCharacters = metadata.PromptCharacters;
        run.SchemaConstrained = metadata.SchemaConstrained;
        run.FastExtractionApplied = metadata.FastExtractionApplied;
        run.PromptBatchId = metadata.PromptBatchId;
        run.PromptBatchSize = metadata.PromptBatchSize;
    }

    private static SignalItem CreateItem(
        StockDailyMetric metric,
        int rank,
        decimal convictionScore,
        (decimal Entry, decimal StopLoss, decimal Target) plan,
        string thesis,
        string? deviationReason,
        IReadOnlyDictionary<string, SignalItem> priorByTicker,
        IReadOnlyList<string> citations,
        int? quantRank = null)
    {
        priorByTicker.TryGetValue(metric.Ticker, out var prior);

        var drift = prior is null
            ? DriftStatus.NEW
            : rank < prior.Rank
                ? DriftStatus.UPGRADED
                : rank > prior.Rank
                    ? DriftStatus.DOWNGRADED
                    : DriftStatus.HELD;

        return new SignalItem
        {
            Rank = rank,
            Ticker = metric.Ticker,
            DriftStatus = drift,
            PreviousRank = prior?.Rank,
            ConvictionScore = (int)Math.Clamp(convictionScore, 0m, 100m),
            QuantPreScore = metric.QuantPreScore,
            QuantRank = quantRank,
            EntryPrice = plan.Entry,
            StopLoss = plan.StopLoss,
            TargetPrice = plan.Target,
            RiskRewardRatio = PseBoardLotService.ComputeRiskReward(plan.Entry, plan.StopLoss, plan.Target),
            Thesis = thesis.Trim(),
            DeviationReason = BuildDeviationReason(metric, rank, drift, prior, deviationReason),
            BoardLotShares = ResolveBoardLotShares(plan.Entry),
            CitedReferencesJson = citations.Count == 0
                ? "[]"
                : JsonSerializer.Serialize(citations, AuditJsonOptions)
        };
    }

    /// <summary>
    /// Whole board lots for the desk's notional budget, falling back to one exchange board
    /// lot (the smallest order that can actually be placed) when the budget is too small.
    /// </summary>
    private static int ResolveBoardLotShares(decimal entryPrice)
    {
        var shares = PseBoardLotService.RoundSharesToBoardLot(DefaultPositionBudgetPhp, entryPrice);

        return shares > 0 ? shares : PseBoardLotService.GetBoardLotSize(entryPrice);
    }

    /// <summary>
    /// Keeps only citations that point at a section the retrieval actually supplied, so a
    /// model can never cite a fabricated rule.
    /// </summary>
    private static IReadOnlyList<string> BuildCitations(
        IReadOnlyList<string>? citedRules,
        IReadOnlyList<KnowledgeSnippet> playbooks)
    {
        if (citedRules is null || citedRules.Count == 0 || playbooks.Count == 0)
        {
            return Array.Empty<string>();
        }

        var allowedReferences = playbooks.Select(p => p.Reference).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var allowedSlugs = playbooks.Select(p => p.DocumentSlug).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var citations = new List<string>();

        foreach (var raw in citedRules)
        {
            var citation = (raw ?? string.Empty).Trim();
            if (citation.Length == 0)
            {
                continue;
            }

            if (!allowedReferences.Contains(citation) && !allowedSlugs.Contains(citation))
            {
                continue;
            }

            if (!citations.Contains(citation, StringComparer.OrdinalIgnoreCase))
            {
                citations.Add(citation);
            }

            if (citations.Count == 4)
            {
                break;
            }
        }

        return citations;
    }

    private static List<SignalDrop> BuildDrops(
        SignalRun? previousRun,
        IReadOnlyList<SignalItem> chosenItems,
        IReadOnlyDictionary<string, StockDailyMetric> metricByTicker,
        OllamaSignalOutput output)
    {
        var drops = new List<SignalDrop>();

        if (previousRun is null || previousRun.Items.Count == 0)
        {
            return drops;
        }

        var chosenTickers = new HashSet<string>(chosenItems.Select(i => i.Ticker), StringComparer.OrdinalIgnoreCase);
        var modelDrops = new Dictionary<string, (DropCategory? Category, string Reason)>(StringComparer.OrdinalIgnoreCase);

        foreach (var drop in output.DroppedFromYesterday ?? new List<OllamaDrop>())
        {
            var ticker = (drop.Ticker ?? string.Empty).Trim().ToUpperInvariant();
            if (ticker.Length == 0 || modelDrops.ContainsKey(ticker))
            {
                continue;
            }

            DropCategory? parsedCategory = null;
            if (Enum.TryParse<DropCategory>(drop.DropCategory, ignoreCase: true, out var category) &&
                Enum.IsDefined(category))
            {
                parsedCategory = category;
            }

            modelDrops[ticker] = (parsedCategory, (drop.Reason ?? string.Empty).Trim());
        }

        foreach (var prior in previousRun.Items.OrderBy(i => i.Rank))
        {
            if (chosenTickers.Contains(prior.Ticker))
            {
                continue;
            }

            metricByTicker.TryGetValue(prior.Ticker, out var metric);
            modelDrops.TryGetValue(prior.Ticker, out var modelDrop);

            DropCategory resolvedCategory;
            string reason;

            if (metric is not null && metric.ClosePrice <= prior.StopLoss)
            {
                resolvedCategory = DropCategory.INVALIDATED;
                reason =
                    $"Closed PHP {FormatMoney(metric.ClosePrice)} at or below the prior stop of " +
                    $"PHP {FormatMoney(prior.StopLoss)}, so the setup failed and the cash stays safe instead.";
            }
            else if (metric is not null && metric.ClosePrice >= prior.TargetPrice)
            {
                resolvedCategory = DropCategory.TARGET_HIT;
                reason =
                    $"Closed PHP {FormatMoney(metric.ClosePrice)} at or above the prior target of " +
                    $"PHP {FormatMoney(prior.TargetPrice)}, so the profit target was reached and the trade was recycled.";
            }
            else if (modelDrop.Category is not null)
            {
                resolvedCategory = modelDrop.Category.Value;
                reason = string.IsNullOrWhiteSpace(modelDrop.Reason)
                    ? $"Left yesterday's rank #{prior.Rank} and was reclassified as {resolvedCategory}."
                    : modelDrop.Reason;
            }
            else
            {
                resolvedCategory = DropCategory.DISPLACED;
                reason =
                    $"A stronger setup took its place on today's list after the screening; " +
                    $"{prior.Ticker} was ranked #{prior.Rank} yesterday.";
            }

            if (modelDrop.Category == resolvedCategory && !string.IsNullOrWhiteSpace(modelDrop.Reason))
            {
                reason = modelDrop.Reason;
            }

            drops.Add(new SignalDrop
            {
                Ticker = prior.Ticker,
                PreviousRank = prior.Rank,
                DropCategory = resolvedCategory,
                Reason = reason
            });
        }

        return drops;
    }

    private static string BuildDeviationReason(
        StockDailyMetric metric,
        int rank,
        DriftStatus drift,
        SignalItem? prior,
        string? modelDeviationReason)
    {
        if (!string.IsNullOrWhiteSpace(modelDeviationReason))
        {
            return modelDeviationReason.Trim();
        }

        var volumeRatio = FormatMoney(metric.VolumeRatioVs20d);
        var rsi = FormatMoney(metric.Rsi14);

        return drift switch
        {
            DriftStatus.NEW =>
                $"New entrant: cleared the PHP 5M liquidity floor with a {metric.QuantPreScore}/100 quant pre-score, " +
                $"{volumeRatio}x 20-day volume and RSI {rsi}.",
            DriftStatus.UPGRADED =>
                $"Upgraded from #{prior?.Rank} to #{rank}: relative conviction improved as trend alignment and " +
                $"volume expansion strengthened with RSI at {rsi}.",
            DriftStatus.DOWNGRADED =>
                $"Slipped from #{prior?.Rank} to #{rank}: relative conviction faded against higher-scoring " +
                "candidates even though the broader structure remains valid.",
            _ =>
                $"Held at #{rank}: trend alignment and liquidity remain intact with RSI at {rsi} and a " +
                $"{metric.QuantPreScore}/100 quant pre-score."
        };
    }

    /// <summary>
    /// Invariant-culture decimal formatting for server-generated sentences, so a
    /// machine with a comma decimal separator never produces "PHP 1,5" style text.
    /// </summary>
    private static int VerdictTier(EdgeVerdict verdict) => verdict switch
    {
        EdgeVerdict.TRADE => 0,
        EdgeVerdict.SMALL_SIZE => 1,
        _ => 2
    };

    private static string FormatMoney(decimal value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);
}
