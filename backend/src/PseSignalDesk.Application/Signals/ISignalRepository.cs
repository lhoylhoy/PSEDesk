using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Research;

namespace PseSignalDesk.Application.Signals;

/// <summary>
/// Persistence boundary for market snapshots, computed metrics and signal runs.
/// </summary>
public interface ISignalRepository
{
    Task<DailyMarketSnapshot?> GetSnapshotAsync(DateOnly tradeDate, CancellationToken cancellationToken = default);

    Task<DailyMarketSnapshot?> GetLatestSnapshotAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StockDailyMetric>> GetMetricsAsync(DateOnly tradeDate, CancellationToken cancellationToken = default);

    Task<StockDailyMetric?> GetMetricAsync(DateOnly tradeDate, string ticker, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DateOnly>> GetSnapshotDatesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DateOnly>> GetRunDatesAsync(SignalHorizon horizon, CancellationToken cancellationToken = default);

    Task<SignalRun?> GetLatestRunAsync(SignalHorizon horizon, CancellationToken cancellationToken = default);

    Task<SignalRun?> GetRunAsync(DateOnly runDate, SignalHorizon horizon, CancellationToken cancellationToken = default);

    Task<SignalRun?> GetPreviousRunAsync(
        DateOnly beforeDate,
        SignalHorizon horizon,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SignalRun>> GetRunsForTickerAsync(
        string ticker,
        SignalHorizon horizon,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Every stored run (items included) for the outcome ledger and scorecard. A null
    /// horizon returns all four books.
    /// </summary>
    Task<IReadOnlyList<SignalRun>> GetAllRunsAsync(
        SignalHorizon? horizon = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Stored metric rows on or after <paramref name="fromDate"/>, used to grade prior
    /// picks against the sessions that followed them without refetching a feed.
    /// </summary>
    Task<IReadOnlyList<StockDailyMetric>> GetMetricsRangeAsync(
        DateOnly fromDate,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists resolved outcome fields on already-stored signal items.
    /// </summary>
    Task UpdateResolvedOutcomesAsync(
        IReadOnlyList<SignalItem> items,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists resolved outcome fields on already-stored funnel rows. Defaulted so a test double
    /// that only grades picks keeps compiling; the real repository always implements it.
    /// </summary>
    Task UpdateResolvedFunnelAsync(
        IReadOnlyList<SignalFunnelEntry> entries,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <summary>
    /// Every stored market snapshot, oldest first, used to grade the desk's market-direction calls
    /// against the PSEi return that followed them. Defaulted so a test double that only serves a
    /// single session keeps compiling; the real repository always implements it.
    /// </summary>
    Task<IReadOnlyList<DailyMarketSnapshot>> GetAllSnapshotsAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DailyMarketSnapshot>>(Array.Empty<DailyMarketSnapshot>());

    /// <summary>
    /// Appends one completed LLM-versus-Quant benchmark. A benchmark is evidence, not a setting, so
    /// every call is kept as its own history row instead of replacing the previous answer.
    /// </summary>
    Task SavePromptEvalRunAsync(
        PromptEvalRun run,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    /// <summary>
    /// Persisted benchmark history for one book, newest first. Defaulted so lightweight test doubles
    /// written before the benchmark history existed still compile.
    /// </summary>
    Task<IReadOnlyList<PromptEvalRun>> GetPromptEvalRunsAsync(
        SignalHorizon horizon,
        int limit = 10,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PromptEvalRun>>(Array.Empty<PromptEvalRun>());

    Task SaveMarketDataAsync(
        MarketDataBatch batch,
        IReadOnlyList<StockDailyMetric> metrics,
        CancellationToken cancellationToken = default);

    Task SaveSignalRunAsync(SignalRun run, CancellationToken cancellationToken = default);

    /// <summary>
    /// The active learned model for one horizon, or null when none has been fitted yet.
    /// Defaulted so lightweight test doubles written before the money-manager trainer still
    /// compile; the real repository overrides it.
    /// </summary>
    Task<TrainedHorizonModel?> GetTrainedModelAsync(
        SignalHorizon horizon,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<TrainedHorizonModel?>(null);

    /// <summary>Every stored horizon model, newest row per horizon.</summary>
    Task<IReadOnlyList<TrainedHorizonModel>> GetTrainedModelsAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TrainedHorizonModel>>(Array.Empty<TrainedHorizonModel>());

    /// <summary>
    /// Upserts one horizon's model. A horizon has exactly one row: retraining replaces the
    /// previous weights instead of accumulating contradictory ones.
    /// </summary>
    Task SaveTrainedModelAsync(
        TrainedHorizonModel model,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    Task<IReadOnlyDictionary<string, StockFundamentalSnapshot>> GetLatestFundamentalsAsync(
        IReadOnlyList<string> tickers,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, StockFundamentalSnapshot>>(
            new Dictionary<string, StockFundamentalSnapshot>(StringComparer.OrdinalIgnoreCase));

    Task SaveFundamentalsAsync(
        IReadOnlyList<StockFundamentalSnapshot> snapshots,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    Task<IReadOnlySet<string>> GetKnownInsiderEdgeNosAsync(
        string ticker,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    Task<IReadOnlyList<InsiderTransaction>> GetInsiderTransactionsAsync(
        IReadOnlyList<string> tickers,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<InsiderTransaction>>(Array.Empty<InsiderTransaction>());

    Task SaveInsiderTransactionsAsync(
        IReadOnlyList<InsiderTransaction> transactions,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    Task<IReadOnlyList<MacroCalendarEvent>> GetMacroEventsAsync(
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MacroCalendarEvent>>(Array.Empty<MacroCalendarEvent>());

    Task<MacroCalendarEvent> AddMacroEventAsync(
        MacroCalendarEvent calendarEvent,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(calendarEvent);

    Task<MacroEventDeleteResult> DeleteMacroEventAsync(
        int id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(MacroEventDeleteResult.NotFound);

    Task<IReadOnlyList<TickerResearchNote>> GetResearchNotesAsync(
        string? ticker = null,
        DateOnly? asOfDate = null,
        int? limit = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TickerResearchNote>>(Array.Empty<TickerResearchNote>());

    Task<IReadOnlyList<TickerResearchNote>> GetResearchNotesForTickersAsync(
        IReadOnlyList<string> tickers,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TickerResearchNote>>(Array.Empty<TickerResearchNote>());

    Task<TickerResearchNote?> GetResearchNoteByIdAsync(
        int id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<TickerResearchNote?>(null);

    Task<TickerResearchNote> AddResearchNoteAsync(
        TickerResearchNote note,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(note);

    Task<TickerResearchNote?> UpdateResearchNoteAsync(
        TickerResearchNote note,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<TickerResearchNote?>(null);

    Task<bool> DeleteResearchNoteAsync(
        int id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}
