using PseSignalDesk.Application.Models;

namespace PseSignalDesk.Application.Interfaces;

/// <summary>
/// Ranks several horizons in one model call. Implemented by the same engine that satisfies
/// <see cref="IOllamaSignalEngine"/>, so a caller that already holds a signal engine simply casts it:
/// a test double (or any engine that only knows the single-book contract) degrades to one call per
/// book instead of failing.
/// <para>
/// The implementation is responsible for parse retries, for dropping only the books whose payload
/// was invalid, and for reporting the shared provenance of the call.
/// </para>
/// </summary>
public interface IOllamaSignalSessionEngine
{
    Task<OllamaSessionResult> GenerateSessionAsync(
        OllamaSessionRequest request,
        CancellationToken cancellationToken = default);
}
