using PseSignalDesk.Application.Models;

namespace PseSignalDesk.Application.Interfaces;

/// <summary>
/// Parses the official PSE Daily Quotation Report. Implementations must be pure: the same
/// bytes always produce the same report, and an unreadable or unrelated file must return an
/// empty report rather than fabricate zero foreign flows.
/// </summary>
public interface IDailyQuotationParser
{
    /// <summary>
    /// Parses <paramref name="content"/> using the file name to choose the PDF or delimited
    /// path. Supported extensions: <c>.pdf</c>, <c>.csv</c>, <c>.txt</c> and <c>.tsv</c>.
    /// </summary>
    /// <param name="fileName">Used to choose the PDF or delimited path.</param>
    /// <param name="content">The report's bytes.</param>
    /// <param name="listedSymbols">
    /// The symbols the report may name — the session's live universe, discovered from the exchange.
    /// A free-form report row prints a company name before its numbers, so this vocabulary is what
    /// lets the parser find the ticker column. It is a parameter rather than a field because a
    /// compiled list would silently drop every listing outside it.
    /// </param>
    ParsedDailyQuotationReport Parse(
        string fileName,
        byte[] content,
        IReadOnlySet<string> listedSymbols);
}
