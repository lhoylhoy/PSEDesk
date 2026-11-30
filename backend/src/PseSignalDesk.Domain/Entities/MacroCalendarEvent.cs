using PseSignalDesk.Domain.Enums;

namespace PseSignalDesk.Domain.Entities;

/// <summary>
/// A scheduled Philippine or global macro/rebalance event surfaced in the regime strip
/// and prompt context so sudden event-risk windows are visible before sizing trades.
/// </summary>
public class MacroCalendarEvent
{
    public int Id { get; set; }

    public DateOnly EventDate { get; set; }

    public MacroEventCategory Category { get; set; }

    public string Title { get; set; } = string.Empty;

    /// <summary><c>HIGH</c> or <c>MEDIUM</c>.</summary>
    public string Impact { get; set; } = "HIGH";

    public string Notes { get; set; } = string.Empty;

    /// <summary><c>builtin</c> (protected) or <c>operator</c> (deletable).</summary>
    public string Source { get; set; } = "builtin";
}
