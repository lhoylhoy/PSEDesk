using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PseSignalDesk.Application.Analytics;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Outcomes;
using PseSignalDesk.Application.Portfolio;
using PseSignalDesk.Application.Research;
using PseSignalDesk.Application.Signals;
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
    private readonly ISignalRepository _repository;
    private readonly SignalPipelineService _pipeline;
    private readonly SignalOutcomeService _outcomes;
    private readonly PortfolioService _portfolio;
    private readonly DailyQuotationImportService _quotationImports;
    private readonly IMarketDataProvider _marketData;
    private readonly DeskWorkGate _workGate;
    private readonly ILogger<SignalsController> _logger;

    public SignalsController(
        ISignalRepository repository,
        SignalPipelineService pipeline,
        SignalOutcomeService outcomes,
        PortfolioService portfolio,
        DailyQuotationImportService quotationImports,
        IMarketDataProvider marketData,
        DeskWorkGate workGate,
        ILogger<SignalsController> logger)
    {
        _repository = repository;
        _pipeline = pipeline;
        _outcomes = outcomes;
        _portfolio = portfolio;
        _quotationImports = quotationImports;
        _marketData = marketData;
        _workGate = workGate;
        _logger = logger;
    }

    private const long MaxQuotationReportBytes = 25 * 1024 * 1024;

    private static readonly string[] QuotationReportExtensions = { ".pdf", ".csv", ".txt", ".tsv" };

    /// <summary>
    /// Latest generated list for the horizon. When a date only has market data the
    /// response still contains the regime strip plus a null run, so the UI can show a CTA.
    /// </summary>
    [HttpGet("latest")]
    public async Task<ActionResult<LatestSignalsResponse>> GetLatest(
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        CancellationToken cancellationToken = default)
    {
        horizon = SignalControllerHelpers.NormalizeHorizon(horizon);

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
        if (!SignalControllerHelpers.TryParseDate(date, out var runDate))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid date",
                Detail = "Pass date=YYYY-MM-DD, for example date=2026-11-24."
            });
        }

        horizon = SignalControllerHelpers.NormalizeHorizon(horizon);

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
        horizon = SignalControllerHelpers.NormalizeHorizon(horizon);
        var dates = await BuildDateOptionsAsync(horizon, cancellationToken);
        return Ok(dates);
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

        horizon = SignalControllerHelpers.NormalizeHorizon(horizon);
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
        horizon = SignalControllerHelpers.NormalizeHorizon(horizon);

        DateOnly runDate;

        if (!string.IsNullOrWhiteSpace(date))
        {
            if (!SignalControllerHelpers.TryParseDate(date, out runDate))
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
            return SignalControllerHelpers.DeskBusyConflict(this);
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
            if (!SignalControllerHelpers.TryParseDate(date, out runDate))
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
            return SignalControllerHelpers.DeskBusyConflict(this);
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
            if (!SignalControllerHelpers.TryParseDate(date, out var parsedDate))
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
}
