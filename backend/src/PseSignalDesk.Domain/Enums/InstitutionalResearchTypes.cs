namespace PseSignalDesk.Domain.Enums;

/// <summary>
/// Direction of an exchange-disclosed insider transaction (PSE Form 13-1 / SEC 23-B).
/// </summary>
public enum InsiderTransactionDirection
{
    ACQUIRED,
    DISPOSED
}

/// <summary>
/// Scheduled Philippine or global macro/index catalyst tracked by the event calendar.
/// </summary>
public enum MacroEventCategory
{
    BSP_RATE,
    PH_CPI,
    PH_GDP,
    FED_FOMC,
    PSEI_REBALANCE,
    MSCI_REBALANCE,
    OTHER
}

/// <summary>
/// Primary-research category for a point-in-time Ticker Research Vault entry.
/// </summary>
public enum ResearchNoteCategory
{
    CHANNEL_CHECK,
    EARNINGS_QA,
    MANAGEMENT_CALL,
    OPERATIONAL_KPI,
    THESIS_MEMO
}

/// <summary>
/// Directional stance of an operator's research note.
/// </summary>
public enum ResearchNoteConviction
{
    BULLISH,
    NEUTRAL,
    BEARISH
}
