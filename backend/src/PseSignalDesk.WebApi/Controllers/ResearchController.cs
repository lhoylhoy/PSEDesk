using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PseSignalDesk.Application.Interfaces;
using PseSignalDesk.Application.Models;
using PseSignalDesk.Application.Services;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.WebApi.Services;

namespace PseSignalDesk.WebApi.Controllers;

/// <summary>
/// On-demand research for a single PSE ticker, point-in-time Ticker Research Vault notes
/// (Tier 3/4 channel checks and operational KPIs), and the Tier 2 Valuation &amp; Factor
/// Comps Screener universe.
/// </summary>
[ApiController]
[Route("api/research")]
public sealed class ResearchController : ControllerBase
{
    /// <summary>Longest symbol the on-demand research route accepts; the longest tracked one is five.</summary>
    private const int MaxTickerLength = 10;

    private readonly TickerResearchService _research;
    private readonly ISignalRepository _repository;
    private readonly ScreenerService _screener;

    public ResearchController(
        TickerResearchService research,
        ISignalRepository repository,
        ScreenerService screener)
    {
        _research = research;
        _repository = repository;
        _screener = screener;
    }

    /// <summary>
    /// The listed universe: ticker, company name and sector, never a price. Discovered from the
    /// exchange's own directory, so the browser's search box covers every listed equity instead of
    /// a compiled list. It is metadata that changes a few times a year, so the browser may hold it
    /// for an hour.
    /// </summary>
    [HttpGet("catalog")]
    [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Client)]
    public async Task<ActionResult<IReadOnlyList<CatalogStockDto>>> GetCatalog(
        CancellationToken cancellationToken)
    {
        var catalog = await _research.GetCatalogAsync(cancellationToken);

        return Ok(catalog);
    }

    /// <summary>
    /// Tier 2 interactive Valuation &amp; Factor Comps Screener universe for a stored session.
    /// </summary>
    [HttpGet("screener")]
    public async Task<ActionResult<ScreenerUniverseResponseDto>> GetScreener(
        [FromQuery] string? date = null,
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        CancellationToken cancellationToken = default)
    {
        DateOnly? parsedDate = null;
        if (!string.IsNullOrWhiteSpace(date))
        {
            if (!DateOnly.TryParseExact(date.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var explicitDate))
            {
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Invalid date",
                    Detail = "Pass date=YYYY-MM-DD, for example date=2026-11-28."
                });
            }

            parsedDate = explicitDate;
        }

        if (!Enum.IsDefined(horizon))
        {
            horizon = SignalHorizon.WEEK;
        }

        var response = await _screener.GetUniverseAsync(parsedDate, horizon, cancellationToken);
        return Ok(response);
    }

    /// <summary>
    /// Lists point-in-time Ticker Research Vault entries (optionally scoped to one ticker and cutoff date).
    /// </summary>
    [HttpGet("notes")]
    public async Task<ActionResult<IReadOnlyList<TickerResearchNoteDto>>> ListNotes(
        [FromQuery] string? ticker = null,
        [FromQuery] string? asOfDate = null,
        [FromQuery] int? limit = null,
        CancellationToken cancellationToken = default)
    {
        DateOnly? cutoff = null;
        if (!string.IsNullOrWhiteSpace(asOfDate))
        {
            if (!DateOnly.TryParseExact(asOfDate.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedCutoff))
            {
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Invalid cutoff date",
                    Detail = "Pass asOfDate=YYYY-MM-DD, for example asOfDate=2026-11-28."
                });
            }

            cutoff = parsedCutoff;
        }

        var normalizedTicker = NormalizeTicker(ticker);
        var notes = await _repository.GetResearchNotesAsync(normalizedTicker, cutoff, limit, cancellationToken);
        return Ok(notes.Select(FundamentalValuationCalculator.ToNoteDto).ToList());
    }

    /// <summary>
    /// Stores a new point-in-time Ticker Research Vault entry. Requires explicit confirmation
    /// that the note contains no material non-public information.
    /// </summary>
    [HttpPost("notes")]
    public async Task<ActionResult<TickerResearchNoteDto>> CreateNote(
        [FromBody] CreateTickerResearchNoteRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid request",
                Detail = "Provide a JSON payload representing the research note."
            });
        }

        if (!request.ConfirmNoMnpi)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Non-MNPI confirmation required",
                Detail = "Confirm that the research note contains no material non-public or personal " +
                         "confidential information before saving (confirmNoMnpi=true)."
            });
        }

        var ticker = NormalizeTicker(request.Ticker);
        if (string.IsNullOrEmpty(ticker) || ticker.Length > 16)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid ticker",
                Detail = "Provide a valid PSE ticker symbol up to 16 characters (for example ICT or BDO)."
            });
        }

        if (ValidateNoteFields(
                request.Category,
                request.Conviction,
                request.Title,
                request.Body,
                request.KpiSummary,
                request.SourceAttribution) is ProblemDetails validationError)
        {
            return BadRequest(validationError);
        }

        var now = DateTime.UtcNow;
        var entity = new TickerResearchNote
        {
            Ticker = ticker,
            AsOfDate = request.AsOfDate,
            Category = request.Category,
            Conviction = request.Conviction,
            Title = request.Title.Trim(),
            Body = request.Body.Trim(),
            KpiSummary = NullIfBlank(request.KpiSummary),
            SourceAttribution = NullIfBlank(request.SourceAttribution),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        var saved = await _repository.AddResearchNoteAsync(entity, cancellationToken);
        var dto = FundamentalValuationCalculator.ToNoteDto(saved);
        return Created($"/api/research/notes/{dto.Id}", dto);
    }

    /// <summary>
    /// Updates an existing Ticker Research Vault entry.
    /// </summary>
    [HttpPut("notes/{id:int}")]
    public async Task<ActionResult<TickerResearchNoteDto>> UpdateNote(
        int id,
        [FromBody] UpdateTickerResearchNoteRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid request",
                Detail = "Provide a JSON payload representing the updated note."
            });
        }

        if (ValidateNoteFields(
                request.Category,
                request.Conviction,
                request.Title,
                request.Body,
                request.KpiSummary,
                request.SourceAttribution) is ProblemDetails validationError)
        {
            return BadRequest(validationError);
        }

        var existing = await _repository.GetResearchNoteByIdAsync(id, cancellationToken);
        if (existing is null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Unknown research note",
                Detail = $"No research vault note exists with id {id}."
            });
        }

        var updated = new TickerResearchNote
        {
            Id = existing.Id,
            Ticker = existing.Ticker,
            AsOfDate = request.AsOfDate,
            Category = request.Category,
            Conviction = request.Conviction,
            Title = request.Title.Trim(),
            Body = request.Body.Trim(),
            KpiSummary = NullIfBlank(request.KpiSummary),
            SourceAttribution = NullIfBlank(request.SourceAttribution),
            CreatedAtUtc = existing.CreatedAtUtc,
            UpdatedAtUtc = DateTime.UtcNow
        };

        var saved = await _repository.UpdateResearchNoteAsync(updated, cancellationToken);
        if (saved is null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Unknown research note",
                Detail = $"No research vault note exists with id {id}."
            });
        }

        return Ok(FundamentalValuationCalculator.ToNoteDto(saved));
    }

    /// <summary>
    /// Deletes a Ticker Research Vault entry by id.
    /// </summary>
    [HttpDelete("notes/{id:int}")]
    public async Task<IActionResult> DeleteNote(int id, CancellationToken cancellationToken = default)
    {
        var deleted = await _repository.DeleteResearchNoteAsync(id, cancellationToken);
        if (!deleted)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Unknown research note",
                Detail = $"No research vault note exists with id {id}."
            });
        }

        return NoContent();
    }

    [HttpGet("{symbol}")]
    [EnableRateLimiting(DeskRateLimitPolicies.Upstream)]
    public async Task<ActionResult<TickerResearchDto>> GetResearch(
        string symbol,
        [FromQuery] SignalHorizon horizon = SignalHorizon.WEEK,
        [FromQuery] decimal? averageCost = null,
        [FromQuery] int? shares = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(symbol))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid ticker",
                Detail = "Provide a PSE ticker such as ICT or BDO."
            });
        }

        // A symbol that cannot be a PSE ticker is refused before the fan-out: an hourly Upstream
        // permit and a 30-second upstream timeout are the wrong price for a typo. The gate is about
        // shape only — research deliberately serves names outside the tracked catalog, so a
        // well-formed symbol still goes to the feed and answers 503 when it has no history.
        var normalizedSymbol = NormalizeTicker(symbol);

        if (normalizedSymbol is null || !IsPlausibleTicker(normalizedSymbol))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid ticker",
                Detail = $"'{symbol.Trim()}' is not a PSE ticker symbol. Pass 1-10 letters or digits " +
                         "(for example ICT, BDO, MWIDE), optionally with a .PS suffix — " +
                         "GET /api/research/catalog lists the names this desk tracks."
            });
        }

        if (averageCost is decimal cost && cost <= 0m)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid average cost",
                Detail = "Pass the price you actually paid, for example averageCost=52.30. It must be greater than zero."
            });
        }

        if (shares is int held && held < 0)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid share count",
                Detail = "Pass the shares you own, for example shares=200. It cannot be negative."
            });
        }

        if (!Enum.IsDefined(horizon))
        {
            horizon = SignalHorizon.WEEK;
        }

        try
        {
            return Ok(await _research.ResearchAsync(
                symbol,
                horizon,
                cancellationToken,
                averageCost,
                shares));
        }
        catch (MarketDataUnavailableException ex)
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Research data unavailable",
                detail: ex.Message);
        }
    }

    private static string? NormalizeTicker(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim().ToUpperInvariant();
        return trimmed.EndsWith(".PS", StringComparison.Ordinal) ? trimmed[..^3] : trimmed;
    }

    /// <summary>
    /// The shape of a PSE symbol: one to ten ASCII letters or digits (a preferred series such as
    /// <c>MWP2A</c> qualifies), which the exchange also punctuates with <c>&amp;</c> or <c>-</c>,
    /// and at least one letter so a bare number is refused. The longest tracked symbol is five
    /// characters, so ten leaves room for a new listing while a typed sentence or a pasted name
    /// never reaches the feed.
    /// </summary>
    private static bool IsPlausibleTicker(string symbol)
    {
        if (symbol.Length is 0 or > MaxTickerLength)
        {
            return false;
        }

        var hasLetter = false;

        foreach (var character in symbol)
        {
            if (char.IsAsciiLetter(character))
            {
                hasLetter = true;
            }
            else if (!char.IsAsciiDigit(character) && character is not ('&' or '-'))
            {
                return false;
            }
        }

        return hasLetter;
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ProblemDetails? ValidateNoteFields(
        ResearchNoteCategory category,
        ResearchNoteConviction conviction,
        string? title,
        string? body,
        string? kpiSummary,
        string? sourceAttribution)
    {
        if (!Enum.IsDefined(category))
        {
            return new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid category",
                Detail = "Category must be CHANNEL_CHECK, EARNINGS_QA, MANAGEMENT_CALL, OPERATIONAL_KPI or THESIS_MEMO."
            };
        }

        if (!Enum.IsDefined(conviction))
        {
            return new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid conviction",
                Detail = "Conviction must be BULLISH, NEUTRAL or BEARISH."
            };
        }

        var trimmedTitle = (title ?? string.Empty).Trim();
        if (trimmedTitle.Length is 0 or > 160)
        {
            return new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid title",
                Detail = "Provide a note title between 1 and 160 characters."
            };
        }

        var trimmedBody = (body ?? string.Empty).Trim();
        if (trimmedBody.Length is 0 or > 4000)
        {
            return new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid note body",
                Detail = "Provide research note text between 1 and 4,000 characters."
            };
        }

        if (kpiSummary is { Length: > 240 })
        {
            return new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "KPI summary too long",
                Detail = "Keep KPI summary within 240 characters."
            };
        }

        if (sourceAttribution is { Length: > 160 })
        {
            return new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Source attribution too long",
                Detail = "Keep source attribution within 160 characters."
            };
        }

        return null;
    }
}
