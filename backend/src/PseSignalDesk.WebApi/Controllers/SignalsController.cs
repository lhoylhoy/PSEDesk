using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PseSignalDesk.Application.Interfaces;
using PseSignalDesk.Application.Models;
using PseSignalDesk.Application.Services;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Infrastructure.Scheduling;
using PseSignalDesk.WebApi.Services;

namespace PseSignalDesk.WebApi.Controllers;

/// <summary>
/// REST surface for the research terminal: latest/historical lists, available dates,
/// per-ticker drift history and the two action endpoints.
/// </summary>
[ApiController]
[Route("api/signals")]
public sealed class SignalsController : ControllerBase
{
    private const long MaxQuotationReportBytes = 25 * 1024 * 1024;

    private static readonly string[] QuotationReportExtensions = { ".pdf", ".csv", ".txt", ".tsv" };

    private readonly ISignalRepository _repository;
    private readonly SignalPipelineService _pipeline;
    private readonly SignalOutcomeService _outcomes;
    private readonly BacktestService _backtests;
    private readonly PortfolioService _portfolio;
    private readonly DailyQuotationImportService _quotationImports;
    private readonly MoneyManagerTrainingService _training;
    private readonly IMarketDataProvider _marketData;
    private readonly DeskWorkGate _workGate;
    private readonly ILogger<SignalsController> _logger;
    private readonly PromptEvalService? _promptEval;
    private readonly AccuracyReportService _accuracy;

    public SignalsController(
        ISignalRepository repository,
        SignalPipelineService pipeline,
        SignalOutcomeService outcomes,
        BacktestService backtests,
        PortfolioService portfolio,
        DailyQuotationImportService quotationImports,
        MoneyManagerTrainingService training,
        IMarketDataProvider marketData,
        DeskWorkGate workGate,
        AccuracyReportService accuracy,
        ILogger<SignalsController> logger,
        PromptEvalService? promptEval = null)
    {
        _repository = repository;
        _pipeline = pipeline;
        _outcomes = outcomes;
        _backtests = backtests;
        _portfolio = portfolio;
        _quotationImports = quotationImports;
        _training = training;
        _marketData = marketData;
        _workGate = workGate;
        _accuracy = accuracy;
        _logger = logger;
        _promptEval = promptEval;
    }

    /// <summary>
    /// Latest generated list for the horizon. When a date only has market data the
    /// response still contains the regime strip plus a null run, so the UI can show a CTA.
    /// </summary>
    [HttpGet("latest")]
    public async Task<ActionResult<LatestSignalsResponse>> GetLatest(
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        CancellationToken cancellationToken = default)
    {
        horizon = NormalizeHorizon(horizon);

        var run = await _repository.GetLatestRunAsync(horizon, cancellationToken);
        var dates = await BuildDateOptionsAsync(horizon, cancellationToken);

        DateOnly? targetDate = run?.RunDate ?? (dates.Count > 0 ? dates[^1].Date : null);

        var snapshot = targetDate is null
            ? await _repository.GetLatestSnapshotAsync(cancellationToken)
            : await _repository.GetSnapshotAsync(targetDate.Value, cancellationToken);

        var metricsDate = run?.RunDate ?? snapshot?.TradeDate;
        var metrics = metricsDate is null
            ? Array.Empty<StockDailyMetric>()
            : await _repository.GetMetricsAsync(metricsDate.Value, cancellationToken);

        return Ok(await BuildEnvelopeAsync(run, snapshot, metrics, dates, horizon, cancellationToken));
    }

    /// <summary>
    /// Historical view for an explicit trading day. The run may be null when only the
    /// seeded market data exists for that date.
    /// </summary>
    [HttpGet("by-date")]
    public async Task<ActionResult<LatestSignalsResponse>> GetByDate(
        [FromQuery] string? date,
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        CancellationToken cancellationToken = default)
    {
        if (!TryParseDate(date, out var runDate))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid date",
                Detail = "Pass date=YYYY-MM-DD, for example date=2026-11-24."
            });
        }

        horizon = NormalizeHorizon(horizon);

        var snapshot = await _repository.GetSnapshotAsync(runDate, cancellationToken);
        var run = await _repository.GetRunAsync(runDate, horizon, cancellationToken);

        if (snapshot is null && run is null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "No data for trading day",
                Detail = $"No market snapshot or {horizon} signal run exists for {runDate:yyyy-MM-dd}. " +
                         "Run the live pipeline for that trading day first."
            });
        }

        var metrics = await _repository.GetMetricsAsync(runDate, cancellationToken);
        var dates = await BuildDateOptionsAsync(horizon, cancellationToken);

        return Ok(await BuildEnvelopeAsync(run, snapshot, metrics, dates, horizon, cancellationToken));
    }

    /// <summary>
    /// Distinct available trading days, merged from seeded snapshots and signal runs.
    /// </summary>
    [HttpGet("dates")]
    public async Task<ActionResult<IReadOnlyList<DateOptionDto>>> GetDates(
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        CancellationToken cancellationToken = default)
    {
        horizon = NormalizeHorizon(horizon);
        var dates = await BuildDateOptionsAsync(horizon, cancellationToken);
        return Ok(dates);
    }

    /// <summary>
    /// Causal walk-forward replay of the horizon's own sizing rules over the real tape: a book of
    /// up to five concurrent positions, 1% risk per trade inside a 6% portfolio heat cap, at most
    /// two names and 35% of equity per sector, board lots, fractional Kelly sizing, the full
    /// 0.690% round-trip friction plus slippage, and a 60-session walk-forward refit of the
    /// money-manager weights. The numbers describe one simulated path, not a promise.
    /// Returns 503 when the live feed has no history, never a synthetic curve.
    /// </summary>
    [HttpGet("backtest")]
    [EnableRateLimiting(DeskRateLimitPolicies.Expensive)]
    public async Task<ActionResult<BacktestResultDto>> RunBacktest(
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        [FromQuery] int? lookbackDays = null,
        [FromQuery] DateOnly? startDate = null,
        CancellationToken cancellationToken = default)
    {
        horizon = NormalizeHorizon(horizon);

        if (!DeskRequestLimits.IsLookbackAllowed(lookbackDays))
        {
            return LookbackOutOfRange();
        }

        try
        {
            var result = await _backtests.RunAsync(
                horizon,
                ManilaTimeZone.TodayPht(),
                lookbackDays,
                startDate,
                cancellationToken);

            return Ok(result);
        }
        catch (MarketDataUnavailableException ex)
        {
            _logger.LogWarning(ex, "Backtest for {Horizon} could not run", horizon);

            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Backtest data unavailable",
                detail: ex.Message);
        }
    }

    /// <summary>
    /// The desk's report card on its own money-manager models: one row per horizon with the
    /// held-out score, the promotion status and the ranked factor weights. Pass a horizon for
    /// just that book; omit it for all four.
    /// </summary>
    [HttpGet("model")]
    public async Task<ActionResult<IReadOnlyList<TrainedModelSummaryDto>>> GetModels(
        [FromQuery] SignalHorizon? horizon = null,
        CancellationToken cancellationToken = default)
    {
        if (horizon is not null)
        {
            return Ok(new[]
            {
                await _training.GetModelAsync(NormalizeHorizon(horizon.Value), cancellationToken)
            });
        }

        var summaries = new List<TrainedModelSummaryDto>(ProbabilisticEdgeService.AllHorizons.Count);

        foreach (var book in ProbabilisticEdgeService.AllHorizons)
        {
            summaries.Add(await _training.GetModelAsync(book, cancellationToken));
        }

        return Ok(summaries);
    }

    /// <summary>
    /// Fits the horizon's money-manager weights from the real PSE tape and persists them. The
    /// weights only go live when the held-out slice clears the sample gate and beats the
    /// neutral prior's Brier score; otherwise the response says so and the prior stays in
    /// charge. Answers 503 when the feed has no history — the desk never trains on synthetic data.
    /// </summary>
    [HttpPost("train")]
    [EnableRateLimiting(DeskRateLimitPolicies.Expensive)]
    public async Task<ActionResult<TrainedModelSummaryDto>> Train(
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        [FromQuery] int? lookbackDays = null,
        CancellationToken cancellationToken = default)
    {
        horizon = NormalizeHorizon(horizon);

        if (!DeskRequestLimits.IsLookbackAllowed(lookbackDays))
        {
            return LookbackOutOfRange();
        }

        if (!_workGate.TryEnter())
        {
            return WorkAlreadyRunning();
        }

        try
        {
            var summary = await _training.TrainAsync(
                horizon,
                ManilaTimeZone.TodayPht(),
                lookbackDays,
                cancellationToken);

            _logger.LogInformation(
                "Trained the {Horizon} money-manager model: status {Status}, Brier {Brier} vs {Baseline} baseline.",
                horizon,
                summary.Status,
                summary.TrainedBrierScore,
                summary.BaselineBrierScore);

            return Ok(summary);
        }
        catch (MarketDataUnavailableException ex)
        {
            _logger.LogWarning(ex, "The {Horizon} money-manager model could not be trained", horizon);

            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Training data unavailable",
                detail: ex.Message);
        }
        finally
        {
            _workGate.Exit();
        }
    }

    /// <summary>
    /// Fits all four books from one fetch and returns their report cards. Same promotion gate
    /// as the single-horizon endpoint.
    /// </summary>
    [HttpPost("train-all")]
    [EnableRateLimiting(DeskRateLimitPolicies.Expensive)]
    public async Task<ActionResult<IReadOnlyList<TrainedModelSummaryDto>>> TrainAll(
        [FromQuery] int? lookbackDays = null,
        CancellationToken cancellationToken = default)
    {
        if (!DeskRequestLimits.IsLookbackAllowed(lookbackDays))
        {
            return LookbackOutOfRange();
        }

        if (!_workGate.TryEnter())
        {
            return WorkAlreadyRunning();
        }

        try
        {
            var summaries = await _training.TrainAllAsync(
                ManilaTimeZone.TodayPht(),
                lookbackDays,
                cancellationToken);

            return Ok(summaries);
        }
        catch (MarketDataUnavailableException ex)
        {
            _logger.LogWarning(ex, "The money-manager models could not be trained");

            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Training data unavailable",
                detail: ex.Message);
        }
        finally
        {
            _workGate.Exit();
        }
    }

    /// <summary>
    /// What actually happened, in the desk's own words: realized win rate, expectancy,
    /// calibration bias, the sectors that paid, the factors the promoted model leans on and
    /// the latest stop-outs.
    /// </summary>
    [HttpGet("desk-memory")]
    public async Task<ActionResult<DeskMemorySummary>> GetDeskMemory(
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        CancellationToken cancellationToken = default)
    {
        horizon = NormalizeHorizon(horizon);

        return Ok(await _outcomes.BuildDeskMemoryAsync(horizon, cancellationToken));
    }

    /// <summary>
    /// Rank, conviction and price-level history for one ticker across past runs.
    /// </summary>
    [HttpGet("ticker/{symbol}/history")]
    public async Task<ActionResult<TickerHistoryDto>> GetTickerHistory(
        string symbol,
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        CancellationToken cancellationToken = default)
    {
        var ticker = (symbol ?? string.Empty).Trim().ToUpperInvariant();
        if (ticker.Length == 0)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid ticker",
                Detail = "Provide a PSE ticker such as ICT or BDO."
            });
        }

        horizon = NormalizeHorizon(horizon);
        var runs = await _repository.GetRunsForTickerAsync(ticker, horizon, cancellationToken);

        var points = runs
            .SelectMany(run => run.Items
                .Where(item => string.Equals(item.Ticker, ticker, StringComparison.OrdinalIgnoreCase))
                .Select(item => new TickerHistoryPointDto(
                    run.RunDate,
                    item.Rank,
                    item.DriftStatus.ToString(),
                    item.PreviousRank,
                    item.ConvictionScore,
                    item.EntryPrice,
                    item.StopLoss,
                    item.TargetPrice,
                    item.RiskRewardRatio,
                    item.NetRiskRewardRatio,
                    item.WinProbability,
                    item.ExpectedValueR,
                    item.EdgeVerdict.ToString(),
                    item.OutcomeStatus.ToString(),
                    item.RealizedNetR)))
            .OrderBy(point => point.RunDate)
            .ToList();

        if (points.Count == 0)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "No signal history",
                Detail = $"{ticker} has not appeared in any {horizon} run yet."
            });
        }

        var metric = await _repository.GetMetricAsync(points[^1].RunDate, ticker, cancellationToken);

        return Ok(new TickerHistoryDto(
            ticker,
            metric?.CompanyName ?? ticker,
            metric?.Sector ?? "PSE",
            points));
    }

    /// <summary>
    /// Forward-outcome scorecard for one horizon: how often the desk was right, what the
    /// average realized result was in R, the profit factor, the Brier calibration score and
    /// the TRADE / SMALL_SIZE / WATCH_ONLY breakdown. This is the desk grading itself.
    /// </summary>
    [HttpGet("scorecard")]
    public async Task<ActionResult<SignalScorecardDto>> GetScorecard(
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        CancellationToken cancellationToken = default)
    {
        horizon = NormalizeHorizon(horizon);
        var scorecard = await _outcomes.BuildScorecardAsync(horizon, cancellationToken);
        return Ok(scorecard);
    }

    /// <summary>
    /// The screening funnel for one horizon: every name the screen evaluated — including the ones
    /// it refused — graded in R with the same ladder a pick is graded with, so a filter can be
    /// argued with evidence instead of faith. This is a control group, not a track record: nothing
    /// here enters the scorecard's counts, Brier score, calibration offset or verdict breakdown.
    /// </summary>
    [HttpGet("funnel")]
    public async Task<ActionResult<SignalFunnelAuditDto>> GetFunnelAudit(
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        CancellationToken cancellationToken = default)
    {
        horizon = NormalizeHorizon(horizon);
        var audit = await _outcomes.BuildFunnelAuditAsync(horizon, cancellationToken);
        return Ok(audit);
    }

    /// <summary>
    /// Cross-horizon accuracy and readiness report: the live ledger, the endorsed-only record, the
    /// funnel lift, the five-year holdout and the latest stored LLM-versus-Quant benchmark, with one
    /// PASS/FAIL/PENDING verdict per readiness gate.
    /// </summary>
    /// <remarks>
    /// Read-only and honest by construction. A gate with no evidence behind it is <c>PENDING</c>
    /// rather than a pass, and market-direction calls are re-graded from the stored tape by today's
    /// deterministic rules.
    /// </remarks>
    [HttpGet("accuracy")]
    public async Task<ActionResult<AccuracyReportDto>> GetAccuracy(
        CancellationToken cancellationToken = default)
    {
        var report = await _accuracy.BuildAsync(ManilaTimeZone.TodayPht(), cancellationToken);
        return Ok(report);
    }

    /// <summary>
    /// Persisted LLM-versus-Quant benchmark history for one book, newest first, so a run can be
    /// compared with the one before it instead of being re-read from the terminal transcript.
    /// </summary>
    [HttpGet("eval-llm")]
    public async Task<ActionResult<IReadOnlyList<PromptEvalHistoryItemDto>>> GetEvalLlmHistory(
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        [FromQuery] int limit = 10,
        CancellationToken cancellationToken = default)
    {
        horizon = NormalizeHorizon(horizon);

        var runs = await _repository.GetPromptEvalRunsAsync(
            horizon,
            Math.Clamp(limit, 1, 50),
            cancellationToken);

        return Ok(runs.Select(PromptEvalRunMapper.ToHistoryItem).ToList());
    }

    /// <summary>
    /// Offline walk-forward benchmark of the configured LLM ranker against the deterministic Quant
    /// Top-10 baseline over sampled historical sessions. Graded strictly causally on real forward
    /// OHLC bars.
    /// </summary>
    [HttpPost("eval-llm")]
    [EnableRateLimiting(DeskRateLimitPolicies.Expensive)]
    public async Task<ActionResult<PromptEvalResultDto>> EvalLlm(
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        [FromQuery] int sessions = PromptEvalService.DefaultSessions,
        [FromQuery] int? lookbackDays = null,
        CancellationToken cancellationToken = default)
    {
        if (_promptEval is null)
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "LLM evaluation unavailable",
                detail: "PromptEvalService is not registered in this host.");
        }

        horizon = NormalizeHorizon(horizon);

        if (sessions < 1 || sessions > PromptEvalService.MaxSessions)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Session count out of range",
                Detail = $"Pass sessions between 1 and {PromptEvalService.MaxSessions}."
            });
        }

        if (!DeskRequestLimits.IsLookbackAllowed(lookbackDays))
        {
            return LookbackOutOfRange();
        }

        if (!_workGate.TryEnter())
        {
            return WorkAlreadyRunning();
        }

        try
        {
            var result = await _promptEval.EvaluateAsync(
                horizon,
                sessions,
                ManilaTimeZone.TodayPht(),
                lookbackDays,
                cancellationToken);

            // A benchmark is evidence, not a setting: the run is appended before the response
            // leaves, so the accuracy report can cite exactly the run the operator just saw and the
            // next run has a predecessor to be compared with.
            await _repository.SavePromptEvalRunAsync(
                PromptEvalRunMapper.ToEntity(
                    result,
                    DateTime.UtcNow,
                    lookbackDays ?? PromptEvalService.DefaultLookbackCalendarDays),
                cancellationToken);

            return Ok(result);
        }
        catch (OllamaConfigurationException ex)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Ollama Cloud is not configured",
                detail: ex.Message);
        }
        catch (MarketDataUnavailableException ex)
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Benchmark data unavailable",
                detail: ex.Message);
        }
        catch (SignalGenerationException ex)
        {
            _logger.LogWarning(ex, "LLM benchmark failed for {Horizon}.", horizon);
            return Problem(
                statusCode: StatusCodes.Status502BadGateway,
                title: "Signal generation failed",
                detail: ex.Message);
        }
        finally
        {
            _workGate.Exit();
        }
    }

    /// <summary>
    /// Runs the live quant filter + signal engine for a date (defaults to the latest
    /// stored session, otherwise today in PHT). Market data is fetched from Yahoo
    /// Finance and PSE Edge; there is no demo seed and no offline engine.
    /// </summary>
    /// <remarks>
    /// This is the desk's live action, so it starts from the tape as it is now: the provider's
    /// short-lived upstream cache is dropped first, otherwise pressing the button twice inside
    /// ten minutes would replay the download of the first press. The historical endpoints
    /// (backtest, train) deliberately ride that cache — they read a two-year window whose newest
    /// bar a few minutes of staleness does not change, and reuse is what makes them fast.
    /// <para>
    /// A book already stored for the (date, horizon) pair is returned without calling the model,
    /// with <c>reused: true</c> on the DTO: a second press used to buy the same ranking twice.
    /// Pass <c>force=true</c> to regenerate deliberately (the terminal does that for a past
    /// session — "re-run this day" — but not for the latest one).
    /// </para>
    /// </remarks>
    [HttpPost("run-now")]
    [EnableRateLimiting(DeskRateLimitPolicies.Expensive)]
    public async Task<ActionResult<SignalRunDto>> RunNow(
        [FromQuery] string? date = null,
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        [FromQuery] bool force = false,
        CancellationToken cancellationToken = default)
    {
        horizon = NormalizeHorizon(horizon);

        DateOnly runDate;

        if (!string.IsNullOrWhiteSpace(date))
        {
            if (!TryParseDate(date, out runDate))
            {
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Invalid date",
                    Detail = "Pass date=YYYY-MM-DD, for example date=2026-11-24."
                });
            }
        }
        else
        {
            // The latest stored session is not "now": asking for it by default re-ran the same
            // frozen day and left the desk showing yesterday's tape. A run without a date means
            // today in Manila; the provider resolves the real session and the pipeline re-dates
            // the run when the exchange was closed.
            runDate = ManilaTimeZone.TodayPht();
        }

        // A second concurrent run would drop the download cache, re-fetch the whole session and
        // could overwrite this one's rows for the same (date, horizon). The first caller owns the
        // gate; the second is told so immediately instead of queueing behind minutes of work.
        if (!_workGate.TryEnter())
        {
            return WorkAlreadyRunning();
        }

        try
        {
            _marketData.InvalidateCache();

            var run = await _pipeline.RunAsync(runDate, horizon, force, cancellationToken);
            return Ok(run.Reused ? await EnrichReusedRunAsync(run, cancellationToken) : run);
        }
        catch (Exception ex) when (ex is OllamaConfigurationException or MarketDataUnavailableException or SignalGenerationException)
        {
            return RunFailure(ex, runDate);
        }
        finally
        {
            _workGate.Exit();
        }
    }

    /// <summary>
    /// Prices the whole session in one request: the four horizons in reporting order (DAY, WEEK,
    /// MONTH, YEAR), under one busy-gate and one cache invalidation. Books the desk already stored
    /// are reused, so the call is safe to repeat and resumes a partially stored session; pass
    /// <c>force=true</c> to regenerate every book.
    /// </summary>
    /// <remarks>
    /// A failure answers the same 400/502/503 as <c>run-now</c> and the books completed before it
    /// stay stored, so retrying only pays for the horizons that are still missing. It carries its
    /// own, tighter hourly ceiling: one call can spend four rankings, and the expensive budget
    /// counts requests, not model calls.
    /// </remarks>
    [HttpPost("run-all")]
    [EnableRateLimiting(DeskRateLimitPolicies.Session)]
    public async Task<ActionResult<IReadOnlyList<SignalRunDto>>> RunAll(
        [FromQuery] string? date = null,
        [FromQuery] bool force = false,
        CancellationToken cancellationToken = default)
    {
        DateOnly runDate;

        if (!string.IsNullOrWhiteSpace(date))
        {
            if (!TryParseDate(date, out runDate))
            {
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Invalid date",
                    Detail = "Pass date=YYYY-MM-DD, for example date=2026-11-24."
                });
            }
        }
        else
        {
            runDate = ManilaTimeZone.TodayPht();
        }

        if (!_workGate.TryEnter())
        {
            return WorkAlreadyRunning();
        }

        try
        {
            _marketData.InvalidateCache();

            var runs = await _pipeline.RunAllAsync(runDate, force, cancellationToken);
            var enriched = new List<SignalRunDto>(runs.Count);

            // Sequentially: the repository is one scoped DbContext, not a thread-safe fan-out.
            foreach (var run in runs)
            {
                enriched.Add(run.Reused ? await EnrichReusedRunAsync(run, cancellationToken) : run);
            }

            return Ok(enriched);
        }
        catch (Exception ex) when (ex is OllamaConfigurationException or MarketDataUnavailableException or SignalGenerationException)
        {
            return RunFailure(ex, runDate);
        }
        finally
        {
            _workGate.Exit();
        }
    }

    /// <summary>
    /// The one mapping from a generation failure to the wire: a missing key is the operator's fix
    /// (400), a dead feed is upstream (503) and a model refusal is a gateway problem (502).
    /// </summary>
    private ActionResult RunFailure(Exception exception, DateOnly runDate)
    {
        switch (exception)
        {
            case OllamaConfigurationException configuration:
                return Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Ollama Cloud is not configured",
                    detail: configuration.Message);

            case MarketDataUnavailableException market:
                return Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Market data unavailable",
                    detail: market.Message);

            default:
                _logger.LogWarning(exception, "Signal generation failed for {Date}.", runDate);
                return Problem(
                    statusCode: StatusCodes.Status502BadGateway,
                    title: "Signal generation failed",
                    detail: exception.Message);
        }
    }

    /// <summary>
    /// Imports the official PSE Daily Quotation Report for a stored session and overlays the
    /// per-ticker net foreign flow plus suspension disclosures. Provenance is recorded as
    /// pse-dqr-upload so an operator upload never masquerades as a live fetch.
    /// </summary>
    [HttpPost("quotation-report")]
    [RequestSizeLimit(MaxQuotationReportBytes)]
    public async Task<ActionResult<QuotationReportImportResultDto>> ImportQuotationReport(
        [FromForm] IFormFile? file,
        [FromForm] string? date,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Missing file",
                Detail = "Attach the PSE Daily Quotation Report as multipart form data in the 'file' field " +
                         "(PDF, CSV, TXT or TSV)."
            });
        }

        if (file.Length > MaxQuotationReportBytes)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "File too large",
                Detail = "The quotation-report upload limit is 25 MB."
            });
        }

        var extension = Path.GetExtension(file.FileName);

        if (!QuotationReportExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Unsupported file type",
                Detail = $"'{extension}' is not a quotation-report format. Upload a PDF, CSV, TXT or TSV export."
            });
        }

        DateOnly? sessionDate = null;

        if (!string.IsNullOrWhiteSpace(date))
        {
            if (!TryParseDate(date, out var parsedDate))
            {
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Invalid date",
                    Detail = "Pass date=YYYY-MM-DD, for example date=2026-11-24."
                });
            }

            sessionDate = parsedDate;
        }

        byte[] content;

        using (var buffer = new MemoryStream())
        {
            await file.CopyToAsync(buffer, cancellationToken);
            content = buffer.ToArray();
        }

        try
        {
            var result = await _quotationImports.ApplyAsync(sessionDate, file.FileName, content, cancellationToken);
            return Ok(result);
        }
        catch (QuotationReportImportException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Quotation report could not be applied",
                Detail = ex.Message
            });
        }
        catch (MarketSessionNotFoundException ex)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "No stored session for that trading day",
                Detail = ex.Message
            });
        }
    }

    /// <summary>
    /// Upcoming and recent Philippine / global macro and index-rebalance events.
    /// </summary>
    [HttpGet("macro-calendar")]
    public async Task<ActionResult<IReadOnlyList<MacroCalendarEventDto>>> GetMacroCalendar(
        [FromQuery] string? from = null,
        [FromQuery] string? to = null,
        CancellationToken cancellationToken = default)
    {
        DateOnly? fromDate = null;
        if (!string.IsNullOrWhiteSpace(from))
        {
            if (!TryParseDate(from, out var parsedFrom))
            {
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Invalid from date",
                    Detail = "Pass from=YYYY-MM-DD."
                });
            }

            fromDate = parsedFrom;
        }

        DateOnly? toDate = null;
        if (!string.IsNullOrWhiteSpace(to))
        {
            if (!TryParseDate(to, out var parsedTo))
            {
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Invalid to date",
                    Detail = "Pass to=YYYY-MM-DD."
                });
            }

            toDate = parsedTo;
        }

        var referenceDate = ManilaTimeZone.TodayPht();
        var events = await _repository.GetMacroEventsAsync(fromDate, toDate, cancellationToken);
        return Ok(FundamentalValuationCalculator.ToMacroEventDtos(events, referenceDate));
    }

    /// <summary>
    /// Adds an operator-tracked macro or rebalance event to the calendar.
    /// </summary>
    [HttpPost("macro-calendar")]
    public async Task<ActionResult<MacroCalendarEventDto>> AddMacroCalendarEvent(
        [FromBody] CreateMacroCalendarEventRequest request,
        CancellationToken cancellationToken = default)
    {
        var title = (request.Title ?? string.Empty).Trim();
        if (title.Length == 0 || title.Length > 160)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid event title",
                Detail = "Title is required and must be at most 160 characters."
            });
        }

        var impact = (request.Impact ?? "HIGH").Trim().ToUpperInvariant();
        if (impact is not ("HIGH" or "MEDIUM"))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid impact level",
                Detail = "Impact must be HIGH or MEDIUM."
            });
        }

        var saved = await _repository.AddMacroEventAsync(new MacroCalendarEvent
        {
            EventDate = request.EventDate,
            Category = Enum.IsDefined(request.Category) ? request.Category : MacroEventCategory.OTHER,
            Title = title,
            Impact = impact,
            Notes = (request.Notes ?? string.Empty).Trim(),
            Source = "operator"
        }, cancellationToken);

        var dto = FundamentalValuationCalculator.ToMacroEventDtos(new[] { saved }, ManilaTimeZone.TodayPht())[0];
        return CreatedAtAction(nameof(GetMacroCalendar), new { id = saved.Id }, dto);
    }

    /// <summary>
    /// Deletes an operator-added macro event. Built-in schedule entries return 409 Conflict.
    /// </summary>
    [HttpDelete("macro-calendar/{id:int}")]
    public async Task<IActionResult> DeleteMacroCalendarEvent(
        int id,
        CancellationToken cancellationToken = default)
    {
        var outcome = await _repository.DeleteMacroEventAsync(id, cancellationToken);
        return outcome switch
        {
            MacroEventDeleteResult.Deleted => NoContent(),
            MacroEventDeleteResult.BuiltinProtected => Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Built-in macro event is protected",
                Detail = "Built-in baseline macro events cannot be deleted from the API."
            }),
            _ => NotFound()
        };
    }

    /// <summary>
    /// The one-busy-job answer for the endpoints that fan out to the exchange and the model.
    /// A bare 409 in a trading terminal reads like a bug, so the problem says what is running and
    /// what to do about it.
    /// </summary>
    private ActionResult WorkAlreadyRunning() => Problem(
        statusCode: StatusCodes.Status409Conflict,
        title: "The desk is already running a job",
        detail: "Another live run or training job is in progress. Only one expensive job runs at a " +
                "time, so the desk cannot double its PSE Edge traffic or its model spend. Wait for " +
                "it to finish, then try again.");

    private async Task<IReadOnlyList<DateOptionDto>> BuildDateOptionsAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken)
    {
        var snapshotDates = (await _repository.GetSnapshotDatesAsync(cancellationToken)).ToHashSet();
        var runDates = (await _repository.GetRunDatesAsync(horizon, cancellationToken)).ToHashSet();

        return snapshotDates
            .Union(runDates)
            .OrderBy(date => date)
            .Select(date => new DateOptionDto(date, snapshotDates.Contains(date), runDates.Contains(date)))
            .ToList();
    }

    private async Task<LatestSignalsResponse> BuildEnvelopeAsync(
        SignalRun? run,
        DailyMarketSnapshot? snapshot,
        IReadOnlyList<StockDailyMetric> metrics,
        IReadOnlyList<DateOptionDto> dates,
        SignalHorizon horizon,
        CancellationToken cancellationToken)
    {
        var metricsByTicker = metrics.ToDictionary(m => m.Ticker, StringComparer.OrdinalIgnoreCase);

        // Order tickets are sized against the desk's own equity and heat, so the list can
        // render "Take Trade" numbers without the browser ever doing the arithmetic. One book
        // read feeds every pick, and each pick is sized for its own sector and pyramid state.
        var book = await _portfolio.GetBookSizingSnapshotAsync(cancellationToken, horizon);
        var warnings = run is null ? null : SignalPipelineService.BuildDataQualityWarnings(snapshot, metrics);

        IReadOnlyDictionary<string, StockFundamentalsDto>? fundamentalsByTicker = null;
        IReadOnlyDictionary<string, InsiderActivitySummaryDto>? insidersByTicker = null;
        IReadOnlyDictionary<string, ForeignFlowStreakDto>? foreignStreaksByTicker = null;
        IReadOnlyDictionary<string, TickerResearchNoteSummaryDto>? researchNotesByTicker = null;
        IReadOnlyList<MacroCalendarEventDto>? upcomingMacroEvents = null;

        var referenceDate = run?.RunDate ?? snapshot?.TradeDate;
        if (referenceDate is DateOnly refDate)
        {
            if (run is not null)
            {
                var context = await LoadStoredInstitutionalContextAsync(run, refDate, cancellationToken);
                fundamentalsByTicker = context.Fundamentals;
                insidersByTicker = context.Insiders;
                foreignStreaksByTicker = context.ForeignStreaks;
                researchNotesByTicker = context.ResearchNotes;
            }

            try
            {
                var events = await _repository.GetMacroEventsAsync(refDate, refDate.AddDays(10), cancellationToken);
                var dtos = FundamentalValuationCalculator.ToMacroEventDtos(events, refDate);
                if (dtos.Count > 0)
                {
                    upcomingMacroEvents = dtos;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Upcoming macro events load skipped for {Date}.", refDate);
            }
        }

        var runDto = run is null
            ? null
            : SignalRunMapper.ToDto(
                run,
                metricsByTicker,
                book,
                warnings,
                fundamentalsByTicker,
                insidersByTicker,
                foreignStreaksByTicker,
                researchNotesByTicker);

        // The trust pulse is the desk's own report card. A ledger read must never take the
        // whole terminal down, so any failure other than cancellation hides the pulse
        // instead of failing the response — a beginner should never see a 500 for honesty.
        TrustPulseDto? trustPulse = null;

        try
        {
            var scorecard = await _outcomes.BuildScorecardAsync(horizon, cancellationToken);
            trustPulse = MarketDirectionService.ToTrustPulse(scorecard);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Trust pulse for {Horizon} could not be built", horizon);
        }

        return new LatestSignalsResponse(
            runDto,
            snapshot is null ? null : MarketDataMapper.ToRegimeDto(snapshot, run, upcomingMacroEvents),
            dates,
            runDto?.Drops ?? Array.Empty<SignalDropDto>(),
            trustPulse);
    }

    /// <summary>
    /// The stored institutional context for a run's picks — fundamentals, Form 13-1 insider flow,
    /// foreign streaks and research notes — read from the desk's own tables. Best-effort: a read
    /// failure logs and returns empty, so a stored list still renders.
    /// </summary>
    private async Task<StoredInstitutionalContext> LoadStoredInstitutionalContextAsync(
        SignalRun run,
        DateOnly referenceDate,
        CancellationToken cancellationToken)
    {
        if (run.Items.Count == 0)
        {
            return StoredInstitutionalContext.Empty;
        }

        try
        {
            var runTickers = run.Items
                .Select(item => item.Ticker)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var storedFundamentals = await _repository.GetLatestFundamentalsAsync(runTickers, referenceDate, cancellationToken);
            var storedInsiders = await _repository.GetInsiderTransactionsAsync(
                runTickers,
                referenceDate.AddDays(-90),
                referenceDate,
                cancellationToken);
            var trailingMetrics = await _repository.GetMetricsRangeAsync(referenceDate.AddDays(-35), cancellationToken);
            var storedNotes = await _repository.GetResearchNotesForTickersAsync(runTickers, referenceDate, cancellationToken);

            return new StoredInstitutionalContext(
                storedFundamentals.Count == 0
                    ? null
                    : storedFundamentals.ToDictionary(
                        kvp => kvp.Key,
                        kvp => FundamentalValuationCalculator.ToDto(kvp.Value),
                        StringComparer.OrdinalIgnoreCase),
                FundamentalValuationCalculator.SummarizeInsidersByTicker(storedInsiders, referenceDate),
                FundamentalValuationCalculator.ComputeForeignFlowStreaksByTicker(trailingMetrics, referenceDate),
                storedNotes.Count == 0
                    ? null
                    : FundamentalValuationCalculator.SummarizeResearchNotesByTicker(storedNotes, referenceDate));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Institutional context enrichment skipped for {Date}.", referenceDate);
            return StoredInstitutionalContext.Empty;
        }
    }

    /// <summary>
    /// A reused book is the same stored row the list endpoints read, so it must carry the same
    /// institutional context. The pipeline cannot attach it (that path has no run tickers to read
    /// the stored tables for), so the controller fills it in — best-effort, and the plain book is
    /// still a valid answer if a table read fails.
    /// </summary>
    private async Task<SignalRunDto> EnrichReusedRunAsync(
        SignalRunDto run,
        CancellationToken cancellationToken)
    {
        try
        {
            var horizon = Enum.Parse<SignalHorizon>(run.Horizon, ignoreCase: true);
            var stored = await _repository.GetRunAsync(run.RunDate, horizon, cancellationToken);

            if (stored is null)
            {
                return run;
            }

            var snapshot = await _repository.GetSnapshotAsync(run.RunDate, cancellationToken);
            var metrics = await _repository.GetMetricsAsync(run.RunDate, cancellationToken);
            var metricsByTicker = metrics.ToDictionary(m => m.Ticker, StringComparer.OrdinalIgnoreCase);
            var book = await _portfolio.GetBookSizingSnapshotAsync(cancellationToken, horizon);
            var context = await LoadStoredInstitutionalContextAsync(stored, stored.RunDate, cancellationToken);

            return SignalRunMapper.ToDto(
                stored,
                metricsByTicker,
                book,
                SignalPipelineService.BuildDataQualityWarnings(snapshot, metrics),
                context.Fundamentals,
                context.Insiders,
                context.ForeignStreaks,
                context.ResearchNotes,
                reused: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Stored-context enrichment skipped for the reused {Horizon} run.", run.Horizon);
            return run;
        }
    }

    /// <summary>What the list endpoints attach to each pick from the desk's stored tables.</summary>
    private sealed record StoredInstitutionalContext(
        IReadOnlyDictionary<string, StockFundamentalsDto>? Fundamentals,
        IReadOnlyDictionary<string, InsiderActivitySummaryDto>? Insiders,
        IReadOnlyDictionary<string, ForeignFlowStreakDto>? ForeignStreaks,
        IReadOnlyDictionary<string, TickerResearchNoteSummaryDto>? ResearchNotes)
    {
        public static StoredInstitutionalContext Empty { get; } = new(null, null, null, null);
    }

    private static BadRequestObjectResult LookbackOutOfRange() =>
        new(new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Lookback out of range",
            Detail = DeskRequestLimits.LookbackRequirement
        });

    private static SignalHorizon NormalizeHorizon(SignalHorizon horizon) =>
        Enum.IsDefined(horizon) ? horizon : SignalHorizon.WEEK;

    private static bool TryParseDate(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(
            (value ?? string.Empty).Trim(),
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date);
}

