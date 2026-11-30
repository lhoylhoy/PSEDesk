using PseSignalDesk.Domain.Enums;

namespace PseSignalDesk.Domain.Entities;

/// <summary>
/// Point-in-time primary research note (Tier 3/4: channel checks, management calls,
/// earnings Q&amp;A takeaways, or sector operational KPIs) attached to a PSE ticker.
/// </summary>
public class TickerResearchNote
{
    public int Id { get; set; }

    public string Ticker { get; set; } = string.Empty;

    public DateOnly AsOfDate { get; set; }

    public ResearchNoteCategory Category { get; set; }

    public ResearchNoteConviction Conviction { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public string? KpiSummary { get; set; }

    public string? SourceAttribution { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
