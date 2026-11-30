using PseSignalDesk.Domain.Enums;

namespace PseSignalDesk.Domain.Entities;

/// <summary>
/// One director or principal officer transaction parsed from a PSE Edge Form 13-1 filing
/// (<c>openDiscViewer.do</c> -> <c>downloadHtml.do</c>). Common shares only.
/// </summary>
public class InsiderTransaction
{
    public int Id { get; set; }

    public string Ticker { get; set; } = string.Empty;

    public string EdgeNo { get; set; } = string.Empty;

    public int RowOrdinal { get; set; }

    public DateOnly AnnouncedDate { get; set; }

    public DateOnly? TransactionDate { get; set; }

    public string InsiderName { get; set; } = string.Empty;

    public string InsiderRole { get; set; } = string.Empty;

    public string SecurityType { get; set; } = string.Empty;

    public InsiderTransactionDirection Direction { get; set; }

    public long Shares { get; set; }

    public decimal? PricePerSharePhp { get; set; }

    public decimal? TotalValuePhp { get; set; }

    public string OwnershipForm { get; set; } = string.Empty;
}
