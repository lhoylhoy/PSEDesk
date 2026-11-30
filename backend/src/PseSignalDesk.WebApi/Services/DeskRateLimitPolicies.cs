namespace PseSignalDesk.WebApi.Services;

/// <summary>
/// Names of the rate-limit policies this API registers, shared by <c>Program.cs</c> (which defines
/// them) and the controllers (which opt in with <c>[EnableRateLimiting]</c>), so a rename cannot
/// leave an endpoint silently unlimited.
/// </summary>
public static class DeskRateLimitPolicies
{
    /// <summary>
    /// The endpoints that fan out to Yahoo Finance / PSE Edge and spend Ollama Cloud credit: the
    /// live run, the causal replay and the money-manager training jobs. A human drives these a
    /// handful of times a day; a loop drives them thousands of times an hour, which is what the
    /// polite-scraping and no-unbounded-spend promises in <c>THIRD_PARTY_NOTICES.md</c> preclude.
    /// </summary>
    public const string Expensive = "desk-expensive";

    /// <summary>
    /// The whole-session run (<c>POST /api/signals/run-all</c>). One call can spend four rankings,
    /// and the expensive policy counts requests rather than model calls, so this endpoint gets
    /// its own, tighter ceiling: the hourly worst case stays inside the expensive budget's spirit
    /// instead of being four times it.
    /// </summary>
    public const string Session = "desk-session";

    /// <summary>
    /// The single-ticker research lookup. It does not spend model credit, but each call still asks
    /// Yahoo Finance and PSE Edge for a chart, so a catalog walk is exactly the "loop that hammers
    /// the exchange" the polite-scraping posture precludes.
    /// </summary>
    public const string Upstream = "desk-upstream";

    /// <summary>
    /// The knowledge-base writes that call Ollama Cloud embeddings. They are not expensive in
    /// upstream traffic, but every accepted upload is paid model work.
    /// </summary>
    public const string Model = "desk-model";
}
