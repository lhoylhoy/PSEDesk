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
/// The answers and normalizations every <c>api/signals</c> controller shares, so a split
/// controller cannot drift from its siblings on a status code or a default.
/// </summary>
internal static class SignalControllerHelpers
{
    internal static BadRequestObjectResult LookbackOutOfRange() =>
        new(new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Lookback out of range",
            Detail = DeskRequestLimits.LookbackRequirement
        });

    internal static SignalHorizon NormalizeHorizon(SignalHorizon horizon) =>
        Enum.IsDefined(horizon) ? horizon : SignalHorizon.WEEK;

    internal static bool TryParseDate(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(
            (value ?? string.Empty).Trim(),
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date);

    /// <summary>
    /// The one-busy-job answer for the endpoints that fan out to the exchange and the model.
    /// A bare 409 in a trading terminal reads like a bug, so the problem says what is running and
    /// what to do about it.
    /// </summary>
    internal static ActionResult DeskBusyConflict(ControllerBase controller) => controller.Problem(
        statusCode: StatusCodes.Status409Conflict,
        title: "The desk is already running a job",
        detail: "Another live run or training job is in progress. Only one expensive job runs at a " +
                "time, so the desk cannot double its PSE Edge traffic or its model spend. Wait for " +
                "it to finish, then try again.");
}
