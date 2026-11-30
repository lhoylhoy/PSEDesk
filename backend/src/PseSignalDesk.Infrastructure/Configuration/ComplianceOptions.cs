namespace PseSignalDesk.Infrastructure.Configuration;

/// <summary>
/// Deployment-scope guardrails. The desk consumes Yahoo Finance charts and PSE Edge pages, which
/// are strictly personal, non-commercial research feeds: redistributing that data to other people
/// needs a PSE Market Data Vendor / redistribution agreement that this repository does not have.
/// Because the deployment plan is still undecided, the default posture is
/// <see cref="PersonalLocalMode"/> with loopback-only access, so scraped market data can never be
/// served over a LAN or a public IP by accident.
/// </summary>
public sealed class ComplianceOptions
{
    public const string SectionName = "Compliance";

    /// <summary>Single-operator, loopback-only desk running on the operator's own machine.</summary>
    public const string PersonalLocalMode = "PersonalLocal";

    /// <summary>
    /// Multi-user hosting. Selecting it is an assertion that the operator holds a PSE market-data
    /// licence (and any SEC registration the activity needs); it is never inferred.
    /// </summary>
    public const string LicensedCommercialMode = "LicensedCommercial";

    /// <summary>Header a licensed deployment (or a keyed local one) must present on writes.</summary>
    public const string OperatorKeyHeaderName = "X-PseDesk-Key";

    /// <summary>
    /// <c>PersonalLocal</c> (default) or <c>LicensedCommercial</c>. Case-insensitive; anything
    /// unrecognised is treated as personal, because the safe default must not be a typo away
    /// from an unlicensed public deployment.
    /// </summary>
    public string DeploymentMode { get; set; } = PersonalLocalMode;

    /// <summary>
    /// When true (default in personal mode) every non-loopback request is refused with
    /// <c>403</c>, so the API cannot redistribute Yahoo Finance or PSE Edge content over a
    /// network without an explicit decision.
    /// </summary>
    public bool EnforceLoopbackInPersonalMode { get; set; } = true;

    /// <summary>
    /// Optional shared operator key. When set, mutating requests must carry
    /// <see cref="OperatorKeyHeaderName"/>. Blank (the default) keeps the local desk
    /// friction-free; the value is meant to be injected through
    /// <c>PSEDESK_OPERATOR_API_KEY</c>, never committed.
    /// </summary>
    public string OperatorApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Host-header allowlist to use instead of the loopback default, and only in
    /// <see cref="LicensedCommercialMode"/>. A licensed deployment is normally served under a real
    /// host name, but the shipped <c>AllowedHosts</c> is <c>localhost;127.0.0.1;[::1]</c>, so every
    /// request carrying a domain in <c>Host:</c> would answer <c>400</c> and the documented mode
    /// could not be reached. Blank keeps the shipped allowlist. Ignored in personal mode, so a
    /// leftover value here can never widen a personal deployment.
    /// </summary>
    public string AllowedHosts { get; set; } = string.Empty;

    /// <summary>
    /// Hourly ceiling on the endpoints that fan out to Yahoo Finance / PSE Edge and spend model
    /// credit (<c>run-now</c>, <c>backtest</c>, <c>train</c>, <c>train-all</c>). Thirty is generous
    /// for one operator driving four horizons with retries, and it bounds a loop that would
    /// otherwise hammer the exchange and the model provider. Clamped to 1..1000.
    /// </summary>
    public int ExpensiveRequestsPerHour { get; set; } = 30;

    /// <summary>
    /// Hourly ceiling on <c>POST /api/signals/run-all</c>, the whole-session run. One accepted call
    /// can price four horizons, so the request budget is a quarter of
    /// <see cref="ExpensiveRequestsPerHour"/> by default: six calls is 24 rankings an hour at
    /// worst, which keeps the model bill bounded even if a caller forces regeneration each time.
    /// Clamped to 1..1000.
    /// </summary>
    public int SessionRequestsPerHour { get; set; } = 6;

    /// <summary>
    /// Hourly ceiling on <c>GET /api/research/{symbol}</c>. Each lookup fans out to Yahoo Finance
    /// and PSE Edge for one ticker and runs the quant engine, so walking the catalog in a loop
    /// would hammer both feeds even though the hourly run/backtest/train budget stays untouched.
    /// The default is generous for a human reading a handful of names and still finite.
    /// Clamped to 1..10000.
    /// </summary>
    public int ResearchRequestsPerHour { get; set; } = 120;

    /// <summary>
    /// Hourly ceiling on the knowledge-base writes that spend Ollama Cloud credit
    /// (<c>POST /api/knowledge/upload</c>, <c>POST /api/knowledge/reindex</c>). Each accepted upload
    /// embeds its chunks in one batched call, so an unlimited loop is an unlimited model bill.
    /// Clamped to 1..1000.
    /// </summary>
    public int KnowledgeRequestsPerHour { get; set; } = 10;

    /// <summary>
    /// Whether a read (<c>GET</c>/<c>HEAD</c>) must also present <see cref="OperatorKeyHeaderName"/>.
    /// Unset — the default — means "decide by mode": reads are keyed in
    /// <see cref="LicensedCommercialMode"/>, where the alternative is a public read API over scraped
    /// market data, and open in <see cref="PersonalLocalMode"/>, where the loopback refusal is the
    /// boundary and the terminal has no login to present. Set <c>false</c> for a licensed deployment
    /// that terminates its own per-user authentication in front of the API (and understands that its
    /// market data is then served to whoever reaches that proxy); set <c>true</c> to key even a
    /// personal deployment's reads. <c>OPTIONS</c> is never keyed, because a CORS preflight cannot
    /// carry a custom header.
    /// </summary>
    public bool? RequireOperatorKeyOnReads { get; set; }

    /// <summary>
    /// True when <see cref="OperatorApiKey"/> is set. A keyed deployment is the only one that can
    /// enforce the header, so the read rule below is inert without it.
    /// </summary>
    public bool IsKeyed => !string.IsNullOrWhiteSpace(OperatorApiKey);

    /// <summary>The effective read rule: the explicit setting, or the deployment mode's default.</summary>
    public bool KeyedReadsRequired => RequireOperatorKeyOnReads ?? IsLicensedCommercial;

    /// <summary>True when the desk is running as the single-operator local research desk.</summary>
    public bool IsPersonalLocal =>
        !string.Equals(DeploymentMode, LicensedCommercialMode, StringComparison.OrdinalIgnoreCase);

    /// <summary>True only when the operator explicitly declared a licensed deployment.</summary>
    public bool IsLicensedCommercial => !IsPersonalLocal;
}
