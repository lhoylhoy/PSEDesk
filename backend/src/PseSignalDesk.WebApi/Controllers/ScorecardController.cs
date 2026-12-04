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
/// REST surface for the desk grading itself: the forward-outcome scorecard, the screening
/// funnel audit, the cross-horizon accuracy report and the LLM-versus-Quant benchmark.
/// </summary>
[ApiController]
[Route("api/signals")]
public sealed class ScorecardController : ControllerBase
{
    private readonly ISignalRepository _repository;
    private readonly SignalOutcomeService _outcomes;
    private readonly AccuracyReportService _accuracy;
    private readonly DeskWorkGate _workGate;
    private readonly ILogger<ScorecardController> _logger;
    private readonly PromptEvalService? _promptEval;

    public ScorecardController(
        ISignalRepository repository,
        SignalOutcomeService outcomes,
        AccuracyReportService accuracy,
        DeskWorkGate workGate,
        ILogger<ScorecardController> logger,
        PromptEvalService? promptEval = null)
    {
        _repository = repository;
        _outcomes = outcomes;
        _accuracy = accuracy;
        _workGate = workGate;
        _logger = logger;
        _promptEval = promptEval;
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
        horizon = SignalControllerHelpers.NormalizeHorizon(horizon);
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
        horizon = SignalControllerHelpers.NormalizeHorizon(horizon);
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
        horizon = SignalControllerHelpers.NormalizeHorizon(horizon);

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

        horizon = SignalControllerHelpers.NormalizeHorizon(horizon);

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
            return SignalControllerHelpers.LookbackOutOfRange();
        }

        if (!_workGate.TryEnter())
        {
            return SignalControllerHelpers.DeskBusyConflict(this);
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
}
