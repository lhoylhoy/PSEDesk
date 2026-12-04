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
/// REST surface for the Philippine / global macro and index-rebalance calendar.
/// </summary>
[ApiController]
[Route("api/signals")]
public sealed class MacroCalendarController : ControllerBase
{
    private readonly ISignalRepository _repository;

    public MacroCalendarController(ISignalRepository repository)
    {
        _repository = repository;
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
            if (!SignalControllerHelpers.TryParseDate(from, out var parsedFrom))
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
            if (!SignalControllerHelpers.TryParseDate(to, out var parsedTo))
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
}
