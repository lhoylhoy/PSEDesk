using PseSignalDesk.Domain.Enums;

namespace PseSignalDesk.Application.Models;

/// <summary>
/// One whole session priced by a single model call. Each book carries its own candidate table,
/// playbook grounding, prior list and book state; what they share is the session — the same tape,
/// the same regime, the same macro dials and the same breadth — so that shared block is prompt text
/// the desk pays for once instead of four times.
/// </summary>
public sealed record OllamaSessionRequest(
    DateOnly TradeDate,
    IReadOnlyList<OllamaSignalRequest> Books)
{
    /// <summary>
    /// The horizons this call must answer, in the order the books were prepared. Computed rather than
    /// captured so a book list replaced with <c>with</c> can never disagree with the contract.
    /// </summary>
    public IReadOnlyList<SignalHorizon> Horizons => Books.Select(book => book.Horizon).ToList();
}

/// <summary>
/// The books a session call actually produced, keyed by horizon. A book the model answered with an
/// invalid payload is simply absent, so the caller can re-ask for that horizon alone instead of
/// discarding the three books that were fine.
/// </summary>
public sealed record OllamaSessionResult(
    IReadOnlyDictionary<SignalHorizon, OllamaSignalOutput> Books,
    OllamaGenerationMetadata Metadata);
