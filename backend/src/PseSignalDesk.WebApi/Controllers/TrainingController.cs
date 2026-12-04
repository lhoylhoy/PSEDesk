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
/// REST surface for the desk's own money-manager models and its realized memory: the
/// walk-forward backtest, the stored report cards, training runs and the desk memory.
/// </summary>
[ApiController]
[Route("api/signals")]
public sealed class TrainingController : ControllerBase
{
    private readonly BacktestService _backtests;
    private readonly MoneyManagerTrainingService _training;
    private readonly SignalOutcomeService _outcomes;
    private readonly DeskWorkGate _workGate;
    private readonly ILogger<TrainingController> _logger;

    public TrainingController(
        BacktestService backtests,
        MoneyManagerTrainingService training,
        SignalOutcomeService outcomes,
        DeskWorkGate workGate,
        ILogger<TrainingController> logger)
    {
        _backtests = backtests;
        _training = training;
        _outcomes = outcomes;
        _workGate = workGate;
        _logger = logger;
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
        horizon = SignalControllerHelpers.NormalizeHorizon(horizon);

        if (!DeskRequestLimits.IsLookbackAllowed(lookbackDays))
        {
            return SignalControllerHelpers.LookbackOutOfRange();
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
                await _training.GetModelAsync(SignalControllerHelpers.NormalizeHorizon(horizon.Value), cancellationToken)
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
        horizon = SignalControllerHelpers.NormalizeHorizon(horizon);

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
            return SignalControllerHelpers.LookbackOutOfRange();
        }

        if (!_workGate.TryEnter())
        {
            return SignalControllerHelpers.DeskBusyConflict(this);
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
        horizon = SignalControllerHelpers.NormalizeHorizon(horizon);

        return Ok(await _outcomes.BuildDeskMemoryAsync(horizon, cancellationToken));
    }
}
