# Active Context — PSE Signal Desk

**Last updated:** 2026-12-14 (latest: the **veto arm** shipped — the LLM-versus-Quant benchmark now
grades a third book, and every AI change has an instrument to convict it. See the note below. Before
it, a read-only **signal-accuracy audit** of the stored ledger — no code, prompt or row changed.)

**Session note (2026-12-14) — the benchmark now grades a third book: the screen's ranking with the model's refusals removed.**

What changed, and why it is the only AI change made without first proving an edge:

- **`PromptEvalService.EvaluateAsync` builds a veto arm per session.** `EndorsedTickers` reads the model's own
  answer (ticker present with a thesis, drawn from the candidate set) and `BuildQuantBaselineItems` gained an
  optional membership filter, so the veto arm prices **exactly the screen's order restricted to the model's
  endorsements** — quant plans, quant stops, quant verdicts, cap 10, no promotion beyond what the screen would
  have held. The **vetoed cohort** is the screen's own top ten names the model left out, priced and graded on the
  same barrier ladder, so "was the refusal right?" has an answer.
- **`PromptEvalVetoDiagnosticsDto`** carries `VetoedCount`, `VetoedResolvedCount`, `VetoedWinRate`,
  `VetoedMeanRealizedNetR` and `VetoPrecisionPct` (share of resolved refusals that lost money after fees).
  Nothing resolved → **null**, never a zero that would read as a flawless veto.
- **Persistence is provenance-safe.** Migration `20261214092801_AddPromptEvalVetoCohort` adds the veto columns as
  **nullable** (`VetoTotalPicks`/`VetoedCount` are the "measured at all" markers), so a pre-veto row reads
  `VetoSummary = null` — not an empty book. `PromptEvalResultDto` / `PromptEvalHistoryItemDto` gained the two
  optional fields; `PromptEvalSessionDto` gained `VetoPickCount`/`VetoedCount`.
- **Terminal:** `AccuracyBenchmarkPanel` renders a third card beside AI and screen plus one plain sentence from
  `describeVetoOutcome` (refused nothing / not measured / earned its place / cost more than it saved). Simple copy
  explains the third replay; the run note names how many screen picks the model struck off.
- **Verification:** `dotnet test PseSignalDesk.slnx` → **881 passed + 1 skipped**, 0 failed; `npm test` **121/121**;
  `npm run build` (`tsc --noEmit` + Vite) clean; `dotnet ef migrations script` emits valid `ALTER TABLE … ADD …
  NULL` SQL. No golden snapshot moved (the live pipeline is untouched), no new dependency.

**Next:** accumulate graded sessions and run `POST /api/signals/eval-llm` on each book; treat the veto arm as the
decider for whether the model may ever touch membership in `SignalPipelineService` (config-flagged, remove-only).
If the veto arm does not beat the quant book on a stored benchmark, keep the model explanation-only and invest in
structured filing-fact extraction instead.


**Session note (2026-12-12) — the signals were audited against the live ledger; verdict FAILING, zero code changed.**
The question was "are the returned signals actually accurate?" and it was answered read-only from
`pse_signals.db` (copied **with** `-wal`/`-shm`, `PRAGMA integrity_check` → `ok`) into
**`docs/audits/2026-12-12-signal-accuracy-audit.md`**:

- **16 runs, 138 picks, 1,587 funnel rows.** 30 graded (21.7%), **4 wins = 13.3%** (Wilson 95% CI 5.3–29.7%),
  −17.285 R total, mean **−0.576 R**, PF **0.27**. 98 picks (71%) still `OPEN`; 10 `UNFILLED` — 25% of the 40
  resolved attempts never filled.
- **The probability is optimistic and, on this sample, ordered backwards.** Mean printed p 0.281 against a mean
  fee break-even of 0.341 and a mean printed EV of −0.150 R; ECE over three buckets is **14.7 pp** (ceiling 10 pp),
  and realized win rate *falls* as printed p rises (0.20–0.29 → 18.8%; 0.30–0.39 → 9.1%).
- **The endorsed subset is the worst record in the ledger.** `SMALL_SIZE`: 22 picks, 6 graded, **0 wins**,
  −5.19 R (−0.864 R each) — and those six rows are **two names on one session** (AC and AEV, 2026-11-25) against
  **+2.16 R** of expectancy the desk claimed. Split at the desk's own break-even line the record inverts:
  `p ≥ breakEven` 0-for-6, `p < breakEven` **4-for-24** — every win came from a plan printed as negative-EV.
  `TRADE` is 0 of 138 because every one of the 8 sessions is `BEARISH` / 100% cash.
- **Two names drive the sign.** IMI is the whole positive side (+5.42 R, three grades of the same ~PHP 5.47 setup
  republished 11-27/12-01/12-02); AC (−7.19 R, and 7 of its 8 grades carry `OutcomeCause = TRAP_FILED_AFTER_ENTRY`,
  the 2026-10-29/30 tender offer the 12-10 memory now blocks) and LTG (−4.28 R) are 66% of all losses.
- **Coverage bounds every claim.** All 30 graded rows are **unversioned** — nothing graded under `2026-12-r1`/`r2`;
  the stored tape is **8 sessions**, so MONTH (42 bars) and YEAR (126) can only be graded by an early barrier hit
  and the five `EXPIRED_*` rows are all DAY (the only horizon whose window fits).
- **The screen is still the one relative positive — with one exception.** Picks −0.54 R vs `CANDIDATE_NOT_PICKED`
  −1.00 R vs `EXCLUDED_LIQUIDITY` −0.90 R, and the net-R:R gate avoided five full losses — but `EXCLUDED_RANK_CAP`
  (names ranked outside the ten) came in at −0.46 R over 14 grades, i.e. **better than the picks**, so the model's
  ordering adds nothing this tape can detect. `EXCLUDED_HARD_TRAP` (12 rows) and
  `EXCLUDED_STOP_OUT_COOLDOWN` (5) still have 0 graded.
- **Recommendations, in order:** don't size the endorsed tier (0.1–0.25% risk / ≤2 names if you must); fix the
  **tape** (persist the forward bars so long windows can complete and a truncated expiry is distinguishable) before
  any geometry work; shrink the *published* p and print its effective-sample CI; stop leading with a buy band on a
  plan the desk grades negative-EV (24 of 30 graded rows); add no new `EvaluateSetup` tilts; re-audit at ≥30
  current-rule endorsed grades.
- **Next:** the binding constraint is tape length and rule-version coverage, not selection. Event-window
  suppression and structure-first plans stay queued behind the tape fix.

**Session note (2026-12-12) — Scan: the owner presses a button, the desk prices a book.** The owner's expectation
was "I press a button to trigger a market scan and it presents the latest trade signals", and the Flutter client
was read-only by construction. Shipped: `DeskApi.runNow`
(`POST /api/signals/run-now?horizon=…&force=true`, its own 12-minute `scanTimeout`), `DeskController.scan()`
(scan state, then a re-read of the stored envelope so no number is re-derived), and a home-page **Scan**
`FloatingActionButton` behind an `AlertDialog` that names the horizon, says it is a paid model call and warns that
the stored book for today is replaced. While it runs the banner shows elapsed wall clock (no invented stages); a
failure keeps the last good book and shows the desk's own reason with Try again / Dismiss; a finished scan clears
the other horizons' caches, returns to the newest session, and shows a one-line outcome built from server counts.
`force=true` is what makes the press an actual scan — without it the server would answer `reused: true`. Verified:
`flutter analyze` clean, `flutter test` **134 passed** (+7: +4 API incl. a 409 case, +2 controller, +1 widget),
`flutter build web --release` → `build/web`.

**Session note (2026-12-12) — provenance check, no code change.** The owner asked whether the desk's trade
signals are live or hardcoded. Verified by reading the code, not from memory: the universe is read from PSE
Edge's company directory every session (`PseMarketDataProvider.ResolveUniverseAsync`), candles come from PSE
Edge `common/DisclosureCht.ax` (`PseEdgeHistorySource.DownloadChartAsync`) plus Yahoo v8 for FX/macro dials,
disclosures from PSE Edge pages, the ranking from Ollama Cloud, and a dead feed throws
`MarketDataUnavailableException` (`503`) instead of substituting data (`FetchStocksAsync` requires a minimum
live bar count). The only compiled inputs are **exchange rules and metadata**: the 64-row
`PseTickerCatalog` (metadata only — and the logged rollback universe behind
`MarketData:EnablePseEdgeUniverse=false`), the board-lot/tick/static-band tables, the fee schedule and the
hand-maintained holiday table. The terminal reuses a stored book per `(date, horizon)` unless `force`, so a
second Run press shows the same live-priced book — caching, not hardcoded data. Also worth stating plainly:
the signals are end-of-day (15:35 PHT scheduler over daily OHLCV), not intraday streaming, and the blotter is
paper-only with no broker routing.

**Follow-up (same session) — opening the app does not scan.** Verified: `App.tsx` fetches
`signalsApi.latest` / `byDate` on mount (a `GET`, `SignalsController.GetLatest` only reads stored runs) and the
Flutter `DeskController.load()` does the same; neither scans on open. A scan happens only on an explicit press
(web Run / Run All, mobile **Scan**) or from the 15:35 PHT `DailySignalSchedulerService`, which runs whether or not
any client is open. With no stored book the terminal shows the "Market data loaded, no signal run yet" panel
with a Run button instead of scanning automatically.

**Flutter client specifically (same session).** At the time of the Q&A `mobile/` could not scan at all: `DeskApi`
only issued `_client.get`. That is no longer true — `runNow` is the one `POST`, reachable only through the
confirmation dialog. `DeskApp` still builds either `LegalGatePage` or `DeskHomePage` (`app.dart:32`), so the home
page (and its `initState → DeskController.load()`) does not exist until the terms are accepted — the phone issues
**zero** network calls before acceptance, unlike the web terminal whose gate is an overlay. After acceptance it
reads `GET /api/signals/latest?horizon=WEEK` (default horizon is WEEK), fetches report screens on open, and scans
only when the reader confirms. Pull-to-refresh and retries remain `GET`s.

**What "mirror" meant, and what was actually done.** The client shipped as five `GET`s and three screens; the
terminal has **30 endpoints and ~35 components**. Rather than guess, the gap was measured, stated, and the
owner chose stage one: *native parity of the read surfaces, paid actions and uploads excluded for now*. Eleven
endpoints and 5,882 lines of Dart later, `mobile/` is **16 reads across 14 screens plus one confirmed `POST`**
(`run-now`) — still no `PUT` or `DELETE`.

**The seam that keeps it maintainable.** `ui/reports/report_widgets.dart` owns `ReportPage<T>`: load on open,
`FailurePanel` + retry on a failed first load, `RefreshIndicator` for a re-read, a "this screen only reads"
footer, an `embedded` mode for the ticker-history screen that already owns a scaffold, and the shared
`ReportSection` / `MetricWrap` / `BarRow` / `KeyValueRow` / `HorizonStrip` / `statusTone` vocabulary. Each
report is then a list of widgets over one typed payload, so loading, offline copy and retry exist **once**.

**Verified, not assumed.** Every new contract was read off the running desk before the Dart was written
(`scorecard` 18 keys incl. `reliability` / `outcomeCauses` / `pricingRuleVersion`; `accuracy.horizons[]` with
five gates, `FAILING` overall and `UNMEASURABLE` market call; four `PRIOR_FALLBACK` model cards; an untouched
`portfolio`; nine macro events) and then **captured into `test/fixtures/` and rendered at 390 × 844** by
`reports_fixtures_test.dart`, so the real shapes are exercised offline. That fixture pass immediately found and
fixed a real defect: the ticker-history header `Row` overflowed by 43 px on a phone (a `Spacer` plus an
untamed date `Text`), and the screener's rank/tag pills could not shrink. `flutter analyze` → *No issues found*;
`flutter test` → **127 passed** at the time (now **134**: the scan added +4 API, +2 controller, +1 widget; the
earlier jump was +15 API, +17 model, +5 page, +10 fixture, +1 formatter).

**Deliberately still missing, and why (a decision, not an oversight).** `run-all` / `train` / `train-all` /
`eval-llm` spend model calls, so each needs the cost-bearing confirmation that **Scan** now uses for `run-now`;
trade writes and note CRUD are operator actions; DQR import and knowledge upload need a file picker, which would
be the app's **first plugin** and reinstate CocoaPods. And the loopback gate is the real blocker for a phone: with
`Compliance:DeploymentMode = PersonalLocal` the desk answers `403` to any non-loopback caller, so a literal
mirror on a handset is the **PWA the API already serves**, not new code.

**Still outstanding from the previous pass:** the `StockFundamentalSnapshots` UNIQUE collision is unproven; the
desktop research screen has never been clicked live; no iOS/Android pass; and the desk stays current only if
the API is running at 15:35 PHT, else `POST /api/signals/run-all` by hand.

**The previous pass, for context:** the desk was aged forward live, and doing it found a crash that only a live
run could reach. `AttributeFilings` took its winning disclosure match with
`Max(entry => entry.Match)` over a value record that is not `IComparable`, so any headline naming two of the
283 listed names threw and the run stored nothing).

The first `POST /api/signals/run-all` of the day answered **500** with
`System.ArgumentException: At least one object must implement IComparable` deep in
`PseMarketDataProvider.AttributeFilings`. `CompanyMatch(int Tier, int Length)` is a record struct; `Max` over it
throws on the first comparison, i.e. the moment a headline matches two names — the ordinary case over a
283-name directory, which makes this a regression from widening attribution off the curated catalog. **Fixed**
by taking the winner one axis at a time (highest tier, then the longest phrase inside that tier), which is what
the method's remarks already claimed. `AttributeFilings`/`RawFiling` are now `internal` so
`DisclosureAttributionTests` (5 facts) pins it offline: longest phrase beats the parent, phrase beats bare
ticker token, an exact tie is kept by both, an unmatched headline goes to nobody, one bad filing does not stop
the next. `dotnet test` → **877 passed, 1 skipped (878)**.

**The second run succeeded**: four books at **2026-12-10** — `DAY` 2 names, `WEEK` 10, `MONTH` 9 (one
`SMALL_SIZE`), `YEAR` 10 (one `SMALL_SIZE`), all 100 % cash and `BEARISH`, `reused: false`. The desk had been
sitting on `2026-12-07` (and 27 Nov for MONTH/YEAR) because the 15:35 PHT scheduler never back-fills a missed
fire and the API had not been up at fire time. The pipeline re-dated the request from the 11th to the 10th
because the 11th session's tape is not yet published.

**Open, and deliberately not guessed at:** the first run also logged a non-fatal
`UNIQUE constraint failed: StockFundamentalSnapshots.Ticker, AsOfDate` (caught by the pipeline's fundamentals
`try`, so the book is unaffected but that session's fundamentals are not refreshed). It did not recur on the
second run, so the cause is unproven — recorded in `progress.md` under known issues.

**Still outstanding:** the client's research screen has never been clicked live (Flutter desktop exposes no AX
tree, so automation is coordinate-only and the legal gate is left for a human to accept), and no iOS/Android
pass has happened.

**Earlier this day (twenty-fifth):** the client first ran on macOS and read the live desk.

The desktop target is the fastest way to see the desk's own words: `DEVELOPER_DIR=/Applications/Xcode.app/
Contents/Developer flutter build macos --debug`, then open
`build/macos/Build/Products/Debug/psedesk_app.app`. Two environment facts were required and are recorded in
`techContext.md`: `xcode-select` points at the Command Line Tools on this machine (so plain
`flutter build macos` claims Xcode is not installed), and the macOS Runner is **sandboxed** — the template
grants `network.server` only, so `com.apple.security.network.client` had to be added to both entitlements
files or the app can only ever render *offline*.

That first live read showed the stored WEEK book as stored — RED LIGHT, ~100 % cash, 10 names, 0 full / 0 half /
10 watch-only, Mon 07 Dec 2026, PNB 37 % / ABG 38 % / IMI 29 % chance, each with the reason the desk sized it at
zero — and one click on *Long-Term (1+ Yr)* fetched the 2026-11-27 book, which is the lazy horizon load working
against a live desk rather than a fixture. `lsof` confirmed `127.0.0.1:54650->127.0.0.1:5236 (ESTABLISHED)`;
`curl` confirmed the catalog holds 283 names and `positionAdvice` appears only when `averageCost`/`shares` are
sent.

**Earlier pass (twenty-fourth):** 2026-12-11 — the desk gets a phone.

`mobile/` is a new project, `psedesk_app`, that renders the same stored book the terminal reads — market call,
ranked names, yesterday's exits, the desk's own record, per-name detail, and on-demand research — without
re-deriving a single number. It is a **second read surface**, not a second implementation of the desk.

- **Read-only by construction.** `DeskApi` exposes five `GET`s (`latest`, `by-date`, `catalog`, `research`,
  `ping`); pull-to-refresh is a `GET`; there is no code path to a paid `run-now`. The legal gate and the
  research footer both state that the app never places, routes or cancels an order.
- **Every figure is server-owned.** `core/formatters.dart` prints what arrives, with `—` for unreported and
  never `0`; there is no pricing, sizing, probability or trail logic in the app.
- **Loopback-first, on purpose.** The default origin is `http://127.0.0.1:5236` because the API ships
  `Compliance:DeploymentMode = PersonalLocal` and `403`s a non-loopback caller; the settings sheet explains
  that posture rather than hiding it, and `--dart-define=PSEDESK_API_BASE_URL` overrides it.
- **A refresh failure never blanks the screen.** `DeskController` keeps the last good `LoadedBook` and shows
  the failure above it; only a first-load failure becomes `FailedBook`.
- **Copy follows the terminal's Simple view** — traffic lights, "Qualifies (Full) / (Half) / Watch Only", an
  action sentence, and one "Why this call" drawer instead of a table; deltas carry ▲ / ▼ so colour is never
  the only channel.

**Three product bugs were found by the tests and fixed, not papered over:** a `malformed` payload used to fall
through to the generic "the desk answered with an error" title (and now reads *Unexpected answer* with an
"update the app" remedy); a `429` dropped its `Retry-After` hint whenever the server also sent a detail line;
and the research page spun forever when the exchange directory legitimately returned an empty list. A fourth,
`ListTile` inside `SectionCard` asserting about an invisible ink splash, is fixed with a transparent `Material`.

**Verification:** `flutter analyze` clean; `flutter test` **83 passed** (`formatters` 15, `plain_advice` 15,
`models` 17, `desk_api` 17, `desk_controller` 8, `widget_test` 7, `research_page` 4) with no network access —
`DeskApi` takes an injected `http.Client`, so `MockClient` returns stored payloads; `flutter build web
--release` succeeded (`build/web`). The API was **not** running during this pass (`/health` → connection
refused), so nothing was smoke-tested live; that is the one gap.

**Next:** a phone pass on iOS/Android to confirm the loopback caveat reads clearly at real widths (Android
also needs cleartext-HTTP allowed for `http://127.0.0.1`), one manual click through the research screen on the
desktop build, and — if acceptance persistence is ever wanted — a deliberate decision to add one platform store
(today acceptance is session-only, which is why the dependency list has no plugins).

**Earlier pass (twenty-third):** 2026-12-10 — **the screen grows a memory: a hard trap no longer ages out of a book's news window, and a name this book just stopped out on waits out its own entry window**.

The signal-accuracy audit of the live ledger (`audit-2026-12-01-signal-reliability.md`, re-read against `pse_signals.db` on 2026-12-10: 12 runs, 107 picks, 30 graded, 4 wins = 13.3%, mean −0.58 R) named one defect that no prompt or scoring tilt could fix, and this pass closes it. Two deterministic, server-owned gates now run in front of the ranking:

1. **A hard trap is stateful; the news around it is not.** `PrepareBookAsync` re-scopes each name's disclosures to the book's own window (DAY 7 / WEEK 21 / MONTH 60 / YEAR 120 days) — right for the narrative, wrong for a `Tender Offer Report`, a rights offering or a halt, which stay live for months. `QuantitativeFilterService.BuildHardTrapMemory(metrics)` now reads the **unscoped** session metrics over `HardTrapMemoryDays = MaxRollingDisclosureLookbackDays` (120) and keeps only `PseDisclosureClassifier.IsHardDisqualifier` flags; `Screen(..., hardTrapMemory:)` merges them into each name's flags before the hard-trap check, so a trap the book can no longer see still disqualifies the name. Soft flags (`EX_DIVIDEND_DROP` and friends) stay on the book's own window. **The live defect this fixes:** AC was bought eight times (WEEK ×5, MONTH, YEAR, DAY) and every one of those plans graded a loss (−0.90 R average), while a `Tender Offer Report` from 2026-10-29 and its `[Amend-1]` from 2026-10-30 sat in its stored `RecentDisclosuresJson` on *every* one of those sessions — the WEEK book's 21-day window had rolled past them on 2026-11-13, and the only trap flag the funnel ever recorded was `EX_DIVIDEND_DROP`. With the memory, all eight picks are refused at the screen as `EXCLUDED_HARD_TRAP`.
2. **A stop-out is a fact about the setup, not a neutral observation about tomorrow.** `SignalOutcomeService.BuildStopOutCooldownAsync(horizon, runDate, sessions)` returns `ticker → stop-out session` for graded `LOSS_STOP` picks of **this** book inside the window; `Screen(..., stopOutCooldown:)` refuses them as the new `EXCLUDED_STOP_OUT_COOLDOWN`, with the date and the wait in `Reason` so the refusal is auditable. `PrepareBookAsync` passes `profile.MaxEntryWaitBars` (DAY 1 / WEEK 3 / MONTH 5 / YEAR 10) — the wait is exactly the patience the plan itself asks for — and a failed ledger read is logged and swallowed, so grading can never cost a live run. Cooldowns are per book, like hysteresis: a WEEK stop-out has no say over a YEAR entry.

Both inputs are **optional parameters** on `Screen`, so `SelectCandidates`/`Screen` parity is untouched and no golden snapshot moved. `EXCLUDED_STOP_OUT_COOLDOWN` (27 chars, `Disposition` column is 32) joins the `Excluded` cohort in `BuildFunnelAuditAsync`, gets its own plain-words label/explanation in `frontend/src/lib/plainAdvice.ts`, and `PricingRules.CurrentVersion` moved to **`2026-12-r2`** because a pick taken before these two gates says nothing about the desk that prices today's book. No migration, no dependency added.

**Verification:** `dotnet build` 0 warnings / 0 errors; backend **872 passed + 1 skipped (873)** (+10: 4 filter/gate cases including the aged-out tender offer, 3 cooldown-ledger cases, 2 end-to-end pipeline cases, and `PricingRulesTests` now derives "current" from the constant instead of a literal); frontend **120/120** with `npm run build` (tsc + vite) clean. Evidence read **read-only** from `pse_signals.db` (no writes): `SignalItems`/`SignalFunnelEntries` for AC across 2026-11-25 → 2026-12-07 plus `StockDailyMetrics.RecentDisclosuresJson` on each run date; `PRAGMA integrity_check` not needed (no migration).

**Next:** P0's third piece — event-window suppression (3 sessions before an AGM or ex-dividend date, both already stored) — then P1: structure-first plans from the unused support/resistance/52-week-high columns, a fee-relative minimum stop instead of the ATR-only floor, and an exit-ladder A/B. Do **not** add more `EvaluateSetup` tilts or prompt tweaks before those; the audit already showed selection is not the constraint (PICKED −0.54 R vs CANDIDATE_NOT_PICKED −1.00 R).

**Earlier pass (twenty-second):** 2026-12-09 — **the desk installs as an app: the API now serves the terminal, and the terminal is a PWA**.

Asking for "an installable app" had one honest answer in this codebase: not a desktop wrapper (no Electron/Tauri, no new dependency, no second build target), but the browser's own install path — a manifest, an app-shell service worker and a single origin. Three pieces landed:

1. **One origin, one process.** `Startup/TerminalAssets.cs` resolves a built terminal (`index.html`) from the web root, `AppContext.BaseDirectory/wwwroot`, then `<ContentRoot>/wwwroot`; `WebApplicationExtensions` serves it with `UseDefaultFiles` + `UseStaticFiles` (`.webmanifest` mapped to `application/manifest+json`, `/assets/*` immutable, everything else `no-cache`) and a `MapFallback` that answers every other GET/HEAD with the shell — while `/api`, `/health`, `/openapi` and any dotted last segment stay `404` `ProblemDetails` and a non-GET is `405`. `npm run package` (`frontend/scripts/package-app.mjs`) builds the bundle, runs `dotnet publish -c Release` and stages `frontend/dist` into `<publish>/wwwroot`; the folder at `artifacts/psedesk` is the whole app.
2. **A manifest and an app-shell worker.** `public/manifest.webmanifest` (192/512 + maskable icons generated by `npm run icons` from the same `deskMarkGeometry`), `public/sw.js` (network-first navigations with the cached shell as the offline answer, stale-while-revalidate assets, versioned cache) — and the one invariant that matters: it **never** caches `/api`, `/health` or `/openapi`, because a cached quote would be a fabricated price. Registration is production-only (`lib/installApp.ts` → `shouldRegisterServiceWorker`: built bundle + secure context + support), so a dev server is never cached.
3. **An install affordance that cannot lie.** `TerminalHeader.useInstallOffer` parks `beforeinstallprompt` (with `preventDefault`) and offers *Install app* from the *More* menu and the phone's *Desk controls* sheet; `appinstalled` and `display-mode: standalone` retire it; iOS gets Safari's Share → Add to Home Screen sentence instead of a button that cannot work (`isIosDevice` covers the touch-capable `MacIntel` iPadOS agent).

Two supporting changes: the pre-paint theme script moved from `index.html` into `public/boot-theme.js` (still a classic blocking script in `<head>`, so the palette lands before the first frame) because the served shell now runs under `script-src 'self'` — `SecurityHeadersMiddleware` picks `DocumentContentSecurityPolicy` for a `text/html` response and keeps `default-src 'none'` for JSON; and `signalsApi.ts` now defaults a **build** to its own origin (dev keeps `http://localhost:5236`), so the packaged app follows whatever port it is served on and `connect-src 'self'` is the whole grant.

**Verification:** `dotnet build` 0 warnings / 0 errors; backend **862 passed + 1 skipped (863)**, frontend **120/120** (+4 `installApp` cases) with `tsc --noEmit` clean; `npm run package` produced `artifacts/psedesk`; the packaged binary was booted against a throwaway SQLite file on `127.0.0.1:5399` and answered `/` (200 `text/html`, `no-cache`, document CSP), `/manifest.webmanifest` (200 `application/manifest+json`, `no-cache`), `/sw.js` and `/boot-theme.js` (200 `text/javascript`, `no-cache`), `/icons/icon-512.png`, `/assets/index-*.js` (200, `immutable`), `/health` (200 JSON with `default-src 'none'`), `/api/nope` (404 `application/problem+json`), `/api/signals/latest` (200 JSON from the fresh book), a deep link (200 shell, `no-cache`), a missing asset (404) and `POST` to a deep link (405 `ProblemDetails`). No golden moved, no migration, no dependency added.

**Next:** a real browser/device pass on the packaged app (Simple and Pro, then install and relaunch offline) is still the only way to verify the service worker and the install prompt — there is no DOM harness. `SHELL_CACHE` must be bumped by hand whenever `APP_SHELL` changes. When a packaged smoke run looks silent, check `lsof -nP -iTCP:5399 -sTCP:LISTEN` first: the earlier "nothing readable" on that port was a leftover packaged process still holding it, so the fresh launch never bound.

**Earlier pass (twenty-first):** 2026-12-08 — **Step 1 of the desk redesign: pricing-rule versions, independent-bet sample gates and a grading feed that works while the PSEi history is dark; one migration, zero golden moves**.

The ledger could not be graded as one population and two of its measurements were quietly false. Three changes landed:

1. **A pick now says which rules priced it.** `Domain/Services/PricingRules` publishes `CurrentVersion = "2026-12-r1"` (a rule-set identifier, never a date — two desks on the same code must agree) and `Unversioned = ""`. `SignalRun.PricingRuleVersion` is stamped once in `SignalPipelineService.BuildRun` and copied onto every `SignalItem`; `BuildScorecardAsync` restricts the **endorsed record** to `PricingRules.IsCurrent(...)` rows and publishes `LegacyPricingPickCount` (counted, never dropped — the all-picks headline still grades the whole ledger). Migration `AddPricingRuleVersionAndIndexReturn` defaults every pre-existing row to `''`, so today's ledger reads: DAY 10, WEEK 47, MONTH 20, YEAR 20 legacy picks and **zero** current-rule endorsed picks — honest, where before it averaged two rule sets into one number.
2. **The sample gate counts bets, not rows.** `IndependentBetCount` (`Application/Outcomes/IndependentBetCount.cs`) counts distinct `ticker + run date` pairs; `ActionableRecordDto` gained `DistinctTickerSessions` / `DistinctResolvedTickerSessions`. Both `SAMPLE_SIZE` gates now read the ticker-session figure, and the cross-horizon gate reads the **union** of the four books rather than the sum — one session's tape republished into DAY/WEEK/MONTH/YEAR is one bet in four places. A distinct-*ticker* count was still too generous: the same company on two sessions is two correlated decisions.
3. **Market-direction grading no longer depends on a level Yahoo stopped publishing.** `DailyMarketSnapshot.IndexReturn1dPct` stores the benchmark's own session return (`ComputeSessionReturnPct` in `PseMarketDataProvider.IndexAndRegime`, read from the index bars or the proxy, whichever produced the trend) and `BuildMarketDirection` compounds it across the forward window, keeping the PSEi level ratio only as a fallback for older tapes. `MarketDirectionAccuracyDto` gained `MeasurementStatus` (`MEASURED` / `UNMEASURABLE`), `MeasurementNote` and `SessionsWithBenchmarkReturn`: the live desk now answers `UNMEASURABLE — 6 snapshot(s) stored but only 0 carry a benchmark return; grading needs 11 consecutive reported sessions. The calls are unmeasured, not wrong.` instead of `0.0%` over `0` calls.

**Verification:** `dotnet build` 0 warnings / 0 errors; **838 backend tests green + 1 skipped (839)**, frontend **116/116** with `tsc --noEmit` and `npm run build` clean; migration applied to the working DB with a backup at `/tmp/pse_signals.db.bak-20261208185748`, `PRAGMA integrity_check` → `ok`, 97 items + 11 runs now unversioned and 6 snapshots with a null return (legacy semantics, as intended). Live smoke test on the real ledger: `GET /api/signals/scorecard?horizon=WEEK` → `pricingRuleVersion 2026-12-r1`, `legacyPricingPickCount 47`, `actionableRecord null`; `GET /api/signals/accuracy` → market direction `UNMEASURABLE` with the note above, overall `SAMPLE_SIZE` `PENDING` at "0 independent bet(s)", every book's `SAMPLE_SIZE` naming its legacy count. No golden snapshot moved.

**Next (still Step 1 → Step 2):** Step 2 is the backtest experiment (uncapped trailing exits vs the 2:1 ATR boxes, pullback vs breakout entries, top-K conditioned `MoneyManagerTrainingService.BuildTrials`); Step 3 is calibration + the LLM quant-rank/veto, verified through `POST /api/signals/eval-llm`. Both now run against a ledger that can tell which rules produced a row.

**Earlier pass (twentieth):** 2026-12-05 — **the signal-accuracy report was audited against the live ledger and the two read-time defects that made it under-count were fixed; zero migrations, zero golden moves**.

The desk's returned signals were audited end-to-end against `pse_signals.db` (11 runs, 97 picks, 716 funnel rows, 4 trained models, 6 stored sessions) and the verdict read **FAILING**: 22 of 97 picks graded, 2 wins (12.5%, Wilson CI 3.5–36%), mean −0.65 R, PF 0.26; the endorsed record 0-for-4 across 2 names at −1.00 R/pick; printed `p = 0.288` against a realized 0.125. Five defects were identified. Three changes landed, aimed at the two that corrupt the *measurement* — as opposed to the sample:

1. **Every book is graded on every run, not only the one being priced.** `PrepareBookAsync` called `ResolveOpenSignalsAsync(horizon, …)`, so a desk that runs only its WEEK book never graded its DAY/MONTH/YEAR picks: those books had been frozen since 2026-11-27 while the stored tape had already resolved them (a DAY pick holding ≈ +1.5 R still read `OPEN`). The pass now runs once per session tape with `horizon: null` (`GradeOpenOutcomesAsync`), guarded by `SessionTape.OutcomesGraded` so `run-all`'s four books still grade the ledger once, and still logged-and-swallowed so grading can never cost a live run.
2. **The endorsed record now says how many companies it actually represents.** `ActionableRecordDto` gained `DistinctTickers`, `DistinctResolvedTickers` and `ExpectedCalibrationErrorPct` (all defaulted, so an older payload still maps); `BuildScorecardAsync` fills them from the endorsed slice; the `SAMPLE_SIZE` gate detail now says "3 endorsed pick(s) graded across 2 distinct name(s) — correlated rows, not independent bets"; and `AccuracyBenchmarkPanel` prints `· N names` beside the endorsed `resolved / picks` cell whenever rows outnumber names.
3. **The calibration gate grades the endorsed odds, not the whole book.** `CALIBRATION_HONEST` paired an *endorsed* Brier with the *book* ECE — the asymmetry that let 2026-12-05 read ECE 16.3 pp against a 10 pp ceiling while the endorsed sets were 18.9–35.4 pp off. Both legs now come from the same endorsed subset (`BuildCalibrationGate`, `BuildOverallCalibrationGate`), with the whole-book figure quoted beside them for context.

**Verification:** backend **822 passed + 1 skipped (823)** (+5 tests: all-horizon grading, distinct-name accounting, endorsed-only calibration error, the endorsed-ECE gate, the distinct-name gate detail); frontend **115/115** with `npm run build` (tsc + vite) clean; a boot smoke test on a **copy** of the ledger answered `GET /api/signals/accuracy` (verdict still `FAILING`; DAY/WEEK/YEAR endorsed ECE 28.9 / 35.4 / 18.9 pp) and `GET /api/signals/scorecard?horizon=DAY` (endorsed 1 of 3 resolved, 1 distinct name) with the new fields; the working DB was left untouched (22 graded / 97 picks / 716 funnel rows identical before and after).

**Earlier pass (nineteenth):** 2026-12-05 — **AI ↔ App Logic signal-accuracy handoff tightened across Phases 1–3, zero migrations, zero golden moves**. Closed the six concrete handoff gaps between Ollama Cloud LLM ranking/extraction and deterministic app logic:
1. **Eval benchmark parity & context-aware validation retry:** `PromptEvalService` now populates `ServerWinProbability`, `ServerExpectedValueR`, and `ServerEdgeVerdict` on eval candidates, applies `PseBoardLotService.ApplyAtrStopFloor` in `BuildLlmItems`, and applies stable `VerdictTier` sorting (`TRADE → SMALL_SIZE → WATCH_ONLY`) to both LLM and Quant cohorts so `PromptEvalRuns` tests the true hybrid pipeline. `SignalJsonParser.ValidateAgainstRequest` checks candidate membership and post-ATR-floor net R:R so `OllamaSignalEngine` triggers its single corrective retry before `BuildRun` discards invalid picks.
2. **Bear-tape cash gate, EV noise floor & conviction-tilt guard:** `HorizonProfile` defines `SmallSizeMinimumExpectedValueR` (`0.08/0.06/0.08/0.10`) and `SmallSizeProbabilityBuffer` (`0.015`). `ProbabilisticEdgeService.EvaluateSetup` adds `VerdictReason`, enforces `BEARISH` + `<20%` 50D breadth → `WATCH_ONLY`, enforces the noise floor, and prevents LLM `convictionTilt` from promoting a pre-conviction `WATCH_ONLY` setup into `SMALL_SIZE`. `SignalRunMapper` derives `VerdictReason` on `SignalItemDto` (no migration), and `AdviceCardList` surfaces a **Watchlist Posture — Cash Preservation** banner when `recommendedCashPct >= 95` plus plain-English downgrade reasons via `describeWatchOnlyReason`.
3. **Signal fusion & funnel-aware feedback:** `OllamaPromptBuilder.BuildFastExtractionPrompt` now sorts by `HorizonScore ?? QuantPreScore` (prioritizing disclosures/traps/excerpts) across up to 25 names, and `OllamaSignalEngine.EnrichSessionWithFastExtractionAsync` unions candidates across all session books. `BookSizingSnapshot.DescribeConstraintForPrompt` emits per-candidate `PortfolioConstraintNote` hints when open/sector/group/correlation caps are active. `SignalOutcomeService` computes funnel-inclusive `RankingQuality.FunnelQuantTop3*` (isolated from scorecard KPIs/Brier/`ActionableRecord`) and populates `DeskMemorySummary.FunnelFeedback` (`FUNNEL_FEEDBACK:` line in the prompt) when graded skipped candidates exist.
**Verification (nineteenth):** `dotnet build` 0 warnings / 0 errors; backend **817 passed + 1 skipped (818)** (+10 tests); frontend **115/115** (+5 tests) with `tsc --noEmit` and `npm run build` clean; `PRAGMA integrity_check` `ok`; zero goldens moved.

**Earlier pass (eighteenth):** 2026-12-04 — **the repository is now organised by feature, with no
behaviour change**). Six behaviour-preserving phases landed: (1) root/build hygiene — `backend/Library`
is untracked and `**/Library/` ignored, the two audits moved to `docs/audits/` and the roadmap to
`docs/plans/`, a root `.editorconfig` exists, and `backend/Directory.Build.props` (shared TFM/Nullable/
ImplicitUsings + `RestorePackagesWithLockFile`) plus `backend/Directory.Packages.props` (Central Package
Management) let all five `.csproj` files drop their `<Version>` and shared properties; (2) Application is
eight vertical slices (`AI`, `Knowledge`, `MarketData`, `Signals`, `Outcomes`, `Analytics`, `Portfolio`,
`Research`) with folder-aligned namespaces, 68 files moved and the legacy `Interfaces/Models/Services`
buckets deleted; (3) Infrastructure's seven PSE Edge adapters live in `MarketData/PseEdge/` and the
3,047-line `PseMarketDataProvider` is five partials; (4) `Program.cs` went from 465 lines to a 13-line
composition root over `Startup/{ServiceCollectionExtensions,WebApplicationExtensions,DatabaseConnection}`,
the 1,180-line `SignalsController` split into `SignalsController` / `ScorecardController` /
`TrainingController` / `MacroCalendarController` (all still `[Route("api/signals")]`) plus
`SignalControllerHelpers`, and the tests mirror `Application/<Feature>/` with each golden JSON beside the
test that asserts it; (5) the frontend components grouped into `shell/`, `signals/`, `scorecard/`,
`portfolio/`, `research/`, `knowledge/` and `ui/`. **Zero API, DTO, migration, schema or test-math
changes:** build 0 warnings / 0 errors, backend **807 passed + 1 skipped (808)**, frontend **110/110**
with `tsc --noEmit` and `npm run build` clean, and a live boot smoke test on a throwaway SQLite file
answered `/health`, `/api/signals/dates`, `macro-calendar`, `scorecard` and `model` with `200`. No
dependency was added and no golden moved.)

## Session note (2026-12-05, twentieth pass) — the accuracy report was audited, and the two defects that made it under-count were fixed

The question was narrow: *are the signals the desk returns actually accurate?* It was answered from the stored
ledger only — `pse_signals.db`, read-only: 11 runs, 97 picks over 20 tickers, 716 funnel rows, 4 trained models
(one per book), 6 market snapshots — and the answer is **FAILING**, for the reasons the readiness report itself
already implies: 22 graded picks, 2 wins, mean −0.65 R, PF 0.26; the endorsed record 0-for-4 across 2 names at
−1.00 R/pick; mean printed `p = 0.288` against a realized 0.125; `LLM_BEATS_QUANT` fails on the live ledger
(LLM 13.3% / −0.611 R versus quant 25.0% / −0.414 R, Spearman ρ 0.9405); all four learned models are
`IsActive = 0` with held-out expectancies of −0.247 / −0.063 / −0.143 / −0.046 R.

Five defects were found. Two of them corrupt the *measurement* rather than the sample, and both are fixed:

- **Horizon-scoped grading froze three of the four books.** The pre-run pass graded only the horizon being
  priced, so once runs shifted to WEEK-only the DAY/MONTH/YEAR rows stopped resolving even though the stored
  bars had settled them. `GradeOpenOutcomesAsync` now grades every book once per session tape
  (`ResolveOpenSignalsAsync(horizon: null)`, `SessionTape.OutcomesGraded` guard); the per-horizon overload is
  untouched for the tests and for any single-book caller.
- **The gate pair measured two different populations.** Brier came from the endorsed subset, ECE from the whole
  book — and the whole book contains the `WATCH_ONLY` rows the desk told the reader to skip. On this ledger that
  printed 16.3 pp against a 10 pp ceiling while the endorsed sets were 18.9–35.4 pp off. Both legs now read
  `ActionableRecordDto.ExpectedCalibrationErrorPct`; `HorizonAccuracyRowDto.ExpectedCalibrationErrorPct` stays the
  book figure and is quoted beside the gate rather than silently substituting for it.

Alongside them, the endorsed record stopped hiding its own correlation: `DistinctTickers` /
`DistinctResolvedTickers` are published on `ActionableRecordDto` (defaulted, so old payloads still map), named in
the `SAMPLE_SIZE` detail, and printed as `· N names` in `AccuracyBenchmarkPanel`. The gate threshold still counts
rows — changing that is a separate decision — but no reader can now mistake 4 graded rows for 4 bets.

**Still open** (recorded so the next pass does not re-derive it): the tape holds one bar per name per run date and
only six sessions, so the 3-bar DAY window is reachable but the 42/126-bar MONTH/YEAR windows are not — recent runs
produced **zero** endorsed rows, so `SAMPLE_SIZE` cannot advance without more sessions; the stored picks predate
rule set `f05ee27` and carry no pricing-rule version, so a recomputed endorsed cohort cannot be separated from the
old one (only 3 of today's 20 graded picks would be endorsed under the current gate, and all 3 are still `OPEN`);
`PseiClose`/`PseiSma50`/`PseiSma200` are `0.0` on all six snapshots, so `MarketDirectionAccuracyDto` prints 0.0%
over 0 resolved calls and should read `unmeasurable` rather than `0%`.


## Session note (2026-12-04, eighteenth pass) — organised by feature, nothing moved on the wire

The codebase had grown by appending: `Application/Interfaces`, `Models` and `Services` held 68 files from
eight unrelated features, `PseMarketDataProvider.cs` was one 3,047-line class, `SignalsController.cs` was
1,180 lines mixing the signal list, the scorecard, training and the macro calendar, `Program.cs` was a
465-line top-level script, and the tests were one flat `Application/` folder. This pass reorganises along
the seams that already existed. Every phase was gated on the same evidence — `dotnet build` with zero
warnings, the full xUnit suite and (where relevant) the byte-identical goldens — because the point was to
move code, not change it.

**Phase 1 — root and build hygiene.** `backend/Library/` (a stray `dotnet` telemetry artefact) is
untracked and `/Library/` became `**/Library/`; `audit_report.md` and `security_audit_report.md` moved to
`docs/audits/`, `recommendations_plan.md` to `docs/plans/`, with the README and memory-bank links
updated. A root `.editorconfig` states both languages' conventions in one place.
`backend/Directory.Build.props` now carries `TargetFramework`/`Nullable`/`ImplicitUsings` and
`RestorePackagesWithLockFile`, and the new `backend/Directory.Packages.props` carries every
`PackageVersion` — so the five `.csproj` files name packages without versions and no project repeats the
TFM. `dotnet restore --force-evaluate` then `--locked-mode` both succeed; CPM changed what the locks
record, so all five `packages.lock.json` are re-emitted at lock schema v2 with the identical resolved
versions.

**Phase 2 — Application vertical slices.** 68 files left `Interfaces/`, `Models/` and `Services/` for
`AI/`, `Knowledge/`, `MarketData/`, `Signals/`, `Outcomes/`, `Analytics/`, `Portfolio/` and `Research/`;
every file-scoped namespace matches its folder and the usings were rewritten across src + tests. Three
Domain entities had accumulated a `using PseSignalDesk.Application.*` they never needed — removed, which
is what keeps Domain dependency-free.

**Phase 3 — Infrastructure market data.** The seven per-company exchange adapters moved to
`MarketData/PseEdge/` (`PseEdgeCompanyDirectory`, `PseEdgeDisclosureSource`, `PseEdgeDisclosureBodySource`,
`PseEdgeDividendSource`, `PseEdgeFundamentalsSource`, `PseEdgeHistorySource`, `PseEdgeInsiderSource`) and
`PseMarketDataProvider` split into five partials by concern: the main file keeps `FetchAsync`,
`FetchSingleStockAsync` and the catalog/universe plumbing, while `.YahooCharts`, `.IndexAndRegime`,
`.Disclosures` and `.QuotationReport` carry the rest. Persistence and every migration are untouched.

**Phase 4 — WebApi composition root and controllers.** `Program.cs` is now `AddDeskServices()` →
`Build()` → `UseDeskPipelineAsync()`. `Startup/ServiceCollectionExtensions.cs` binds the options, the
typed `HttpClient`s, the four rate-limit policies, the SQLite `DbContext`, every service and the three
hosted services **in boot order**; `Startup/WebApplicationExtensions.cs` owns the boot sequence (0600
hardening, `MigrateAsync`, the exception handler → HSTS → security headers → cancellation → CORS →
compliance guard → rate limiter order, OpenAPI, controllers, `/health`); `Startup/DatabaseConnection.cs`
owns SQLite path resolution and the owner-only permission hardening. The `api/signals` surface split into
four controllers that all keep `[Route("api/signals")]` and their exact policy attributes —
`SignalsController` (latest, by-date, dates, ticker history, `run-now`, `run-all`, quotation-report),
`ScorecardController` (scorecard, funnel, accuracy, `GET`/`POST eval-llm`), `TrainingController`
(backtest, model, `train`, `train-all`, desk-memory) and `MacroCalendarController` — with the shared
horizon normalization, date parse, lookback and 409 answers in `SignalControllerHelpers`. The tests
mirror the new layout (`Application/<Feature>/`), and a golden JSON travels with its test because
`GoldenSnapshot` resolves the path from `[CallerFilePath]`.

**Phase 5 — frontend feature folders.** `src/components/` regrouped into `shell/`, `signals/`,
`scorecard/`, `portfolio/`, `research/`, `knowledge/` and the unchanged `ui/`. Imports are relative, so 30
files had their specifiers rewritten (`../lib/*` gained a level, `./ui/*` became `../ui/*`, and the lazy
dialog loaders in `App.tsx` and `lib/preloaders.ts` point at the new paths). The four large modules
(`App.tsx`, `PortfolioDialog.tsx`, `plainAdvice.ts`, `types/signals.ts`) were deliberately **not** split
in this pass: they carry the terminal's state machine and its copy, there are no component tests to catch
a regression, and the grouping already delivers the navigation win. That remains the next candidate.

**Phase 6 — documentation and verification.** README's layout tree, CPM paragraph and test counts, this
memory bank (`systemPatterns`, `techContext`, `projectbrief`, `progress`) and the audit/plan links were
rewritten to describe the new layout, and the whole gate was re-run afterwards from a clean restore.

**What did not change.** No route, DTO, enum, migration, schema, prompt, fee or golden. The four
`api/signals` controllers answer exactly what the one controller answered, `DatabaseConnection` resolves
and chmods the same file, and the middleware order is identical.

**Next steps.** (a) Split `App.tsx` (1,082 lines) into hooks + section components *after* adding a first
component test, (b) optionally group `tests/.../WebApi/` by controller, (c) split `plainAdvice.ts`
(1,466 lines) behind its existing public surface, (d) keep every new file in the slice whose feature owns
it — the folder/namespace pair is now a rule, not a preference.

**Earlier pass (seventeenth):** 2026-12-02 — **the desk now says whether it can be trusted**: every LLM-versus-Quant benchmark is persisted in `PromptEvalRuns` (migration `AddPromptEvalRuns`, applied live, `integrity_check` `ok`) and `GET /api/signals/accuracy` publishes one cross-horizon report — four book rows × five PASS/FAIL/PENDING gates (`SAMPLE_SIZE`, `POSITIVE_EXPECTANCY`, `CALIBRATION_HONEST`, `LLM_BEATS_QUANT`, `HOLDOUT_EDGE`), the endorsed-only record, the funnel lift, the five-year holdout, the newest stored benchmark and a market-direction tape re-graded by today's rules — under one `PROVEN`/`UNPROVEN`/`FAILING` verdict that never turns a missing measurement into a pass; `GET`/`POST /api/signals/eval-llm` read and append that history, a paid run is stored before the response leaves, and the scorecard sheet gains a fifth tab (`Accuracy & AI test` / Simple `Can we trust it?`). Backend **807 passed + 1 skipped (808)**, frontend **110/110**. The previous pass, the sixteenth, was the **Simple/Pro audit**: an audit of the plain-English surface found the scorecard family still speaking in R multiples and calibration terms to a reader who never asked for them. `FunnelAuditPanel` now keeps only the three plain cohorts and the two avoided-loss / missed-winner lists on screen — the per-`ScreenDisposition` table and the liquidity-floor sensitivity bands moved behind one `OptionalDisclosure enabled={simple}` drawer ("How the screen graded them"), every column head reads `Looked at / Checked / Never bought / Made money / Typical result / All together` in Simple, the `avg screen score` chip is Pro-only and the closing Brier/calibration disclaimer became one plain sentence. `ScorecardDialog` drops the `PF`/`Brier` chips and the raw *Forecast accuracy* KPI tile from Simple (kept in Pro, drawer re-titled "The maths behind these grades"), words `P(win)` as "chance it gave", hides the `avg` R chip on outcome causes and re-words the legacy/odds-migration notice. `ModelTrainerPanel` loses "12-factor statistical odds model / barrier history", the raw logistic weight and impact % per factor, the "win R ÷ loss R" detail and the Brier/calibration-bias tail of the Simple desk-memory line; "Embargo / bars" became "Cooling-off gap / trading days". Frontend **105/105**, `tsc --noEmit` clean, `npm run build` clean. No backend change, no migration, no golden moved.)

**Earlier pass (fifteenth):** 2026-12-02 — **recommendations plan Phase P1, the funnel is published**: `GET /api/signals/funnel?horizon=` reads `SignalFunnelEntries` back through `SignalOutcomeService.BuildFunnelAuditAsync` as three graded cohorts (picked / ranked-but-not-picked / excluded), a per-`ScreenDisposition` table with the commonest server-written reasons, a **liquidity floor sensitivity** table and the five worst avoided losses / five best missed winners (refused rows only). The DTO is its own surface — nothing touches `SignalScorecardDto`, `ActionableRecord`, Brier, calibration, the verdict counts or `DESK_TRACK_RECORD` — and the scorecard sheet reads it in a second tab ("Screening funnel" / Simple "What it passed on"). Backend **798 + 1 skipped = 799**, frontend **105/105**.

**Earlier pass (fourteenth):** 2026-12-02 — **recommendations plan Phase P0, operational hygiene**: the ranking call now runs with `think: false` by default (`OllamaCloud:ReasoningEffort = "off"`), so the completion budget is spent on the book rather than a trace that cost a corrective retry on every run; an unauthorised `/api/embed` latches embeddings off **for the process** after one recorded failure and one warning instead of repeating the `401` on every startup seed, upload and query; the terminal now exposes **More → Run All 4 Horizons** (`POST /api/signals/run-all`), which prices the whole session in one batched model call, reuses any stored book and reports newly-priced vs reused in the notice; and `POST /api/signals/train-all` was re-run live, so all four `TrainedHorizonModels` rows are re-fitted and **no horizon stays active on a negative-expectancy fit** — YEAR's stale `-0.0271R` `IsActive = 1` row is now `IsActive = 0`. Backend **793 passed + 1 skipped = 794** (+4 tests), frontend **104/104**, `dotnet build` and `npm run build` clean, no golden moved, SQLite `integrity_check` `ok`.)

**Earlier pass (thirteenth):** the **screening-funnel audit**: `SignalFunnelEntries` + `ScreenDisposition` now persist one row per name the screen evaluated, `QuantitativeFilterService.Screen` returns the candidate list *and* the refused decisions through the same single loop, `ReferenceAtrPlanBuilder` is the one plan ladder for both the prompt and the funnel, and `SignalOutcomeService.ResolveFunnelEntry` grades a refused name through the very `ResolveItem` a pick goes through — so the PHP 5M floor, the trap screen, the 25-name cap and the model's ranking are finally falsifiable. Backend **789 passed + 1 skipped = 790** (+16 tests), frontend **104/104**, `dotnet build` 0 warnings, no golden moved, migration `AddSignalFunnelAudit` applied to the live DB; every repo document swept for the slice — `README.md`, `PRIVACY.md`, `projectbrief.md`, `productContext.md`, `progress.md`, `systemPatterns.md`, `techContext.md`)
**Last feature pass:** 2026-12-02 (accuracy & AI-test report — `PromptEvalRun`/`PromptEvalRuns`, `AccuracyReportService`, `GET /api/signals/accuracy`, `GET`/`POST /api/signals/eval-llm` persistence, `AccuracyBenchmarkPanel`)
**Current task:** make the adviser *genuinely* progressive. Three slices of the ranked learning roadmap are done — the forecast is graded against the event it names with a deterministic cause (twelfth pass), the refused half of every screen is stored and graded in R (thirteenth pass), and that funnel is now **published** with its own endpoint and terminal tab (fifteenth pass). What is left on that roadmap: train on the desk's own ledger instead of a 5-year simulation (`MoneyManagerTrainingService.BuildTrials`), and persist provider-level skips (a name dropped for `< 200` bars or a stale Edge close never reaches `Screen`, so it has no row). Milestone 2 — Phase C: C1 is done and verified; the remaining slices are C2 beta exposure, C3 swap analyzer, C4a capital sleeves (migration) and C4b dividend ledger (migration). The audit backlog is **empty**: A-01 … A-14 are all fixed and documented. On the cost side, **both token-plan slices are done**: slice 1 made a stored book free to re-read and added `run-all`, slice 2 ranks the whole session in one model call. What is left there is measurement, not code — the real token saving needs one live `run-all` with the key loaded (the key exists in user-secrets; run the API in `Development`). The **universe pass** and its **strict follow-up** are done and verified live: nothing compiled decides who can be ranked, who gets attributed, or what the terminal can search. The **LLM is confirmed live** (eleventh pass): the ranking is model-produced, and the `401` from `/api/embed` no longer repeats — it is latched off for the process after one recorded failure (fourteenth pass).

## Session note (2026-12-02, seventeenth pass) — "can any of this be trusted yet?" is now a published answer

Owner asked for persisted benchmark history plus one accuracy/readiness report across all four books.
Three evidence streams already existed and none was comparable: the scorecard graded what the desk bought,
the funnel graded what it refused, and the LLM-versus-Quant benchmark was printed once and thrown away.
This pass stores the third and publishes the comparison.

**What landed**

- **`PromptEvalRun` → `PromptEvalRuns`** (`Domain/Entities/PromptEvalRun.cs`, migration
  `20261202062717_AddPromptEvalRuns`). A benchmark is evidence, so every run is appended, never replaced:
  `EvaluatedAtUtc`, `Horizon` (string-converted), `Engine`/`Model`, `LookbackDays`, sessions
  requested/evaluated, the two flat cohort summaries (10 columns each), `MeanSpearmanRho`, the three
  deltas, token/latency totals, and `ResultPayloadJson` — the per-session audit trail, written with
  `JsonSerializerDefaults.Web`. Rate/R/Brier columns are `HasPrecision(9,4)`; index
  `(Horizon, EvaluatedAtUtc)`; the flat columns are authoritative and the JSON is replay only.
- **`ISignalRepository` gained three members with default implementations** (`GetAllSnapshotsAsync`,
  `SavePromptEvalRunAsync`, `GetPromptEvalRunsAsync`), so the existing test doubles keep compiling;
  `SignalRepository` implements them for real (snapshots `TradeDate` asc; history filtered by horizon,
  `EvaluatedAtUtc` desc then `Id` desc, limit clamped 1..200; save inserts then `ChangeTracker.Clear()`
  because the mapper builds a detached entity).
- **`AccuracyReportService.BuildAsync(asOfDate)`** (`Application/Services/AccuracyReportService.cs`,
  DTOs in `Application/Models/AccuracyDtos.cs`). Per book: the live ledger, the endorsed-only record
  (`TRADE` + `SMALL_SIZE`), funnel lift, the five-year holdout, the newest stored benchmark, five gates
  and a verdict; then the same five gates across all four books.
- **Honesty is the invariant.** A gate passes only on evidence that exists: `PENDING` when the
  measurement is missing, `FAIL` only when the evidence is negative, `PROVEN` only when every gate
  passed, `UNPROVEN` when nothing failed but something is still unmeasured. The live report proves it —
  `SAMPLE_SIZE PENDING (3 graded / 30 needed)` sits next to `POSITIVE_EXPECTANCY FAIL (-1.00R)` instead
  of being averaged into one comforting number.
- **The newest stored benchmark outranks the live ranking read.** `LLM_BEATS_QUANT` prefers
  `PromptEvalRuns` for the book (top-three win rate ≥ quant **and** mean realized R ≥ quant) and only
  falls back to the live top-three ledger when no run exists — so the run the reader just triggered is
  the one the badge cites.
- **Market direction is re-graded, not trusted.** Each stored session is re-evaluated deterministically,
  then graded on the PSEi return `ForwardWindowSessions` (`WEEK.ForwardWindowBars`) sessions later.
  `BE_SELECTIVE` is neutral by construction (reported, never scored); a missing/zero close stays
  unresolved rather than being graded against a fabricated level.
- **Units are pinned by formatters.** Cohort rates are fractions (`0.66`) while calibration error is in
  points (`33.2`), so `FormatRate` × 100 and `FormatPct` does not; the two must never be swapped. The
  panel follows the same rule (`formatProbability` for fractions, `pts` for points).
- **Endpoints.** `GET /api/signals/accuracy` (no horizon — the report is cross-horizon);
  `GET /api/signals/eval-llm?horizon=&limit=` (clamped 1..50, newest first); `POST /api/signals/eval-llm`
  now **persists before returning**, so the report can cite exactly the run the operator saw.
- **Terminal.** `AccuracyBenchmarkPanel` is the scorecard sheet's fifth tab (`Accuracy & AI test` /
  Simple `Can we trust it?`): the verdict, the five checks with tooltips, a market-direction table, one
  all-four-books table (endorsed only), the stored benchmark with a *Run the test* button (5 sessions,
  one paid call) and the history list. Simple explains each gate in a sentence and folds the raw numbers
  into `OptionalDisclosure`; Pro shows the figures inline. New copy lives in `lib/accuracyLabels.ts`,
  which is total — an unknown gate/status/verdict falls back to the server's own string instead of
  inventing a word.

**Verified live** (dev DB, `:5242`/`:5244`, backup `/tmp/pse_signals.db.bak-20261202144224`, WAL
checkpointed, no listener left behind). `GET /api/signals/accuracy` → `FAILING` with `SAMPLE_SIZE
PENDING (3 endorsed pick(s) graded across all four books (10 endorsed in total); 30 needed)`,
`POSITIVE_EXPECTANCY FAIL (-1.00R)`, `CALIBRATION_HONEST FAIL (0.0888 profit Brier; worst book ECE
33.2pp)`, `LLM_BEATS_QUANT PENDING`, `HOLDOUT_EDGE FAIL`; market direction `3 snapshots / 3
STAY_IN_CASH / 0 resolved` (the stored tape ends 2026-11-27, so no call can be graded yet);
`GET /api/signals/eval-llm?horizon=WEEK` → `[]`. Then `POST /api/signals/eval-llm?horizon=WEEK&
sessions=2` → **200 in 63 s** (`deepseek-v4.1-flash`, LLM top-three 0.1667 vs quant 0.1667, Δ mean
realized R **−0.1975**); the row persisted (`Id 1`, `LookbackDays 730`, payload 1,305 chars) and
`accuracy` immediately flipped `LLM_BEATS_QUANT` to **FAIL** — *"model-versus-quant proof fails on WEEK
— the evidence exists and it is negative"*. That is the point of the pass: a paid run now leaves a
durable, falsifiable mark.

**Tests** — `AccuracyReportServiceTests` (6): an empty ledger is all-`PENDING`/`UNPROVEN` with no
divide-by-zero; 30 endorsed wins pass the three evidence gates but stay `UNPROVEN` while the LLM and
holdout gates are unmeasured; 30 endorsed losses are `FAILING`; the **newest** stored benchmark decides
the LLM gate (an older good run cannot mask a newer bad one); bearish and bullish market calls grade
correctly and `BE_SELECTIVE` is excluded. `SqlitePromptEvalPersistenceTests` (3): a second run appends
and never replaces, history filters by horizon with the limit clamped, and the payload replays session
by session. Frontend `accuracyLabels.test.ts` (5) pins the gate names/explanations, that `PENDING` never
reads as a pass, that `UNPROVEN` is distinct from `FAILING`, and that the benchmark sentence agrees with
the gate's own two conditions.

**Verification actually run** — `dotnet build` 0 warnings / 0 errors; `dotnet test` **807 passed,
1 skipped, 808 total** (was 798+1, **+9**); `npx tsc --noEmit` clean; `npm test` **110/110** (was 105,
**+5**); `npm run build` clean; `dotnet ef database update` applied `AddPromptEvalRuns` to the live DB
(table created empty); `PRAGMA integrity_check` → `ok`; 8 `SignalRuns` / 74 `SignalItems` untouched. No
golden moved. **Note:** `eslint`/`prettier` are not installed in `frontend/` (only `tsc`, `node --test`
and Vite are), so `npx eslint` hangs trying to fetch the package — type-check plus `npm run build` is
the lint gate here.

**Open** — the panel's *Run the test* button spends one paid model call and there is no per-day cap on
runs beyond the existing `_workGate`; the report is recomputed per request (five aggregate reads) and
cached client-side for 60 s, which is fine at this book size but is the first thing to revisit if the
ledger grows. Market direction stays `0 resolved` until the tape has ten sessions after 2026-11-27.

## Session note (2026-12-02, sixteenth pass) — Simple reads like advice, Pro reads like a terminal

Owner: *"in terms of UI, keep it simple for normal view, you can be technical on pro view."* The shell already
split (MarketDirectionHero / AdviceCardList / DropPanel `friendly` vs the Pro table and tiles), so this pass
audited every Simple surface that is **not** behind a drawer and found the scorecard family still printing the
auditor's numbers to the reader.

- **`FunnelAuditPanel` (Simple).** On screen: the intro sentence with counts, the three plain cohorts
  (Bought / Seen but not bought / Screened out), and the two story lists (losses the filter saved, winners it
  cost). Moved one drawer down under `OptionalDisclosure enabled={simple}` titled *How the screen graded them*:
  the per-`ScreenDisposition` table and the liquidity-floor sensitivity bands — both are control-group
  accounting, not advice. Column heads switch (`Looked at / Checked / Never bought / Made money / Typical
  result / All together`), the `avg screen score` chip is Pro-only, and the closing paragraph is one plain
  sentence instead of "no figure here is part of the scorecard's KPIs, its Brier score, its calibration offset
  or its verdict counts". Pro markup is unchanged and still inline.
- **`ScorecardDialog` (Simple).** Four KPIs instead of five — the raw `0.2xx` *Forecast accuracy* tile is
  Pro-only (the grid drops to `lg:grid-cols-4`), because a Brier decimal means nothing to a first-time reader
  and the drawer below grades it properly; that drawer is re-titled "The maths behind these grades" in Simple.
  The endorsed record loses its `PF 1.00` / `Brier 0.2xx` chips (Pro keeps
  them) and reads "winners cover losers 1.00×"; an outcome cause reads "−1.00R in total" with no `avg` chip;
  a recent pick reads "1 days held · chance it gave 48%" instead of "1d held · P(win) 48%"; the legacy
  "stored before the odds migration … excluded from the Brier score and the calibration buckets" notice and
  the cause-panel footnote are re-worded for Simple.
- **`ModelTrainerPanel` (Simple).** Intro becomes "a small scoring model of its own — not the AI that writes
  the buy list — re-trained on how its own picks actually turned out". Each learned factor shows its label,
  direction and bar, not the raw logistic weight (0.421) or the impact percentage; the footnote stops talking
  about log-odds; "Profit factor" says "wins vs losses · above 1.00 is good"; "Embargo / bars" becomes
  "Cooling-off gap / trading days"; the desk-memory line keeps graded / made money / average and hides the
  Brier score and calibration-bias tail.
- **Already compliant, left alone:** `MarketDirectionHero` + `RegimeStrip`, `AdviceCardList`, `DropPanel`,
  `TickerDetailDialog` (three `OptionalDisclosure` drawers), `ResearchDialog`, `PortfolioDialog`,
  `BacktestPanel` (its Simple copy was already plain). `CompsScreenerDialog` keeps a real table in Simple on
  purpose — comparing P/E, P/B, yield, insider and foreign columns *is* the tool — but already has a plain
  title and description.

**Verified** — `./node_modules/.bin/tsc --noEmit` clean; `npm test` **105/105**; `npm run build` clean
(`tsc --noEmit` + Vite, chunks unchanged in shape). Backend untouched, so no `dotnet test` was run, no
migration, no golden moved.

**Next** — unchanged from the fifteenth pass: P2 (bear-tape & EV noise floor), then P3 (portfolio C2–C4) and
P4 (progressive learning). The Simple/Pro rule is now written into `systemPatterns.md` § *Progressive
disclosure* so the next panel inherits it instead of re-deriving it.

## Session note (2026-12-02, fifteenth pass) — Phase P1: the funnel is published

Executing `docs/plans/recommendations_plan.md` phase by phase. P1 (screening-funnel audit API/UI) is done: the
rows the thirteenth pass started writing are now readable, and the terminal shows them.

- **`SignalOutcomeService.BuildFunnelAuditAsync(horizon)`** builds `SignalFunnelAuditDto`
  (`Application/Models/FunnelAuditDtos.cs`) from the runs the repository already loads with
  `.Include(r => r.Funnel)`, so no new query surface was added. It reports `RunCount`,
  `TotalEvaluated`, `TotalWithReferencePlan`, `TotalGraded`, `TotalOpen`, the three cohorts, the
  per-disposition table, the liquidity bands and the two highlight lists.
- **Cohorts are the argument.** `PickedCohort` is the only cohort the scorecard also counts;
  `CandidateNotPickedCohort` folds `CANDIDATE_NOT_PICKED` + the two `MODEL_DISCARDED_*` (the ranking
  the model must beat); `ExcludedCohort` folds the four `EXCLUDED_*` (the screen's own decisions). A
  surviving `CANDIDATE` row — a run that failed before its answer was built — belongs to none of
  them and is visible only in `ByDisposition`.
- **`UNFILLED` is counted, never scored.** Every cohort and every band goes through
  `SignalOutcomeSemantics.IsGraded`/`IsProfitable`, so a reference limit that never traded reports in
  `UnfilledCount` and adds nothing to win rate or R.
- **Liquidity floor sensitivity** bands names by `min(AvgTurnover20dPhp, MedianTurnover20dPhp)` — the
  floor demands both clear PHP 5,000,000 and that ≥ 16 of the last 20 sessions traded, so the weaker
  figure is the one the rule actually tested. Bands: `< ₱1M`, `₱1M–₱3M`, `₱3M–₱5M`, `≥ ₱5M`. The
  bands are published even when empty, so an empty universe is visible as zeros rather than silence.
- **Highlights are refused rows only.** `BiggestAvoidedLosses` (worst first) and
  `BiggestMissedWinners` (best first) both exclude `PICKED`: a loss the desk actually booked is not an
  avoided one, and the picked cohort's own R is on the scorecard already.
- **The invariant is a test.** A four-row funnel (picked win, ranked loss, liquidity loss, unfilled
  trap) leaves `SignalScorecardDto.TotalPicks`, `ResolvedCount`, `WinRate` and `ActionableRecord`
  untouched — the funnel cannot leak into the published record through the read path any more than it
  can through the resolver.
- **Endpoint** `GET /api/signals/funnel?horizon=` mirrors `scorecard` exactly (default `WEEK`,
  `NormalizeHorizon`). **Frontend**: `signalsApi.funnel`, `queryKeys.funnel` (`signals:funnel:{horizon}`,
  stale 30 s), `FunnelAuditPanel` (`components/FunnelAuditPanel.tsx`) as the second tab of
  `ScorecardDialog` — "Screening funnel" / Simple mode "What it passed on" — plus
  `describeScreenDisposition` / `explainScreenDisposition` in `plainAdvice.ts` and a `ScreenDisposition`
  union in `types/signals.ts`. The panel renders an explicit empty state (`totalEvaluated === 0` → "this
  page fills in from the first fresh book rather than back-filling history") instead of four empty
  tables, which is exactly what the current live DB would otherwise show.

**Why the live DB shows an empty funnel.** `SignalFunnelEntries` holds **zero** rows: no screening run
has executed since the thirteenth pass wrote the write path, and a `run-all` costs a paid model call.
So the live check ran against a **copy** of the dev DB with seven synthetic funnel rows attached to the
existing WEEK run (`/tmp/pse_funnel_probe.db`, API on `:5241`): totals 7 evaluated / 6 with plan / 5
graded / 1 open; cohorts picked 1 (1.63R, 100%), ranked-not-picked 2 (1 unfilled), excluded 4 (2/3
wins, −0.2167R); bands `<₱1M` 1, `₱1M–₱3M` 1, `₱3M–₱5M` 0, `≥₱5M` 5; avoided losses TRAP −2.5R then
MER −1.0R; missed winners THIN +1.5R then CAP +0.35R; `scorecard` in the same process still reported
`totalPicks 17 / resolved 2` with unchanged verdict counts, which is the no-leak proof on real
aggregation. The probe DB was deleted, the real DB verified untouched (`0` funnel rows,
`integrity_check` `ok`) and both dev ports released.

**Verification actually run** — `dotnet build` 0 warnings / 0 errors; `dotnet test` **798 passed,
1 skipped, 799 total** (was 793+1; **+5**: three-cohort grading with the scorecard left untouched, the
turnover bands including the median rule, the two highlight lists, an empty funnel with no divide-by-zero,
and the commonest-reason collapse capped at three); `npm test` **105/105** (+1 for the disposition copy);
`npm run build` clean; `PRAGMA integrity_check` → `ok`. No migration, no golden moved.

**Next** — P2 (bear-tape & EV noise floor), then P3 (portfolio C2–C4) and P4 (progressive learning:
train on the desk's own ledger, persist provider-level skips).

## Session note (2026-12-02, fourteenth pass) — Phase P0: stop paying twice, latch the 401, and expose `run-all`

Executing `docs/plans/recommendations_plan.md` phase by phase. P0 is the operational layer: three code
changes that stop waste, plus one live re-fit of the money-manager books.

- **`OllamaCloud:ReasoningEffort` is now `"off"`** in `appsettings.json` (was `""`, i.e. the
  provider default). `ResolveThinkingMode` already maps `off` → `think: false`, so the 4,096-token
  completion budget is spent on the JSON book instead of a reasoning trace. Observed live: every
  stored run carried `ModelRetryCount = 1` because `deepseek-v4.1-flash` thought until `num_predict`
  ran out, answered with an empty `content`, and was retried with thinking off. That retry is now
  the default path instead of the recovery path. The engine still retries once and latches if a
  model overruns anyway.
- **One-shot embed auth latch.** `OllamaEmbeddingClient` keeps a **process-wide** latch keyed by
  `baseUrl|apiKey|embeddingModel` (`ConcurrentDictionary`, because the typed client is transient
  and an instance field would be reset by every request scope). `EmbedAsync` returns `null`
  immediately once that credential has answered `401`/`403`, records one `FeedSource.Embeddings`
  failure (`"HTTP 401/403 from /api/embed — embeddings disabled for this process; lexical BM25
  active."`) and logs one warning. Other statuses (5xx, timeouts) are **not** latched: they stay
  per-call so a transient outage still recovers.
- **`POST /api/signals/run-all` is now reachable from the terminal.** `signalsApi.runAll(date,
  force)` + a `Run All 4 Horizons` / `Run all horizons` action in `MoreMenu` and the phone
  "Desk controls" sheet, wired to `handleRunAll` in `App.tsx`. It rides the existing `busy: 'run'`
  state (elapsed clock + indeterminate bar), invalidates the four `signalsLatest` / `signalsByDate`
  keys plus the wider `signals:` prefix, reloads the active view, refreshes the blotter, and prints
  a notice naming how many horizons were newly priced, how many were reused and whether one batched
  call produced them (`ModelProvenance.promptBatchSize > 1`, now typed on the TS side).
- **`train-all` re-run live** (`Development`, `:5239`, `POST /api/signals/train-all`): all four books
  re-fitted from the five-year tape — DAY 1,865/1,017 trials, WEEK 2,003/1,112, MONTH 2,303/1,298,
  YEAR 2,378/1,427. Every one rejected promotion on its held-out Brier, so **all four rows are
  `IsActive = 0`** and `GET /api/signals/model` now reports `isActive: false` for DAY/WEEK/MONTH/YEAR.
  The stale YEAR row (`-0.0271R` validation expectancy, `IsActive = 1`, `PolicyExpectancyR` null) is
  gone; YEAR's new fit has a positive `PolicyExpectancyR` (0.9914) but a worse Brier than its prior
  (0.243626 vs 0.240055), so the gate correctly keeps the prior in charge.

**Verification actually run** — `dotnet build backend/PseSignalDesk.slnx` 0 warnings / 0 errors;
`dotnet test` **793 passed, 1 skipped, 794 total** (was 789+1; **+4** `OllamaEmbeddingClientTests`
cases: a `401` stops the second call, the latch survives a new client instance of the same
credential, a `5xx` is *not* latched, and a short answer is padded while an unconfigured client
makes no call at all); `npm test` **104/104**; `npm run build` clean (`tsc --noEmit` + Vite);
`sqlite3 -readonly … 'PRAGMA integrity_check;'` → `ok`; a timestamped backup was taken at
`/tmp/pse_signals.db.bak-20261202083849` before the training writes. No migration, no golden move.

**Docs touched for this pass** — `techContext.md` (the `ReasoningEffort` default and the embed
latch), `progress.md` (this pass + the moved test counts), this file. The plan's remaining phases
(P1 funnel API/UI, P2 bear-tape + noise floor, P3 portfolio C2–C4, P4 progressive learning) are
untouched so far.

## Session note (2026-12-02, thirteenth pass) — the refused half of every screen is now stored and graded

Owner approved the top item from the 2026-12-01 live audit: the desk grades only what it bought, so every
filter was unfalsifiable. The book said it plainly — **7 runs, 67 picks, 0 `TRADE` ever, 7 resolutions all
`LOSS_STOP` −1.0R at `BarsHeld=1`, 3 distinct bets behind those 7 losses**. A sample that size says nothing
about the screen that produced it, and there was no candidate/rejection table to widen it.

**What landed**
- **`SignalFunnelEntry`** (`SignalFunnelEntries`, unique `SignalRunId + Ticker`, cascade delete) + `SignalRun.Funnel`.
  One row per name the screen **evaluated** — disposition, plain-words reason, `QuantPreScore`, `QuantRank`,
  `HorizonScore`, `TrapFlagsCsv`, `GateDetail`, the three liquidity figures the floor tested, a reference ATR
  plan, and the normal outcome ledger.
- **`ScreenDisposition`** (9): `CANDIDATE`, `PICKED`, `CANDIDATE_NOT_PICKED`, `MODEL_DISCARDED_NO_THESIS`,
  `MODEL_DISCARDED_NET_RR`, `EXCLUDED_ALREADY_RESOLVED`, `EXCLUDED_LIQUIDITY`, `EXCLUDED_HARD_TRAP`,
  `EXCLUDED_RANK_CAP`.
- **`QuantitativeFilterService.Screen(...) → ScreenResult(Candidates, Decisions)`.** The old
  filter → trap → score → cap loop was *moved*, not re-implemented; `SelectCandidates` is now
  `Screen(...).Candidates`, so the prompt's list cannot move. `PrepareBookAsync` calls it once and carries the
  decisions through `PreparedBook` into `BuildRun`, which rewrites them as it processes the answer.
- **`ReferenceAtrPlanBuilder.Build(metric, profile)`** — extracted verbatim out of `MarketDataMapper.ToCandidate`,
  which now calls it. The prompt's "ref plan" and the funnel's gradable plan are one function.
- **`SignalOutcomeService.ResolveFunnelEntry`** builds a detached `SignalItem` from the reference plan and
  hands it to the same `ResolveItem` a pick goes through, then copies the ledger back field by field.
  `ResolveOpenSignalsAsync` grades open funnel rows on the same pass over the same loaded series and **still
  returns the pick count only**.
- **Persistence:** `SaveSignalRunAsync` zeroes `Funnel` ids too (a manual re-run saves the same in-memory graph
  twice and would collide on the unique index); `UpdateResolvedFunnelAsync` copies the six outcome fields by
  name, never through a shared helper; `GetAllRunsAsync` includes the navigation.

**Two rules pinned by tests** — (1) a funnel row is never a bet: it never reaches `SignalItems`, the scorecard,
the Brier score, the calibration offset, the verdict counts or `DESK_TRACK_RECORD`; (2) a ticker the screen
never saw gets no row at all, so a hallucination cannot pad the denominator.

**Verification actually run** — `dotnet build PseSignalDesk.slnx` 0 warnings / 0 errors; `dotnet test`
**789 passed, 1 skipped, 790 total** (was 773+1, **+16 new tests**); `npm test` **104/104**;
`QuantitativeFilterGoldenTests` green (no golden moved); `dotnet ef database update` applied
`20261201235755_AddSignalFunnelAudit` to `src/PseSignalDesk.WebApi/pse_signals.db` — table created with 0 rows,
7 runs and 67 items untouched, backup at `/tmp/pse_signals.db.bak-*`.

**Not built in this pass (the first item is now done — see the fifteenth pass)** — a read path (published
by `GET /api/signals/funnel`), no retention policy (~1,100 rows/session is trivial for SQLite), and
provider-level skips still have no row.

**Docs refreshed in the same pass** — `README.md`: the intro now says the desk grades the names its own screen
refused, the quant-filter bullet describes the funnel row and its nine dispositions, the self-grading bullet
covers the refused cohort, the test counts moved **747 → 790** and **746 → 789**, the suite paragraph lists the
funnel suite, and one new limitation bullet ("recorded, not yet published") states both deliberate limits.
`PRIVACY.md`: the SQLite row names the screening-funnel audit and "Last reviewed" moved to 2026-12-02.
`projectbrief.md`: requirement 4, the scope table and both test counts. `productContext.md`: "what good looks
like" gains the falsifiable-refusal line. `techContext.md`: the migration list ends with `AddSignalFunnelAudit`
and its column/index shape. **Left untouched on purpose:** `docs/audits/audit_report.md` / `docs/audits/security_audit_report.md`
(dated snapshots, not living documents) and `backend/knowledge-base/**` (model grounding, not codebase
documentation — editing it changes the retrieved prompt text and the chunk hashes, so it needs a deliberate
reindex decision, not a doc sweep). `DISCLAIMER.md` is untouched on purpose too: its text is versioned by
`CURRENT_LEGAL_VERSION` in `frontend/src/lib/legalConsent.ts`, so a clarifying sentence would have to bump the
consent version and re-prompt every browser in step with the gate copy — a product decision — and nothing in it
became false, because a funnel row is explicitly never published as a bet. Checked by inspection afterwards: 26
balanced code fences and 39 intact table rows in `README.md`; no source file was touched, so no build or test
run was needed for this pass.


## Session note (2026-12-01, twelfth pass) — the forecast is now graded against the event it names, and every loss has a cause

Owner asked to make the adviser *genuinely* progressive. First slice = the two items on the ranked
learning roadmap that make every later slice measurable: (1) the calibration semantics defect, (3) a
deterministic loss/gain taxonomy.

**The defect.** `WinProbability` is produced by `ProbabilisticEdgeService` as the probability that a
filled pick ends **profitable after fees under the desk's exit ladder** — its base rate is
`targetHits + profitTrailExits + profitExpiries` over filled trials. But every grading path tested
`OutcomeStatus is WIN_TARGET or EXPIRED_WIN`, i.e. it scored a *managed exit* as if the desk had claimed
a target hit. The two events differ by the whole trailed/expiry profit share, so the Brier score and the
calibration offset were measuring the wrong thing — a book that wins on trailed stops was punished for
being right.

- **One seam** — `Domain/Services/SignalOutcomeSemantics.cs`: `IsProfitable` (the graded event),
  `IsTargetHit` (the narrow diagnostic), `IsBarrierResolved` (target or stop only — a managed exit is
  *censored* with respect to the target), `IsGraded` (not OPEN/UNFILLED **and** carries a realized R).
  Every predicate now lives here: `SignalOutcomeService` (scorecard, per-verdict rows, endorsement
  record, live-drift, calibration offset, desk memory, sector memory) and `PromptEvalService`'s cohort
  summariser. No `WIN_TARGET or EXPIRED_WIN` literal is left in the Application layer.
- **UNFILLED is not a loss and not a data point.** `IsGraded` excludes it structurally, so a limit that
  never traded can never enter a win rate, a Brier score or a calibration bucket.
- **`ForecastReliabilityDto`** answers "does the number mean what it says": `ProfitBrierScore` (the
  published event), `TargetBrierScore` on the barrier-resolved subset only, `ExpectedCalibrationErrorPct`
  (sample-weighted, five buckets), the realized rate with its **95% Wilson band**, and
  `ManagedExitSharePct` — the share of wins that never reached the target. `CalibrationBucketDto` gained
  `LowerBoundPct`/`UpperBoundPct` for the same reason: at DAY n≈70 / WEEK n≈21 / MONTH n≈5 / YEAR n≈2 the
  interval is the honest read, and it is usually wider than the gap being claimed.
- **`SignalOutcomeCause`** (`Domain/Enums/EdgeTypes.cs`): `TARGET_HIT`, `TRAIL_EXIT_PROFIT`,
  `EXPIRY_PROFIT`, `STOP_BREACH`, `GAP_THROUGH_STOP`, `STOP_TOO_TIGHT`, `TRAP_FILED_AFTER_ENTRY`,
  `SECTOR_DRAWDOWN`, `EXPIRY_LOSS`, `UNFILLED`, `NONE`. The classifier
  (`Application/Services/SignalOutcomeDiagnosis.cs`) is a **pure function** of a facts record, so every
  rule is unit-testable and a loss can be re-explained from stored data alone. Rule order is the
  contract: gap → trap → too-tight → sector → plain breach. Two design points worth remembering:
  - **`GappedThroughStop` is passed in, not inferred.** Only the resolver knows whether the fill came
    from a session that opened through the resting stop; the diagnosis never guesses it from prices. The
    "too tight" test uses the **published** stop (issuance is what was defective) while the gap test
    compares against the stop that was actually resting on that bar.
  - **Sector conformity is two-sided** (`|ticker − sector| ≤ 2pp` with the sector down ≥3pp). A one-sided
    test would call a name that fell 12% while its sector fell 4% a "sector move" — excusing exactly the
    failures the desk must learn from.
- **Resolver wiring.** `ResolveItem` takes an optional `SignalDiagnosisContext` (ATR as of the run date,
  the horizon's own ATR stop multiple, hard-trap filing dates **after** the run, and a sector-return
  lookup built from an equal-weight average of every stored close per sector).
  `ResolveOpenSignalsAsync` builds it from the tape it already loaded — no extra query. A profitable
  trailed stop short-circuits to `TRAIL_EXIT_PROFIT`; an expiry never claims a trail exit it did not take.
- **Where it surfaces.** `SignalItem.OutcomeCause` (new column, `string`-converted, migration
  `20261201090032_AddSignalOutcomeCause`, backfilled as `NONE` — an empty string will not deserialize);
  `SignalItemDto`/`ResolvedSignalDto` carry it; `OutcomeCauseBreakdownDto[]` on the scorecard (grouped,
  worst total realized R first) and `DeskMemorySummary.RecentStopOuts[].Cause`; the prompt prints
  `RECENT_STOP_OUTS … | cause GAP_THROUGH_STOP`, so the model learns the mechanism rather than guessing
  at it. The terminal shows a *"What actually ends these picks?"* panel with plain-language labels +
  explanations (`describeOutcomeCause`/`explainOutcomeCause`), the Wilson band column, and the
  reliability strip; the `winProbability` doc comment no longer says "probability of touching the target".
- **Verification:** `dotnet build` clean (0 warnings), `dotnet test` → **773 passed, 1 skipped (774)**,
  `npx tsc --noEmit` clean, `npm test` → **104/104**, `npm run build` clean. **No golden snapshot moved**
  — the goldens pin the replay/backtest and quant metrics, neither of which reads the scorecard. New
  coverage: `SignalOutcomeSemanticsTests` (9), `SignalOutcomeDiagnosisTests` (12, including the two-sided
  sector rule and the missing-evidence case), five new `SignalOutcomeServiceTests` (a cause for each
  resolution path, the tight stop, the post-entry trap, and a scorecard test that pins the profit Brier
  0.2042, the target Brier 0.205 on n=2 barrier picks, ECE 15.0 points and a 50% managed-exit share),
  and a prompt test that a legacy row prints **no** cause rather than `NONE`.
- **Not backfilled.** Picks graded before this pass keep `NONE` and are omitted from the cause table:
  their ATR-at-issuance and filing windows are not stored, so re-deriving a cause would be a guess. The
  table fills as new picks resolve.
- **Second bug caught during verification, worth remembering:** `SignalRepository.UpdateResolvedOutcomesAsync`
  copies the grade **field by field** onto the tracked entity rather than saving the passed entity, so any
  new outcome column is silently dropped. `entity.OutcomeCause = item.OutcomeCause` was added, and
  `SqliteSignalOutcomePersistenceTests` now pins the whole write path against real SQLite (row starts
  `NONE`, resolves to `GAP_THROUGH_STOP`, reads back through the enum-string conversion). Next slice of the
  roadmap (still open): train on the desk's own ledger rather than a 5-year simulation, and persist
  rejected/non-pick candidates so the trap pillar and the R:R gate can be graded.

## Session note (2026-12-01, eleventh pass) — the LLM is confirmed live, and two facts about it

Owner: *"confirm that we are utilizing LLM."* Answered from the store and a real call, not from the wiring.
**Yes.** `OllamaSignalEngine` calls `POST https://ollama.com/api/chat` with a Bearer key, and there is no
offline substitute (`OllamaConfigurationException` → `400`).

- **Stored proof:** `SignalRuns` 25/31/32 (`deepseek-v4.1-flash`, 2026-11-27) carry 18,373 / 23,660 / 24,806
  prompt tokens, 2,356 / 2,260 / 2,289 completion tokens, 29.8–33.2 s latency, `ModelRetryCount 1`,
  `FastExtractionApplied 1`, `SchemaConstrained 1`, `Temperature 0.1`, `Seed 42`, four `PromptHash` values.
- **Live proof:** with `ASPNETCORE_ENVIRONMENT=Development`, `run-now?horizon=DAY` made **three
  `api/chat` calls, all `200`** — the ranking reply came back empty (`done_reason: length`, 4,096 completion
  tokens, 10,830 thinking chars), was retried once with thinking off, parsed a real Top 10, and the desk's
  own `DAY` net-R:R gate then discarded all ten → `502 "…No quant-only picks are added."` The buy list is
  **model-ranked or the run fails**; nothing substitutes for the model.
- **Finding 1 — the earlier `400` was a false alarm.** The key *is* stored (`OllamaCloud:ApiKey` in
  user-secrets, 57 chars); .NET loads user-secrets **only in `Development`**, and my earlier
  `dotnet run --no-launch-profile` started as Production. Drop the flag (the profile sets `Development`) or
  export `OLLAMA_API_KEY`. Recorded in `techContext.md`.
- **Finding 2 — embeddings answer `401` while chat answers `200`.** `POST /api/embed` (same key,
  `nomic-embed-text`) is unauthorised, so knowledge retrieval is running on the **lexical fallback**. The
  call fails soft — one warning per attempt, never a failed run — but vector search is effectively off until
  the key's embed scope is fixed.
- **Scope reminder:** research (`TickerResearchService`) and the backtest/trainer paths take **no** engine
  dependency; they are deterministic. The LLM ranks, writes thesis/bear case and picks the order; the server
  validates, prices, sizes and may discard — never the reverse.
- **Not changed:** no source file. Build clean; backend **746 passed + 1 skipped = 747**; frontend 104/104.


Owner pressed the requirement further: *"no preselected stocks, everything is dynamic, we choose top 10 of
live stock data from PSE."* The universe was already discovered, so this pass audited **every remaining
place a compiled list could still decide an outcome**. Five were found and closed:

1. **`PseDailyQuotationParser` had the 64 compiled into its default constructor** and dropped any row
   whose ticker was not in it — an uploaded official DQR enriched only 64 of 283 names. The parser is now
   stateless: `Parse(fileName, content, listedSymbols)`; the provider passes the session's universe and
   `DailyQuotationImportService` passes **the stored session's own tickers**. Its whitespace layout now
   prefers the **longest** listed token (`SMPH` over `SM`, `ACEN` over `AC`) — a 283-name vocabulary makes
   prefix collisions routine.
2. **A directory failure fell back to the catalog** → now `MarketDataUnavailableException` → `503`:
   *"The desk does not substitute a curated list: a Top 10 must be drawn from the market itself."*
3. **Curated-only names were appended** to the discovered universe → removed; the directory is the list.
4. **`AttributeFilings` scored headlines against the 64** → now against the session universe, so filings
   for the other ~219 names reach their trap screen and thesis. One `universeTask` in `FetchAsync` is
   shared by the fan-out, the Edge pages and the DQR import.
5. **`/api/research/catalog` served the 64** → new `IMarketDataProvider.GetCatalogAsync` reads the
   directory; the endpoint is async and returns **283**; `IsTracked` and single-name naming/sector come
   from the same universe. Because the typed `HttpClient` makes the provider transient, the list is read
   back through the new `MarketDataCache.TryPeek` (the cache is the singleton). `ResolveTickerAsync` (was
   `ResolveTicker`) also reads the live catalog now, so a company name resolves on a cold process too —
   the HTTP route still rejects a non-ticker *shape* with `400` by design, so the UI resolves names
   client-side from the same 283-row list and then asks for the ticker.

**Live proof (real feed, this machine).** `GET /api/research/catalog` → 200, **283 rows**, `APX` present;
`GET /api/health/feeds` → `PseEdgeDirectory: Ok`; `GET /api/research/APX?horizon=DAY` → `Apex Mining Co.,
Inc. | Mining | inCatalog: true | live`; `POST /api/signals/run-now?horizon=DAY` →

```
PSE Edge company directory: 283 listed equity symbol(s) discovered live.
Universe for this session: 283 listed symbol(s), discovered live from the exchange directory.
Live market data for the 11/27/2026 PSE session: PSEi 0, BEARISH, USD/PHP 63.6000, 177 tickers …
Market data for 11/27/2026 stored from yahoo-finance+pse-edge (177 tickers, 177 metrics).
```

The run then answered `400 Ollama Cloud is not configured` (`OLLAMA_API_KEY` unset in this shell) — the LLM
stage is orthogonal to universe selection; the market-data stage under test completed. **283 discovered, 0
appended, 177 scored.**

**Verification.** `dotnet build` clean; `dotnet test PseSignalDesk.slnx` → **746 passed, 1 skipped, 747
total** (was 742+1). New: `Parse_reads_a_name_the_compiled_catalog_never_carried`,
`Parse_prefers_the_longest_listed_symbol_on_a_whitespace_row`,
`FetchAsync_never_appends_a_curated_name_the_exchange_does_not_list`,
`GetCatalogAsync_serves_the_listed_universe_rather_than_the_compiled_catalog`, and the inverted
`FetchAsync_refuses_to_rank_when_the_exchange_directory_cannot_be_read`. Frontend untouched (104/104).
Golden snapshots unmoved: the default fixtures now answer the directory URL with the curated rows.

## Session note (2026-12-01, ninth pass) — the Top 10 is picked from the whole exchange

Owner: *"we pick top 10 stocks with buy signals — no hardcoded/preselected."* Traced the selection path
before changing anything, and the answer splits in two.

**Already dynamic (proved from the store, not from intent).** All 67 stored picks carry `QuantRank`
**1–23**: each one came out of its own session's liquid 25-name candidate list —
`QuantitativeFilterService.SelectCandidates` (PHP 5M average **and** median 20-day turnover, ≥16 traded
sessions, hard-trap exclusion, horizon-adjusted `ComputeRankScore`, top 25). `SignalPipelineService
.BuildRun` iterates **only** the model's `top_10`, in the model's order, and discards a ticker outside
the candidate set, a thesis-less pick, an already-resolved prior plan and a `DAY` plan under a net R:R
of 2.0. There is **no quant top-up**: zero valid picks fails the run (`502`). Nothing in that path reads
a fixed name.

**What was hardcoded: the universe.** `FetchStocksAsync` looped `PseTickerCatalog.All` — 64 names in
`PseTickerCatalog.cs`. A liquid, trending name outside those 64 could never be shown, which is what
made the list *look* preselected.

**The change.**

- New `PseEdgeCompanyDirectory` (`Infrastructure/MarketData`): reads `GET
  https://edge.pse.com.ph/companyDirectory/search.ax?pageNo=N` — the exchange's own five-column table
  (Company Name | Stock Symbol | Sector | Subsector | Listing Date, fifty rows a page, `[Total 284]` in
  the shell) — and walks pages until one adds no new symbol. ETF rows are dropped, the whole list is
  cached twelve hours, and the fetch reports through the new `FeedSource.PseEdgeDirectory`
  (`/api/health/feeds`).
- `PseEdgeCompanyDirectory.NormalizeSector` maps the exchange's vocabulary into the desk's buckets
  (`Industrial`+`Electricity/Power` → `Utilities`, `Industrial`+`Food` → `Consumer`, `Services`+`Retail`
  → `Consumer`, `Services`+`Telecommunications` → `Telecommunications`, `Mining and Oil`+`Oil` →
  `Industrials`, SME board → `Unclassified`).
- `PseMarketDataProvider.ResolveUniverseAsync` = **directory ∪ catalog** *(superseded by the tenth pass:
  the universe is the directory only — no curated append, no catalog fallback)*, catalog entries kept for
  their aliases/disclosure phrases/curated sector (metadata only). A discovered name the catalog has never
  seen is built from the exchange row and read **Edge-first** (`ChartFetch.Missing` rather than a
  guaranteed Yahoo 404). Rollback: `MarketData:EnablePseEdgeUniverse=false`.
- Options: `EnablePseEdgeUniverse`, `PseEdgeCompanyDirectoryUrl`,
  `PseEdgeCompanyDirectoryMaxPages` (12), `PseEdgeCompanyDirectoryCacheMinutes` (720), all in
  `appsettings.json`.

**Live proof (not a fixture).** `dotnet run` on port 5237 + `POST /api/signals/run-now?horizon=DAY`:

```
PSE Edge company directory: 283 listed equity symbol(s) discovered live.
Universe for this session: 283 listed symbol(s) from the exchange directory plus 0 curated name(s) it did not list, 283 in total.
Market data for 11/27/2026 stored from yahoo-finance+pse-edge (177 tickers, 177 metrics).
```

284 listings − 1 ETF = **283 equities**; **0** catalog names missing from it (the 64 were a subset).
Of the 177 names that cleared the 200-bar gate, **116 are outside the old catalog** (`AB, ABA, ABG, ABS,
ACR, ALTER, APX, AUB, …`), and the model's live pick list named **`APX` (Apex Mining)** — a name the
catalog never carried — which then hit the desk's own `DAY` net-R:R gate. The run ended `502` because
all ten picks were discarded by that **pre-existing** gate (1.39–1.88 net R:R on a BEARISH tape, after
the model spent its 4096-token budget thinking and was retried with thinking disabled). `SignalRuns`
stayed at **7** — no book written — and only the 2026-11-27 `StockDailyMetrics` rows widened (60 → 177).

**Verification.** `dotnet build` clean; `dotnet test PseSignalDesk.slnx` → **742 passed, 1 skipped, 743
total** (21 new cases: `PseEdgeCompanyDirectoryTests` + three provider universe cases). Frontend
untouched (104/104 unchanged).

**Known, by design.** *(Superseded by the tenth pass: `/api/research/catalog` now serves the listed
universe.)* At the time, `GET /api/research/catalog` still served the 64 curated rows, so name search
covered those aliases while any listed symbol stayed researchable by ticker — search list ≠ traded
universe. A cold session now makes ~283×3 exchange calls instead of ~64×3 (absorbed by the ten-minute
per-URL cache across a session's four horizons); LLM cost is unchanged because the candidate table is
still capped at 25. `SyntheticMarketFixture` still seeds from the catalog, which is why every golden is
byte-identical.

## Session note (2026-12-01, eighth pass) — reliability verdict, re-asked after the fix

Owner asked whether the desk can now be considered a reliable trade adviser. Answered from the store
(`pse_signals.db`, opened `-readonly`) plus the source — **no code changed**, because the question is about
evidence, not about a defect.

- **The book did not move.** Still 7 runs (4 × `2026-11-25`, 3 × `2026-11-27`), 67 picks
  (49 `WATCH_ONLY`, 18 `SMALL_SIZE`, **0 `TRADE`**), 5 resolved — all `LOSS_STOP` at **−1.0R**, and only
  **3 distinct bets** (AEV ×3 horizons, AP ×2, JFC ×1). The other 62 rows are `OPEN`.
- **The stored odds are still the pre-fix ones.** Every persisted `WinProbability` (PNB MONTH `0.4883`,
  ICT YEAR `0.5241`) was computed *before* the seventh-pass `EffectiveTrials` shrinkage, so the book on
  screen overstates confidence relative to what a fresh run would now print. `BarrierStatsJson` rows are
  only recomputed at run time; the fix reaches the terminal on the next screen run, not retroactively.
- **The tape still says cash.** Both snapshots are `BEARISH`, `RecommendedCashPct = 100`, breadth above
  SMA200 `10.0%` → `8.3%`, and `PseiClose/Sma50/Sma200` are still `0.0` with `NetForeignFlowPhp` `NULL`.
- **No new forward bars.** PSE Edge's last published bar is still `2026-11-27`, so the 27 open picks from
  that session have had zero completed sessions; the endorsed YEAR pick grades around June 2027.

Verdict unchanged and restated: the desk is **reliable as software and honest as a research notebook, and
still unproven as an adviser**. The gate in `audit-2026-12-01-signal-reliability.md` §6 stands verbatim —
≥ 30 resolved endorsed picks, positive after-fee expectancy with the realized win rate inside the CI of the
printed `P(win)`, `modelTop3WinRate ≥ quantTop3WinRate`, `Brier ≤ baseline`, and backtest alpha vs the PSEi
proxy over ≥ 900 sessions. The seventh pass made the published odds honest; it did not create a track record.

## Session note (2026-12-01, seventh pass) — probability engine remediation

Two defects the sixth-pass audit named are now fixed in `ProbabilisticEdgeService`:

- **Overlapping-window pseudo-replication.** `ComputeBarrierStatistics` still sweeps every bar, but the
  empirical hit rate is now shrunk against the **effective** sample (`Trials / ForwardWindowBars`) — the
  number of non-overlapping bets the tape could have made — not the raw, 90-99%-overlapping count. Every
  `BarrierStatistics` now carries `EffectiveTrials`, and the quantitative golden snapshot was re-recorded.
  YEAR (a 126-bar window) is now correctly prior-dominant; a perfectly winning 20-trial WEEK sample shrinks
  to 0.46, not 0.76.
- **Profitable trailed stops were counted as expiries.** A break-even/EMA20/SMA50 trail that exited at a
  profit incremented both `wins` and `expiries`, inflating `ExpiryRate`. It now increments a separate
  `TrailingExits` bucket, so `targetHits + stopOuts + trailingExits + expiries == trials` and `ExpiryRate`
  only ever counts windows that never touched a barrier. Legacy `BarrierStatsJson` rows without the new
  fields deserialize with zero defaults, and a regression test pins that path.

This does not change the audit's verdict: the desk still has no resolved track record. It makes the
published odds honest about how much evidence stands behind them.

## Session note (2026-12-01, sixth pass) — reliability audit before real money

Written because the owner asked how reliable the signals are *before committing capital*. Full document:
**`memory-bank/audit-2026-12-01-signal-reliability.md`**. Verdict: not measurable yet, and two of the
measured defects are structural, not cosmetic.

- **The count is inflated by construction.** 67 picks = 31 ticker-sessions; the **18 endorsed picks are 9
  ticker-sessions = 5 distinct names (11-25) + 4 (11-27)**, and the 5 graded losses are **3 distinct bets**
  (AEV ×3 horizons, AP ×2, JFC ×1). `BPI`/`ICT`/`PNB` each appear 7 times.
- **The probability engine's effective sample size is single digits.** `ComputeBarrierStatistics` sweeps
  every bar with a fixed forward window, so `trials` are 90-99% overlapping; honest n is `bars / window` →
  **DAY ~70, WEEK ~21, MONTH ~5, YEAR ~2** for every name. Hence `PNB MONTH P(win)=0.488` → CI
  **[0.05, 0.93]**, and the best number in the record (`ICT YEAR`, EV +0.443R) → **CI [0.00, 1.00]**.
  EV's *sign* picks `SMALL_SIZE` vs `WATCH_ONLY`, so half the desk's verdicts are decided inside noise.
- **The geometry has no edge before costs.** 43,933 simulated entries over 61 names × 3 years: gross E[R]
  −0.06 to +0.08, net E[R] **−0.05 to −0.25R** at the desk's own 0.690% round trip. Required win rate
  38-40%, realized 32-37%. Friction is 0.125R per trade at a 2-ATR stop and 0.26R at 1-ATR — **stop width
  is fee efficiency**, which is the real lesson of the pre-floor 11-25 book.
- **But selection does add something**, and that is the one genuinely good finding: taking the top 3 names
  by trailing 168-bar target-hit rate returned **+0.110R vs −0.232R for the pool**, stable across 40 random
  30-name universes (mean +0.226R, sd 0.129, helped 95% of the time). The core mechanism is momentum, not
  noise-mining — thin, and measured with free close fills, but real.
- **The desk contradicts itself.** Both sessions are `BEARISH` with `RecommendedCashPct = 100` and 8-10% of
  names above SMA200, while the cards print buy bands; `TRADE` requires a non-`BEARISH` regime, so **0 of
  67 picks could ever reach the top tier**.
- **No forward tape exists.** PSE Edge's last bar is 2026-11-27, the newest run's own session — the 27 open
  picks have had zero completed sessions, and the endorsed YEAR pick grades around June 2027.

No code changed. The audit's gate (§6) is the same list `progress.md` already carries, now with a
calibration clause: the realized win rate must land **inside the CI** of the printed `P(win)`.

## Session note (2026-12-01, fifth pass) — the prompt outgrew the context window

Prompted by "can I trade from this, and can you make it more accurate?". Answered from `pse_signals.db`
(opened `-readonly`) plus the source, not from opinion. Both context numbers were set when one book's
prompt was ~8k tokens; it is now 3× that.

- **Measured** (three live books, 2026-11-27, `deepseek-v4.1-flash`, `PromptBatchSize = 1`): prompt
  **56,892 / 68,539 / 72,282 characters = 18,373 / 23,660 / 24,806 tokens** for YEAR / WEEK / MONTH.
  `NumCtx` was `16384`, so WEEK and MONTH sat 44% and 51% over the window.
- **Fixed (config only, no code):** `NumCtx` `16384 → 32768` and `SessionNumCtx` `32768 → 65536`
  (four books at ~20k tokens each share one header, so a session needs ~60–80k, not "2 × 16384").
  `NumCtx` also governs the fast-extraction call, which receives the same candidate feed.
- **Testable prediction, not yet observed:** `ModelRetryCount` was `1` on **all three** books. If part of
  that retry was a truncated contract/TASK line rather than the documented reasoning overrun, the next
  live run should record `0`. *(Superseded by the eleventh pass: the key was never missing — it sits in
  user-secrets and only loads in `Development`; a live `run-now` on 2026-12-01 recorded `ModelRetryCount 1`
  again on a thinking-overrun, so this prediction still has not been tested.)*
- **Not changed by the window fix:** `ReasoningEffort` and `NumPredict` — whether to buy a longer
  thinking trace or to stop paying for one is a cost/accuracy call, not a typo.

### Accuracy evidence read from the store

| Observation | Number |
| --- | --- |
| Picks stored | 67 — 49 `WATCH_ONLY`, 18 `SMALL_SIZE`, **0 `TRADE`** |
| Resolved | 5, **all `LOSS_STOP`, −1.0R, every one `BarsHeld = 1`** |
| Stop distance, the 5 graded picks | **0.50–1.05 ATR** against a designed 1.5 / 2.0 / 2.5 |
| Stop distance, the 27 provenance-carrying picks | **1.98–2.52 ATR** — already at the profile multiples |
| Model-vs-screen agreement | ρ = −0.006 MONTH, +0.429 WEEK, +0.503 YEAR (mean **+0.309**) |
| Trained books | DAY/WEEK/MONTH `PRIOR_FALLBACK`; YEAR active, held-out expectancy **−0.0271R** |
| 2026-11-27 inputs | PSEi level **and** its 50/200 DMA unreported (12-name proxy), net foreign flow unreported, 3 of 60 names Stage 2, 8 of 9 sectors `LAGGING` |

**Corrected diagnosis.** The five one-bar losses come from the **2026-11-25 pre-provenance run**
(`QuantRank = NULL`, empty `ModelName`) — the era before the prompt printed a `reference ATR plan` and
before the model was told to anchor to it. The 11-27 books that carry provenance already sit at
1.98–2.52 ATR, so the current pipeline was never the main offender: the bad record is **stale**, and the
rest of the ledger is **unmeasured** (`SMALL_SIZE` n=2, both losses, 16 picks still `OPEN`), not bad.

### Shipped this pass

1. **ATR stop floor.** `PseBoardLotService.ApplyAtrStopFloor(entry, stopLoss, atr14, multiplier)` returns
   a stop no closer than `AtrStopMultiplier × ATR14`, as a **minimum only** — a structure stop further
   away is returned untouched, a non-positive ATR leaves the plan as supplied, and a floor at or below
   zero is ignored. `BuildRun` applies it after `NormalizeTradePlan` and re-normalizes through the same
   DAY static-band path, logging every widening. Measured against the 27 stored picks before shipping:
   **25 unaffected, 2 repaired** (MONTH `PGOLD` 1.06 → 2.0 ATR, MONTH `CNPF` 1.01 → 2.0 ATR), **0 lost**
   to the min net R:R gate. This closes the mismatch where `ProbabilisticEdgeService` prices the hit rate
   at the profile multiples while the ticket could sit half an ATR away.
2. **Endorsed-record split on the scorecard.** `SignalScorecardDto.ActionableRecord`
   (`ActionableRecordDto`) reports the `TRADE` + `SMALL_SIZE` picks only — picks, resolved, win rate,
   average and total realized R, profit factor, forecasted count and Brier — and is **null** until an
   endorsed pick resolves, so an empty book is never shown as a 0% win rate. `VerdictBreakdownDto` gained
   its own `BrierScore`. The headline KPIs still count every pick; `ScorecardDialog` now prints the split
   above them, with the plain sentence *"If you only took the desk's own buys"*. Live values today:
   WEEK n=1 −1.0R, YEAR n=1 −1.0R, MONTH null (0 endorsed picks graded), out of 18 endorsed picks overall.

3. **Legal hardening.** `DISCLAIMER.md` §8 now disclaims accuracy/completeness/timeliness/merchantability
   by name and says plainly that no output is warranted correct and that the desk can be wrong *because
   its inputs are wrong*; a new **§10 "Assumption of risk and indemnity"** is the clause a reader actually
   accepts. `legalConsent.ts` gained the matching *"You carry the risk"* card and `CURRENT_LEGAL_VERSION`
   moved `2026-11-v2 → 2026-12-v1`, so every browser sees the gate again. `LegalDisclaimerGate`'s
   hard-coded *"Five things worth knowing"* had already drifted (six sections) and now reads
   `LEGAL_SECTIONS.length`, so it cannot drift again.

### Closed with evidence, no code change

- **The index cannot be fixed from its source.** Ten probes of the Yahoo chart endpoint for `PSEI.PS`
  return **one live bar and nothing else** at `range=1mo/3mo/5y` and `interval=1d/1wk`, and **zero bars**
  when explicit `period1/period2` are supplied; the quote itself is live and current (5,611.97). The
  single-bar answer is not the zero-volume filter — it is what the vendor serves for that symbol. So
  `ResolveIndexAsync`'s equal-weight heavyweight proxy **is** the intended design, `PseiClose`/`PseiSma50`/
  `PseiSma200` legitimately stay unreported when the quote is not session-dated, and nothing here should be
  "fixed" by inventing a level or a moving average.
- **The DQR has no public template I can verify.** `documents.pse.com.ph/DailyQuotationReport/DQR-*.pdf`
  and `edge.pse.com.ph/marketReport/` both answer `404`; the exchange exposes the report through its own
  document IDs rather than a date-addressed path, so `PseDailyQuotationUrlTemplates` stays empty. The
  supported path already exists and is wired in three places: `QuotationReportImportButton` →
  `POST /api/signals/quotation-report` applies an uploaded DQR onto a stored session and fills
  `NetForeignTodayPhp`. Foreign flow is manual-import-only, by design, until a stable URL exists.

### Session note (2026-12-01, fourth pass) — one model call prices all four horizons

Goal: stop buying the same tape, regime, breadth and macro dials four times. Slice 1 made a *stored* book
free; this slice makes an *unpriced* session one call.

- **New seam.** `IOllamaSignalSessionEngine.GenerateSessionAsync(OllamaSessionRequest) → OllamaSessionResult`
  (`Application/Interfaces`, models in `Application/Models/OllamaSessionModels.cs`). `OllamaSignalEngine`
  implements it **alongside** `IOllamaSignalEngine`; `SignalPipelineService` obtains it with
  `signalEngine as IOllamaSignalSessionEngine`, so no DI registration changed and any engine that only knows
  the single-book contract simply gets the per-book path.
- **Prompt (no extra copy of the rules).** `OllamaPromptBuilder.BuildSystemPrompt` became one
  `BuildSystemPromptCore(profiles, sessionMode)` composing from a `List<string>`: `InstitutionalDialLines`,
  `HardRuleLines` (only rules 4/7/8/14 branch) and `ResponseContractLines` are single copies used by both
  the one-book and the four-book prompt. `BuildUserPrompt` was split into `AppendMarketHeader` +
  `AppendBookState` + `AppendBookBody`; `BuildSessionUserPrompt` prints the header once and then one
  `### BOOK: <HORIZON>` section per book. **Both single-book prompts were proven byte-identical** with a
  temporary snapshot harness (`BuildSystemPrompt` ×4 horizons, `BuildUserPrompt` ×4) that was removed after
  the diff came back identical — so no stored `PromptHash` and no golden moved.
- **Schema.** `SessionResponseSchemaJson` is `public static readonly`, built from one
  `SessionBookSchemaJson` template expanded under each horizon key. **Deliberately no `$ref`**: structured
  output compiles the schema into a grammar, which does not follow references. A book's `top_10` has **no
  `minItems`** in session mode, so a book with nothing to buy can answer honestly instead of invalidating
  the other three books' call; the per-book `ResponseSchemaJson` still demands 1–10.
- **Parser.** `SignalJsonParser.ParseSession(raw, horizons)` matches book keys case-insensitively, validates
  each book with the existing contract, returns the valid books plus `"<HORIZON>: …"` errors, and exposes
  `MissingHorizons`. A session is usable as soon as one book parsed.
- **Pipeline.** `RunAsync` is now `LoadTapeAsync` → `PrepareBookAsync` → engine → `FinalizeBookAsync`
  (`SessionTape` / `PreparedBook` records). `RunAllAsync` reuses stored books, loads the tape once with
  `AllHorizons[0]` (DAY) as the disclosure fan-out horizon — identical to what the old first-book loop did —
  prepares each missing book, and hands them to `GenerateBooksAsync`, which sends one session request and
  then re-asks, one book at a time, whatever the session did not produce. **A session call that throws
  falls back to the whole per-book loop**, so batching can only save tokens, never a book.
- **Failure isolation.** Prepare failures, per-book model failures and finalize failures are collected in
  one `List<Exception>`; the surviving books are still priced and stored and **the first error is rethrown
  afterwards** (`ExceptionDispatchInfo`), so the controller's 400/502 mapping and the "retry only pays for
  the missing books" behaviour are unchanged.
- **Provenance.** `SignalRun.PromptBatchId` (`TEXT` 64, nullable) + `PromptBatchSize` (`INTEGER` default 1),
  migration `20261130113524_AddSignalPromptBatchProvenance`, exposed as
  `ModelProvenanceDto.PromptBatchId/PromptBatchSize`. `OllamaGenerationMetadata` gained the same two
  defaulted parameters, so every existing constructor call still compiles.
- **Budgets.** `OllamaCloud:SessionNumCtx` 32768, `SessionNumPredict` 8192, `SessionRequestTimeoutSeconds`
  300 (pinned in `appsettings.json`, defaults on the options). `SendChatAsync` now takes `numCtx`,
  `numPredict` and `timeoutSeconds` per call and enforces the budget with a linked
  `CancellationTokenSource`; the typed client's `Timeout` is only the outer ceiling
  (`max(request, session) + 30 s`) because one book and one four-book session need very different amounts
  of time.
- **Fast extraction.** One cheap pass per session, built from the book with the widest candidate table and
  attached to **every** book's `FAST_EXTRACTION_NOTE`. Four calls would have given back what the batch saved.
- **Scheduler.** `DailySignalSchedulerService` now uses one DI scope and `RunAllAsync(runDate, force: true)`,
  so the 15:35 stamp still regenerates the authoritative book, the fast-extraction latch covers all four
  horizons, and per-book isolation preserves the old "one bad horizon cannot block the other three".
- **Tests (+15).** 4 parser (valid / mixed-case / partial / missing), 3 prompt (market block printed once +
  a section per book, every mission + the keyed contract, the session schema), 4 engine (one call for four
  books + batch provenance + session knobs, a partial answer keeps the valid book, no book → throws, the
  screening model runs once), 4 pipeline (one batched call, session failure → four calls, a missed book is
  re-asked alone, a lone missing book is never batched).
- **Verified.** `dotnet build` **0 warnings / 0 errors**; **711 passed + 1 skipped**; frontend **104/104**;
  **no golden moved**; the single-book prompts byte-identical before/after.
- **Not done.** Real token counts (no `OLLAMA_API_KEY` here, so ~13–17k vs ~36k is still an estimate); no UI
  surface for the batch id; `PromptEvalService` still prices one book per call on purpose (it compares
  prompts, so a mixed session would compare two things at once).



## Session note (2026-11-30, third pass) — a stored book is reused; `run-all` prices the session once

Goal: stop paying for the same four-horizon ranking twice. This is slice 1 of the token-cost plan; **no
prompt changed**.

- **Idempotent pipeline.** `SignalPipelineService.RunAsync(runDate, horizon, force)` returns the book
  already stored for that `(date, horizon)` with `Reused = true` and never calls the model. The check
  runs before the market-data fetch and again after a weekend/holiday re-date, so a Saturday request
  that resolves to Friday reuses Friday's book (the tape is re-read once, the ranking is not re-bought).
  `force=true` is the deliberate regeneration; the 3-argument `RunAsync(date, horizon, ct)` keeps its
  signature and means `force=false` (every test and caller is unchanged), while the 15:35 scheduler
  passes `force: true` so a pre-close manual run cannot silence the post-close re-rank.
- **`POST /api/signals/run-all?date=…&force=false`.** New action → `RunAllAsync` loops
  `ProbabilisticEdgeService.AllHorizons` (DAY, WEEK, MONTH, YEAR) under one `DeskWorkGate` lease and one
  `MarketDataProvider.InvalidateCache()`, reusing every stored horizon, so a retry after a partial
  failure only pays for the missing books. Failures map through one `RunFailure` helper to the same
  400/502/503 as `run-now`, and the completed books stay stored.
- **Its own budget.** One `run-all` can spend four rankings while the limiter counts requests, so the
  action carries `DeskRateLimitPolicies.Session` (`Compliance:SessionRequestsPerHour`, default 6, clamp
  1–1000) — at most 24 rankings an hour — and `Program.cs` names it in the `429` detail.
  `appsettings.json` pins `6`. `run-now` stays on `Expensive`.
- **Terminal.** `signalsApi.runNow(horizon, date, force)`; the header action passes
  `force = viewingHistory`, so "Re-run This Day" still regenerates a past session while the latest
  session is not bought twice. The notice reads "Already screened…" / "N names already ranked…" when
  `reused` is true. `SignalRunDto.Reused` is a new defaulted field; the rest of the DTO is unchanged.
- **Tests (+6).** Stored book reused with zero engine/save calls; `force` regenerates; `run-all` prices
  four then reuses four; `run-all` with `force` re-prices; a re-dated request reuses the resolved book;
  the `Session` attribute tripwire in `SignalsControllerRateLimitTests`.
- **Verified.** `dotnet build` **0 warnings / 0 errors**; **696 passed + 1 skipped**; frontend
  **104/104** and `npm run build` clean; **no Golden file moved**.
- **Slice 2 (shipped later the same day).** The batching itself — one Ollama session call returning all
  four books — is the note above. It needed the two decisions this note left open, and answered both:
  (a) an EF migration adding `PromptBatchId`/`PromptBatchSize` (rather than four rows sharing a
  `PromptHash`), and (b) the scheduler moving onto `run-all`, so the four books share one DI scope and the
  fast-extraction latch covers all of them.

## Session note (2026-11-30, second pass) — the rest of the audit: every remaining finding closed

`docs/audits/audit_report.md` §3 had ten findings left after the A-01 pass. All ten are now closed, each with a test
and, where it could be observed, a live probe on a throwaway DB (`/tmp/psedesk-audit2.db`, `:5299`,
Production, stopped and deleted).

- **A-02 — headers, HSTS, no banner.** New `SecurityHeadersMiddleware` writes `nosniff`,
  `Referrer-Policy: no-referrer`, `X-Frame-Options: DENY`, a `default-src 'none'` CSP and a
  `Permissions-Policy` that grants nothing — from `Response.OnStarting`, so `Response.Clear()` in the
  guard/limiter/problem-details handler cannot drop them. `Program.cs` adds `app.UseHsts()` outside
  Development and `AddServerHeader = false`. Live: the five headers on `200`/`400`/`403`/`/health`,
  `Server:` gone.
- **A-03 — licensed reads are keyed.** `ComplianceOptions.RequireOperatorKeyOnReads` is `bool?`: unset =
  "decide by mode" (`true` when licensed, `false` when personal); `false` is the documented opt-out for
  a proxy that already authenticates per user, `true` keys even a personal desk.
  `ComplianceGuardMiddleware` now enforces on `GET`/`HEAD` too, never on `OPTIONS` (a preflight cannot
  carry a header) and never on `/health`; licensed-without-key fails closed with `503` on reads as well.
  `operatorKeyHeaders(method, key, includeOnSafeMethods)` + `signalsApi` send the key on reads whenever
  `VITE_OPERATOR_API_KEY` is set, so one build serves both postures and a blank key still adds no header.
  Live: `401` → `200` with the header, `204` preflight, `200` `/health`, `200` again with the flag
  `false`.
- **A-06 — regexes.** The five `PseEdgeDisclosureBodySource` patterns are `RegexOptions.NonBacktracking`
  (`Compiled` dropped): linear time instead of a timeout, and it covers the lazy `.*?` case.
- **A-07 — response ceiling.** `client.MaxResponseContentBufferSize = 8 MB` on the market-data typed
  client (`MarketDataResponseCeilingBytes`), so all eight `ReadAsStringAsync` reads are bounded and
  overflow lands in the existing soft-fail path.
- **A-08 — proxy caveat.** `README.md` + `PRIVACY.md` §6 say in bold that a `PersonalLocal` API must
  never sit behind a reverse proxy (the refusal reads the socket address; forwarded headers stay
  unprocessed), and that a proxy belongs in licensed mode with an explicit trusted-proxy list.
- **A-10 — band edges.** `ValidateAgainstStaticThresholds` checks all six (`stop > ceiling`,
  `target < floor` added). Its only caller logs, so nothing persisted or golden moved.
- **A-11 — calendar.** `PseTradingSessionRules.MovableHolidayYears` + `PseTradingSessionRulesTests`,
  which fails when next year (Manila clock) has no entry; `README.md`/`techContext.md` carry the
  January review line. No dates were invented.
- **A-12 — lock files.** `backend/Directory.Build.props` sets `RestorePackagesWithLockFile`; five
  `packages.lock.json` are committed and `dotnet restore --locked-mode` passes. No Central Package
  Management (direct versions were already exact).
- **A-13 — book permissions.** `HardenDatabaseFilePermissions` chmods the data source (and any existing
  `-wal`/`-shm`) to `0600` before SQLite opens it; Windows/`:memory:` skip, a failure logs. Live: the
  fresh book came out `-rw-------`.
- **A-14 — ticker shape.** `ResearchController` refuses a symbol that cannot be a PSE ticker (>10 chars,
  a character outside `[A-Z0-9&-]`, or no letter) with a `400` naming `/api/research/catalog`, before the
  fan-out. Deliberately *not* a catalog gate: research is documented as serving any PSE name, so `FOO`
  and `ict.ps` still reach the feed.
- **Verified.** `dotnet build` `0 warnings / 0 errors`; **690 passed + 1 skipped** (+21: 3 security
  headers, 8 middleware, 2 band, 4 calendar, 7 research controller, minus 3 retired theory cases);
  frontend **104/104** and `npm run build` clean; no Golden file touched.


## Session note (2026-11-30) — A-01 fixed: the portfolio API can no longer be broken by a number

`docs/audits/audit_report.md` §3/A-01 reproduced two defects from one cause (unbounded `decimal`): an absurd ticket price `500`d
inside `PseBoardLotService.NormalizeTradePlan`, and an absurd `startingCapitalPhp` was **persisted**, after which every
ordinary ticket `500`d until the capital was reset. Both are closed, with the bound in the **application service** so
the blotter and the signal paths share it.

- **Ticket levels.** `PortfolioService.NormalizeOrderPlan` rejects an entry that is not `IsTradablePrice` and any
  stop/target above `PseBoardLotService.MaximumTradablePrice` as a `PortfolioRuleViolationException`, which the
  existing controller `catch` turns into `400 "Order rejected"` naming the value. It is now the only way into
  `NormalizeTradePlan` from `GetOrderTicketAsync` and `OpenTradeAsync` — which also turns `POST /trades` with a zero
  entry from an **unhandled** `500` into a `400`.
- **Capital.** `PortfolioService.MaximumStartingCapitalPhp = 1_000_000_000` bounds `startingCapitalPhp` *and*
  `cashBalancePhp`. At the ceiling an ordinary ticket still sizes (PHP 10m risk budget at 1%); one peso over is a `400`
  that leaves the account untouched.
- **Settlement legs.** `AboveTradableCeiling` now bounds the `PATCH stop`, `POST close` and `POST trim` prices, which
  previously *settled at PHP 0* (the fee identities return zero for an unpricable price) instead of being refused.
- **Domain + calculator.** `NormalizeTradePlan` checks `normalizedEntry > MaximumTradablePrice - entryTick` **before**
  the addition (the exact overflow site) and asserts `target > entry` after the nudge loop (A-09's stall now throws);
  `OrderTicketCalculator` divides the percentage before multiplying equity and routes every `equity × fraction` through
  `ScaleOrZero` and every `pesos ÷ cost` through `SharesAffordable` (floored, saturated at `int.MaxValue`).
- **Verified.** `dotnet build` clean; **669 passed + 1 skipped** (663 + 6 new tests, no golden moved); live on
  `/tmp/psedesk-fix.db` (`:5299`, deleted): `<max>` on ticket/trade/stop/close/trim → `400`, capital `1e9` → `200` and
  `1e9+1` → `400`, an ordinary ticket at `1e9` → `200`, a real close at 190 → `200`, zero `OverflowException` logged.
- **Also in this pass:** README drift corrected (A-05: `670`/`669` counts, `MaxSnippets` 10, nine macro dials) and the
  `eval-llm` row added (A-04). Details and the status table: `docs/audits/audit_report.md` §3, §4, §7.

## Session note (2026-11-30) — full audit (`docs/audits/audit_report.md`)

A read-only audit of every controller, middleware, service, adapter and domain rule, plus a live smoke test on a
throwaway DB (`/tmp/psedesk-audit.db`, `:5299`, deleted afterwards). Findings live in **`docs/audits/audit_report.md`**;
`docs/audits/security_audit_report.md` now carries a "superseded 2026-11-30" banner because all fifteen of its findings are
accounted for (12 fully closed, 3 in part — F-01, F-09, F-12 — none open).

- **A-01 (High, reproduced) — fixed** (see the note above): unbounded `decimal` prices and capital.
- **A-02 … A-14 — all fixed in the second pass of 2026-11-30** (see the note above): headers/HSTS/banner, keyed
  licensed reads, regex timeouts, upstream body ceiling, proxy caveat, band edges, calendar tripwire, lock files,
  `0600` book, ticker shape gate. **A-04/A-05/A-09** were fixed in the first pass.
- **Verified, not assumed.** Loopback + cross-site write refusal (`403`), `10×200` then `429 Retry-After: 3600` on
  `reindex`, `lookbackDays=0` → `400`, `sessions=99` → `400`, `date=not-a-date` → `400`, `sessions/horizon` binding
  errors → `400`, no `dangerouslySetInnerHTML`/`eval` in `frontend/src`, clean tree with every `.db`/`dist` ignored.


## Session note (2026-11-30) — Phase C slice 1: the 63-session correlation haircut

A candidate whose returns duplicate a holding the desk already owns is the same bet counted twice. C1 prices that
duplication instead of trusting the sector and conglomerate caps to catch it (they cannot: `SM` and `SMPH` sit in
different sectors).

- **`PortfolioCorrelationService` (Application, pure).** Pearson ρ over the trailing **63** daily returns
  (`ReturnWindow`), requiring **≥ 20** overlapping returns (`MinimumOverlappingReturns`) or no haircut at all. Bands:
  ρ ≥ **0.85** → `0.50x`, **0.70–0.85** → `0.75x`, else `1.00x`. `BuildCloseSeries(metrics, asOfDate)` drops rows
  dated **after** the book's session and non-positive closes, so re-running an old session cannot see a price it did
  not have. `ComputeHaircut` takes the **worst positive** ρ against the open book (a negative ρ is a hedge, not a
  duplicate) and **skips a same-ticker order** — a pyramid add is one position growing, and the pyramid ladder sizes
  it. `MaxPairCorrelation` gives the worst holding-vs-holding pair for the prompt.
- **Sizing.** `OrderTicketContext.CorrelationRiskMultiplier` (+ `CorrelationRiskWarning`) sits beside
  `EventRiskMultiplier` and is multiplied into `riskFraction` **inside** the governor clamp, so it scales risk only:
  levels, verdicts, lots-per-R and every published price are untouched. Default `1m` reproduces the old ticket.
- **Wiring.** `PortfolioService.GetBookSizingSnapshotAsync` reads one `GetMetricsRangeAsync(session − 126 calendar
  days)` only when the book is non-empty, bounds it at `snapshot.TradeDate` and hands it to `BookSizingSnapshot.For`,
  which computes the haircut per candidate; a failure logs and sizes without it (never a 500 on a cash page).
- **Prompt.** `CURRENT_BOOK:` gained `book correlation: SM/SMPH 0.93` (worst open pair ≥ 0.70) via
  `PromptBookContextDto.BookMaxPairCorrelation`, with a matching rule in the system prompt. Additive and default-null,
  so a book with no stored history prints exactly what it printed before.

| Verification check | Outcome |
| --- | --- |
| `dotnet build PseSignalDesk.slnx --no-restore --disable-build-servers -m:1` | Clean (`0` warnings, `0` errors) |
| `dotnet test tests/PseSignalDesk.Tests/PseSignalDesk.Tests.csproj --no-build` | **`663` passed, `1` skipped, `0` failed** (649 + 14 new); `backtest_*.json` untouched and `quantitative_filter_metrics.json` still differs on exactly 40 `BarrierStatsJson` + 40 `EmpiricalWinRateYear` values — **the haircut moved no bytes** |
| `frontend` (`tsc --noEmit && npm test`) | `0` errors, **101/101** passed |

New tests: `PortfolioCorrelationServiceTests` (identical series ρ=1, hedge ρ=−1 is never haircut, the band theory
built from two orthogonal signals so 0.95/0.80/0.40 are the *design* correlations, worst-pair selection, thin
overlap, flat series, unknown ticker/empty book/pyramid, point-in-time `BuildCloseSeries`), an
`OrderTicketCalculatorTests` case (0.50x halves the funded risk and prints the warning), a `PortfolioServiceTests`
end-to-end case (two names with identical daily returns → ticket funded at half), and an
`OllamaPromptBuilderTests` case for the new line.


## Session note (2026-11-30) — Milestone 1 (Phase A + Phase B): Pro Risk Governance & Horizon Decision Engines

Closed the primary institutional decision-quality gaps without requiring a DB schema migration:

1. **Phase A — Risk & Execution Honesty:**
   - **PSE Conglomerate Look-Through (`PseCorporateGroupCatalog`):** Mapped 11 major PSE corporate groups (`SM Group`, `Ayala Group`, `San Miguel Group`, `Aboitiz Group`, `Gokongwei Group`, `MVP Group`, `GT Capital Group`, `Alliance Global Group`, `Villar Group`, `Filinvest Group`, `DMCI Group`), enforced 2-name / 35% exposure caps in `OrderTicketCalculator`, `BookSizingSnapshot`, `PortfolioService`, and `CURRENT_BOOK:` (`OllamaPromptBuilder`).
   - **Macro Event-Risk Throttle (`BookSizingSnapshot.ResolveEventRiskThrottle`):** Scales risk to `0.50x` (`DAY`/`WEEK`) or `0.80x` (`MONTH`) when a `HIGH`-impact macro calendar event falls within `0..2` days (`YEAR` exempt).
   - **OMS Blotter Gate Parity (`PortfolioService.OpenTradeAsync`):** Enforces hard drawdown halt, `LiveDriftStatus.HALTED`, sector count/exposure caps, conglomerate group count/exposure caps, and the 2% 20D ADV liquidity ceiling before booking a position (`400` on violation).
   - **Limit-Order Entry Expiration (`HorizonProfile.MaxEntryWaitBars` & `SignalOutcomeService.ResolveItem`):** Unfilled limit entries expire cleanly as `UNFILLED` after `1`/`3`/`5`/`10` bars (`DAY`/`WEEK`/`MONTH`/`YEAR`) instead of filling on a crash-back months later.
2. **Phase B — Horizon-Appropriate Decision Engines:**
   - **Institutional Quantitative & Edge Integration (`FundamentalEdgeContext`):** Wired stored/live PSE Edge fundamentals, peer-relative sector valuation, Form 13-1 insider activity, and 5D/20D DQR foreign-flow streaks directly into `QuantitativeFilterService.SelectCandidates` (`ComputeInstitutionalSleeve`) and `ProbabilisticEdgeService.EvaluateSetup` (`ComputeInstitutionalTilt`), across both `SignalPipelineService` and `TickerResearchService`.
   - **Horizon-Appropriate Trailing Stops (`HorizonProfile.UsesSma50Trail` & `PositionActionSignal.TRAIL_STOP_SMA50`):** Aligned `+1.5R` trailing stops across `ProbabilisticEdgeService`, `SignalOutcomeService`, `WaveTradePlanCalculator`, `PortfolioService`, `BacktestService`, `MoneyManagerTrainingService`, and the React terminal (`EMA20` for `DAY`/`WEEK`, `SMA50` for `MONTH`/`YEAR`).

| Verification check | Outcome |
| --- | --- |
| `dotnet build PseSignalDesk.slnx --no-restore --disable-build-servers -m:1` | Clean (`0` warnings, `0` errors) |
| `dotnet test tests/PseSignalDesk.Tests/PseSignalDesk.Tests.csproj --no-build` | `649` passed, `1` skipped (`Benchmark_reports_elapsed_time_and_allocations`), `0` failed; `backtest_DAY/WEEK/MONTH/YEAR.json` unchanged; `quantitative_filter_metrics.json` differs on exactly 40 `BarrierStatsJson` + 40 `EmpiricalWinRateYear` values (`YEAR` `SMA50` trail) |
| `frontend` (`./node_modules/.bin/tsc --noEmit && npm test && npm run build`) | `0` errors, `101/101` passed, Vite build clean (`230ms`, `139 modules`) |

**Post-walkthrough review (2026-11-30, same day).** Every Phase A/B claim was re-checked against the source and
reproduced locally: build `0 warnings / 0 errors`, backend **649 passed + 1 skipped + 0 failed**, frontend
**101/101** with `tsc` clean, and only `quantitative_filter_metrics.json` dirty in `Golden/` (all four
`backtest_*.json` untouched). The review found the code correct and the memory bank stale, so `systemPatterns.md`
(new Milestone 1 section + three corrected tilt/trail lines), `techContext.md` (612 → 649), `progress.md` (snapshot,
counts, Milestone 1 section), `projectbrief.md` (561 → 649, 90 → 101) and `productContext.md`
(`TRAIL_STOP_SMA50`) were reconciled, and the ranking seam was closed:
`QuantitativeFilterService.ComputeRankScore(metric, profile, ctx)` is now the single composite behind
`SelectCandidates`, `SelectDisclosureFanout` (it takes the same optional context, so a sleeve promotion cannot skip
the per-company trap screen), the filing-body top-10 and `MarketDataMapper.ToCandidate`; the pipeline builds one
context per candidate and reuses it for `SetupEdgeRequest`, and the filing-body ranking moved after the insider and
foreign-flow lookups its sleeve reads. `ctx == null` reproduces the old score byte-for-byte — **no golden moved** —
and four tests pin the equivalence, the sleeve addition + clamp, fan-out/candidate agreement and the prompt's
printed score.

One nuance worth keeping: the fan-out's context is loaded **before** disclosure enrichment (its ordering must not
depend on the filings it exists to fetch), so its foreign-streak input can be one session older than the ranking
context loaded after today's metrics are persisted. It orders one bounded fetch and never prices anything.

Recorded decisions from that review: the event-risk throttle measures `DaysUntil` from the **stored session's own
date** (a book with no fresh session throttles against the date it was sized from); the institutional sleeve
**ranks** while the institutional tilt **prices** — the same evidence is intentionally used twice and must not be
"de-duplicated" into one path; and `PseCorporateGroupCatalog` ownership (`GLO` Ayala, `CBC` SM) is asserted from
public control structure, not derived from a feed.

## Phase C plan (proposed 2026-11-30; C1 shipped, C2–C4 open) — portfolio construction & capital discipline

Five shippable slices, in this order. C1–C3 need **no migration** and must leave every golden byte-identical;
C4a/C4b are additive migrations with defaults that preserve today's books.

1. ~~**C1 — 63-session correlation haircut.**~~ **Shipped 2026-11-30** — see the session note above. Landed as
   `PortfolioCorrelationService` (Pearson, 63 returns, ≥ 20 overlap), `OrderTicketContext.CorrelationRiskMultiplier`
   inside the governor clamp, per-candidate `BookSizingSnapshot.For` from one point-in-time range read, and the
   `CURRENT_BOOK:` `book correlation:` line. Goldens byte-identical.
2. **C2 — beta-adjusted net exposure.** `StockDailyMetric.Beta252d` is already computed per ticker, so this is
   arithmetic, not ingestion: `NetBetaVsPsei = Σ (buyCost/equity × β)` with unreported names counted and reported.
   New fields on `PortfolioSummaryDto` plus a `CURRENT_BOOK:` line. Advisory band only — never a gate, never a price.
3. **C3 — weakest-holding swap analyzer.** Pure function over today's ranked candidates (via `ComputeRankScore`) and
   the open book: propose a swap only when `candidateRank − heldRank ≥ threshold`, the held name is not ≥ +1R
   (don't churn winners) and the candidate still has group/sector room. Read-only endpoint + a `CURRENT_BOOK:` line;
   it never trades and never resizes.
4. **C4a — per-horizon capital sleeves (migration).** Four sleeve percentages on `PortfolioAccount`, defaulted to
   100% so an existing book is unchanged; `BookSizingSnapshot` divides the sleeve's equity budget by horizon and
   `PortfolioService.OpenTradeAsync` rejects a trade that would exceed it (`400`, like the other OMS gates).
5. **C4b — cash-dividend ledger (migration).** Persist the already-parsed `StockDividendEvent(ExDate,
   AmountPerShare)` rows and add an idempotent `PortfolioDividend` credit keyed by `(Ticker, ExDate)`: gross, 10%
   final withholding, net, credited only for shares held through the ex-date. Expose `GET /api/portfolio/dividends`
   and fold the received amount into the summary. Two additive tables in one migration.

Deferred (Phase D): Pillar 1B split/stock-dividend quarantine, live `eval-llm` / `PromptEvalService` benchmark.

## Session note (2026-11-29) — LLM Decision-Quality Upgrade

Upgraded Ollama Cloud context engineering and structured reasoning (no DB schema change, Golden snapshots byte-identical):

1. **Peer-relative valuation (`FundamentalValuationCalculator.ComputePeerValuationByTicker`):**
   - `SignalPipelineService` loads stored fundamentals across the broader `horizonMetrics` sector universe to compute same-sector medians (positive P/E, P/B, and ROE) and injects `% vs median` + `DISCOUNT`/`INLINE`/`PREMIUM` tags directly into each candidate's `fundamentals:` line.
2. **Material PSE Edge filing body extractor (`PseEdgeDisclosureBodySource`):**
   - Fetches plain-text excerpts from material catalyst filings (`FORM_17Q`, `FORM_17A`, `FORM_17C`, `DIVIDEND`, `SHARE_BUYBACK`, `SRO`, `FOO`, `TENDER_OFFER`, `INDEX_REBALANCE`) for the top 10 screened candidates (24h cached, bounded at `MaxDisclosureBodiesPerRun = 10` / `MaxDisclosureBodyExcerptsPerTicker = 2`), feeding `<untrusted_data>` fenced excerpts to both `BuildFastExtractionPrompt` and `BuildUserPrompt`.
3. **Live book awareness (`BookSizingSnapshot.ToPromptContext` -> `CURRENT_BOOK:`):**
   - Surfaces book equity, cash %, open heat vs. cap, drawdown posture, live drift, open positions (`weight %`, unrealized R, pyramid count), and sector cap utilization.
4. **Episodic winner + stop-out reflection (`SignalOutcomeService.BuildDeskMemoryAsync`):**
   - Extends `DeskMemorySummary` with `RecentWinners` (top 3 positive-R wins + prior `Thesis`) and enriches `RecentStopOuts` with fenced prior `Thesis` and `BearCase`.
5. **Bear-first anti-anchoring schema (`OllamaPromptBuilder.ResponseSchemaJson` & `BuildSystemPrompt`):**
   - Orders `bear_case` ahead of `conviction_score` in the JSON contract and instructs the model to write downside invalidation before assigning conviction.

| Verification check | Outcome |
| --- | --- |
| `dotnet build PseSignalDesk.slnx --no-restore --disable-build-servers -m:1` | Clean (`0` warnings, `0` errors) |
| `dotnet test tests/PseSignalDesk.Tests/PseSignalDesk.Tests.csproj --no-build` | `612` passed, `1` skipped (`Benchmark_reports_elapsed_time_and_allocations`), `0` failed; Golden snapshots byte-identical |
| `frontend` (`./node_modules/.bin/tsc --noEmit && npm test && npm run build`) | `0` errors, `100/100` passed, Vite build clean (`237ms`, `139 modules`) |

## Session note (2026-11-29) — Phases 2 & 3 (Tier 4/3 Research Vault + Scoped RAG + Tier 2 Comps Screener)

1. **Tier 4/3 — Point-in-Time Ticker Research Vault & Scoped Knowledge Uploads:**
   - Added `TickerResearchNote` entity (`CHANNEL_CHECK`, `EARNINGS_QA`, `MANAGEMENT_CALL`, `OPERATIONAL_KPI`, `THESIS_MEMO` + `BULLISH`/`NEUTRAL`/`BEARISH` conviction + optional `KpiSummary` and `SourceAttribution`), indexed on `(Ticker, AsOfDate)` in `20261129033402_AddTickerResearchVaultAndScopedKnowledge`.
   - Added `GET/POST/PUT/DELETE /api/research/notes` with `confirmNoMnpi=true` gate (`400` otherwise) and point-in-time `AsOfDate <= runDate` scoping across `SignalPipelineService`, `TickerResearchService`, `SignalsController`, `ScreenerService`, and `<untrusted_data>` fenced `vault notes:` prompt blocks in `OllamaPromptBuilder`.
   - Extended `KnowledgeDocument` and `KnowledgeChunk` with `TickersCsv`; `KnowledgeController.Upload` accepts optional `tickers` CSV, and `SqliteKnowledgeService.Fuse` boosts matching ticker uploads (`+0.018`) while slightly penalizing mismatched single-ticker docs (`-0.010`).
2. **Tier 2 — Interactive Valuation & Factor Comps Screener (`ScreenerService` + `CompsScreenerDialog`):**
   - `GET /api/research/screener?date=…&horizon=WEEK` computes per-sector peer medians (P/E, P/B, ROE, dividend yield, RS63d, turnover), sector-relative percentage deltas & `DISCOUNT`/`INLINE`/`PREMIUM`/`UNREPORTED` tags, and joins Form 13-1 insiders, DQR 5D/20D foreign streaks, trap flags, and Vault note counts.
   - Added pure preset/sorting library `screenerFilters.ts` (`all_liquid`, `quality_value`, `insider_buying`, `foreign_accum`, `high_yield`, `momentum_leaders`), `CompsScreenerDialog.tsx` (`C` shortcut + More menu), `TickerResearchVaultPanel.tsx` embedded in both `TickerDetailDialog.tsx` and `ResearchDialog.tsx`, and ticker scoping in `KnowledgeBaseDialog.tsx`.

| Verification check | Outcome |
| --- | --- |
| `dotnet build PseSignalDesk.slnx --no-restore --disable-build-servers -m:1` | Clean (`0` warnings, `0` errors) |
| `dotnet test tests/PseSignalDesk.Tests/PseSignalDesk.Tests.csproj --no-build` | `607` passed, `1` skipped (`Benchmark_reports_elapsed_time_and_allocations`), `0` failed; Golden snapshots byte-identical |
| `frontend` (`./node_modules/.bin/tsc --noEmit && npm test && npm run build`) | `0` errors, `100/100` passed (`screenerFilters.test.ts` + updated `shortcuts.test.ts`), Vite build clean (`232ms`, `139 modules`) |
| Live `:5299` smoke on temp copy `/tmp/pse_signals_phase23_smoke.db` | Vault MNPI gate (`400`), note create/list/update/delete (`201`/`200`/`200`/`204`), `GET /api/research/screener` (`2026-11-27`, `61` rows, `9` sectors, confirming `2026-11-28` note stays excluded from `2026-11-27` session), scoped knowledge upload `tickers=ICT,BDO` + delete (`201`/`204`); `:5299` stopped cleanly |

## Session note (2026-11-29) — Phase 1 Institutional Research Stack (Tier 1 + Tier 5)

Implemented and verified Phase 1 of adapting the 5-tier institutional money-manager stack to PSEDesk's live-only PSE architecture:

1. **Tier 1 — Deep PSE Edge Fundamentals & Valuation (`PseEdgeFundamentalsSource` + `FundamentalValuationCalculator`):**
   - Added dedicated `StockFundamentalSnapshots` table (keeping `StockDailyMetric` untouched so all Golden snapshots stay byte-identical).
   - Reads share structure (`stockData.do` reusing `edge-company:{cmpy_id}`) and Annual/Quarterly BS+IS (`financial_reports_view.do` cached 12h), with **per-section unit scaling** (`ParseCurrenciesAndScales` handles live `ICT` reporting Annual in bare `US Dollar` and Quarterly in `US Dollar in Thousands`), USD->PHP conversion via session `UsdPhp`, and a strict **consecutive-year TTM EPS guard** (`QuarterlyPeriodEnd.Year == AnnualPeriodEnd.Year + 1` — refuses to fabricate `JFC` TTM EPS from 2023 Annual + 2026 Q3).
2. **Tier 1 — Form 13-1 Insider Shareholdings (`PseEdgeInsiderSource` + `PseDisclosureClassifier`):**
   - Fixed `PseDisclosureClassifier` to classify `"Change in Shareholdings of Directors and Principal Officers"` / `"13-1"` as `DisclosureCategory.FORM_13_1`, captured `EdgeNo` from `openPopup(...)` in `PseEdgeDisclosureSource`, and wired `PseMarketDataProvider.FetchSingleStockAsync` to use per-company disclosures (`_companyDisclosures.FetchAsync`) with market-wide fallback.
   - Added `InsiderTransactions` table keyed uniquely by `(EdgeNo, RowOrdinal)`, parsing `openDiscViewer.do` -> `downloadHtml.do` in parallel (common shares only; skips preferred series), summarized into 30D/90D net buying/selling (`NET_BUYING` / `NET_SELLING` / `MIXED` / `NONE`).
3. **Tier 5 — Foreign Flow Streaks, Expanded Macro Dials & Event Calendar:**
   - Added `ComputeForeignFlowStreak` (5D/20D cumulative DQR flow, signed buy/sell streak days, % of 20D turnover; `null` when unreported).
   - Added 12 nullable macro columns to `DailyMarketSnapshots` (`DX-Y.NYB`, `^VIX`, `^IRX`, `10Y-3M` spread bps, `EMB`, `GC=F`, `HG=F`).
   - Added `MacroCalendarEvents` table, `MacroCalendarInitializer` (9 baseline BSP/FOMC/CPI/GDP/PSEi/MSCI dates), and `GET/POST/DELETE /api/signals/macro-calendar` (`409` on built-in deletion).
4. **Prompt, Pipeline & Frontend Terminal:**
   - Updated `OllamaPromptBuilder` (expanded `CROSS-ASSET:`, `UPCOMING_MACRO_EVENTS:` with `<untrusted_data>` fencing, candidate `fundamentals:`, `insiders (30d/90d):` fenced, and `foreign streak:`), `SignalPipelineService`, `TickerResearchService`, and `SignalsController`.
   - Updated `frontend` (`types/signals.ts`, `api/signalsApi.ts`, `plainAdvice.ts`, `RegimeStrip.tsx`, `MarketDirectionHero.tsx`, new shared `InstitutionalSnapshotPanels.tsx`, `TickerDetailDialog.tsx`, `ResearchDialog.tsx`).

| Verification check | Outcome |
| --- | --- |
| `dotnet build PseSignalDesk.slnx --no-restore --disable-build-servers -m:1` | Clean (`0` warnings, `0` errors) |
| `dotnet test tests/PseSignalDesk.Tests/PseSignalDesk.Tests.csproj --no-build` | `601` passed, `1` skipped (`Benchmark_reports_elapsed_time_and_allocations`), `0` failed; Golden snapshots byte-identical |
| `frontend` (`./node_modules/.bin/tsc --noEmit && npm test && npm run build`) | `0` errors, `97/97` passed, Vite build clean (`219ms`) |
| Live `:5299` smoke on temp copy `/tmp/pse_signals_tier15_smoke.db` | `ICT` (`P/E 22.39, P/B 9.34, ROE 48.17%, USD`), `JFC` (`P/E null, P/B 2.14, NET_SELLING -14.27M`), `BDO` (`P/E 7.42, P/B 0.98, ROE 13.1%, NET_BUYING +12.56M`), `SM` (`P/E 7.42, P/B 0.97, ROE 12.43%`); `PseEdgeDisclosures Ok`, `PseEdgeFundamentals Ok`, `PseEdgeInsiders Ok`; `9` macro events + `409`/`201`/`204` CRUD verified; `:5299` stopped cleanly |

## Session note (2026-11-29) — Forecast accuracy, calibration, and ledger/backtest/LLM parity

Completed the multi-phase accuracy overhaul across the regime scorer, empirical barrier priors, logistic + expected-R money manager, backtest/outcome parity, and prompt/ranking pipeline:

1. **Proxy index trend pillar (eliminated permanent 0/20 bias when PSEi OHLCV is unavailable):**
   - Added `IndexVsSma50Pct`, `IndexVsSma200Pct`, `IndexSma50VsSma200Pct` on `DailyMarketSnapshot` and `MarketDataBatch`.
   - `PseMarketDataProvider.ComputeIndexRegime` now computes scale-free trend ratios from the heavyweight liquid proxy without writing synthetic PSEi index levels (`PseiSma50`/`PseiSma200` remain `0`), and `MarketDirectionService.ScoreIndexTrend` falls back to those ratios cleanly.
   - Added EF Core migration `20261128133534_AddForecastAccuracyAndProxyTrend`.
2. **Horizon-aware empirical barriers, calibrated priors, and cached snapshot restoration:**
   - Replaced the fixed `0.42m` prior in `ProbabilisticEdgeService` with `NeutralPriorWinRateFor(SignalHorizon)`, tightened barrier labeling (`Sma200 > 0`, `AtrPct >= 1%`, effective slippage-inclusive fee rate, `+1R` break-even ratchet and `+1.5R` `EMA20` trail), added single-pass O(n) `ComputeHorizonBarrierStatistics`, and persisted `StockDailyMetric.BarrierStatsJson` so cached same-day runs restore barrier payoff distributions.
   - Bounded cumulative structural tilts to `[-0.14m, +0.10m]`, separated payoff pricing (`BarrierStatistics` or model `ConditionalAvgWinR`/`ConditionalAvgLossR` fallback), and blended logistic EV with the Ridge `ExpectedR` head (when promoted).
3. **18-feature money manager, collinear pruning, unweighted probability calibration, and 3-fold expanding purged CV:**
   - Extended `TrainedModelFeatures` from 14 to 18 (`dist_from_sma150_pct`, `market_breadth_above_sma50_pct`, `index_realized_vol_20d_pct`, `sector_composite_score`) fed by a causal `BuildCausalDailyContext` series in `MoneyManagerTrainingService`.
   - Auto-pruned near-constant, minority-class `< 25`, and `|r| >= 0.95` collinear features (`above_sma_150` drops cleanly to weight `0`), removed `|RealizedR|` distortion from logistic sample weights (keeping `1/sqrt(cluster)`), separated full `Intercept` calibration from `±6pp` `FeatureLogOdds` tilt in `LearnedEdgeModel.ResidualTilt`, added `LogisticModelTrainer.FitRidge` for winsorized expected-R prediction, and switched fits `>= 240` trials to 3 expanding chronological purged CV folds with ECE (`ExpectedCalibrationError`) and `PolicyExpectancyR`.
4. **Outcome grading, backtest parity, and server-edge LLM alignment:**
   - `SignalOutcomeService.ResolveItem` now executes the `+1R` break-even ratchet and `+1.5R` `EMA20` trail.
   - `BacktestService` retains entries in the final `ForwardWindowBars` sessions (excluded from walk-forward training until resolved), ranks daily candidates by `HorizonScore`, and upgrades `WalkForwardEdge.Refit` to purged 75/25 OOS validation with collinear pruning and conditional payoff EV.
   - `SignalPipelineService` computes server edge pre-prompt (`ServerWinProbability`, `ServerExpectedValueR`, `ServerEdgeVerdict`) surfaced by `OllamaPromptBuilder`, and stably orders `BuildRun` picks by `EdgeVerdict` tier (`TRADE` -> `SMALL_SIZE` -> `WATCH_ONLY`) while keeping LLM relative order inside each tier.

| Verification check | Outcome |
| --- | --- |
| `dotnet build PseSignalDesk.slnx` | Clean (`0` warnings, `0` errors) |
| `dotnet test` (goldens updated via `PSEDESK_UPDATE_GOLDEN=1`) | `587` passed, `1` skipped (`Benchmark_reports_elapsed_time_and_allocations`), `0` failed |
| `frontend` (`tsc --noEmit && npm test && npm run build`) | `0` errors, `93/93` passed, `vite build` clean |
| `POST /api/signals/train-all` + `backtest` on temp copy `/tmp/pse_signals_verify.db` | Migration succeeded; `DAY`/`WEEK`/`MONTH` held-out Brier improved (`0.2099`/`0.2335`/`0.2319` vs pre-change `0.2235`/`0.2352`/`0.2415`); `MONTH` `PolicyExpectancyR +0.5804R`; `YEAR` 3-fold CV exposed historical instability (`PRIOR_FALLBACK`); `above_sma_150` weight = `0` on all 4 horizons; operator DB untouched |

## Session note (2026-11-28) — the palette is automatic now (the light/dark switch is gone)

The header's `Light | Dark` segmented switch was removed at the operator's request: the terminal now picks its
palette from **the reader's local clock** — light from **06:00 until 18:00**, dark from 18:00 until 06:00 — with
no toggle, no stored preference and no `prefers-color-scheme` fallback.

**What changed** (5 TypeScript source files, `index.html` and 1 new test file)

1. `frontend/src/lib/theme.ts` — the policy is now pure and testable: `themeForTime(now)` returns `light` on
   `[LIGHT_START_HOUR, LIGHT_END_HOUR)` and `dark` otherwise, `millisecondsUntilThemeChange(now)` returns the
   distance to the next 06:00/18:00 boundary, and `useAutomaticTheme()` paints `data-theme` (plus the
   `theme-color` meta), re-arms a `setTimeout` to that boundary with 1 s of slack and re-syncs on
   `visibilitychange` because a background tab throttles timers. `THEME_STORAGE_KEY`, `readStoredTheme`,
   `storeTheme`, `preferredTheme`, `isThemeMode` and the old `useTheme` tuple are deleted.
2. `frontend/index.html` — the dependency-free pre-paint script computes the same 06/18 boundary from
   `new Date().getHours()` so the first frame is already correct, and deletes the retired `psedesk.theme` key.
   The two boundaries are deliberately duplicated there; both copies must change together.
3. `frontend/src/components/TerminalHeader.tsx` — `ThemeSwitch`, the ☀/☾ glyph option and the `theme` /
   `onThemeChange` props are removed from the desktop row and the phone "Desk controls" sheet; the sheet copy
   no longer promises a theme control.
4. `frontend/src/App.tsx` — calls `useAutomaticTheme()` for the side effect and no longer threads a theme value;
   the `toggle-theme` shortcut branch is gone.
5. `frontend/src/lib/shortcuts.ts` and its test — `L` / `toggle-theme` is retired (the test now pins that `L`
   resolves to `null`, so a stale binding cannot come back invisibly).
6. `frontend/src/lib/legalConsent.ts` — the "Your data" card now says the browser keeps only the acceptance flag
   and the view mode. `CURRENT_LEGAL_VERSION` stays `2026-11-v2`: the notice discloses **less** storage, so no
   re-prompt is warranted.

| Command / probe | Result |
| --- | --- |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 135 modules transformed`, `✓ built in 208ms` |
| `cd frontend && npm test` | `ℹ tests 93 · ℹ pass 93 · ℹ fail 0` (90 → 93) |
| `grep -c 'Light / dark\\|toggle-theme\\|Colour theme' dist/assets/*.js` | all zero — the control's strings are absent from the bundle |
| headless Chrome, served `dist/`, 21:00 host clock, legal gate seeded | `data-theme="dark"`, `theme-color #05080d`, `[aria-label="Colour theme"]` → none, no ☀/☾ in the header, `psedesk.theme` → `null` (the pre-paint script deleted the seeded stale key) |
| same page, `Emulation.setTimezoneOverride: America/New_York` (08:00), reloaded | `data-theme="light"`, `theme-color #f3f6fb`, still no switch, stale key still `null` |

**Decision recorded**: time-of-day is read from the browser's local clock, not the exchange clock. The desk is a
personal PH-research notebook but may be read from any timezone, and "daytime where the reader is" is the
behaviour the operator asked for; 06:00–18:00 is the single pair of constants (`LIGHT_START_HOUR` /
`LIGHT_END_HOUR`) that changes it. A stale `psedesk.theme` is deleted rather than ignored so the privacy card
stays literally true.

## Session note (2026-11-28) — scrollbars rest invisible and appear on hover

The desk drew every bar all the time: `.scroll-x` painted a 6px `--color-line` thumb whether or not the reader
was near the surface, so each wide Pro table, the ledger, the replay and the horizon rail sat inside a
permanent grey gutter, and a Windows dialog reserved a full-width bar down its edge. The request was literal —
show the scroller only while it is hovered.

**What changed** (2 files; CSS plus one class swap)

1. `frontend/src/index.css` — `.scroll-x:not(.no-scrollbar)` and the new `.scroll-y` keep
   `scrollbar-width: thin` and a **transparent** thumb by default; inside `@media (hover: hover)` the thumb
   colour flips from `transparent` to `var(--color-line)` on `:hover` and `:focus-visible`. The gutter stays
   reserved (thin width + transparent thumb; WebKit `::-webkit-scrollbar` stays 6px), so revealing the bar
   never reflows the columns under it. `:focus-within` was deliberately not used: Radix moves focus into a
   dialog on open, which would have made every sheet's bar permanently visible. `hover: none` / coarse
   pointers keep the always-thin bar because a finger cannot hover, and `.no-scrollbar` chip rails stay
   bar-less (`:not()` still arbitrates the two utilities).
2. `frontend/src/components/ui/Dialog.tsx` — the sheet's `overflow-y-auto overscroll-contain` became
   `.scroll-y`, the vertical twin (`overflow-y: auto`, `overscroll-behavior-y: contain`, momentum, 6px bar on
   the same hover rule). `.dialog-sheet` (motion/layout) is untouched.

| Command / probe | Result |
| --- | --- |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 201ms`; CSS `index-DCPZaEnS.css` 62.86 kB |
| `cd frontend && npm test` | `ℹ tests 90 · ℹ pass 90 · ℹ fail 0` |
| built-CSS grep | `.scroll-y{…}` and `@media (hover:hover){…scrollbar-color:transparent transparent…}` emitted; `scroll-y` present in the dialog chunk |
| headless Chrome 900×700 + stdlib CDP (`/tmp/scroll-probe.html`) | `hover: hover` true; thumb at rest `rgba(0, 0, 0, 0)` with `scrollbar-color` transparent; after `Input.dispatchMouseEvent` onto the rail the thumb is `rgb(30, 45, 61)` = `--color-line`; same flip on the `.scroll-y` sheet |
| `.no-scrollbar` probe | `scrollbar-width: none`, `::-webkit-scrollbar { display: none }` — chip rails still hide their bar |
| computed layout probe | `.scroll-x` / `.scroll-y` report `scrollbar-width: thin` and a 6px WebKit bar in both states — hover changes colour only |

**Decision recorded**: the reveal is a **colour** change, never a width change, so hovering a 14-column table
cannot shift it by 6px; and the rule is opt-in (`.scroll-x` / `.scroll-y`), not a global `*::-webkit-scrollbar`,
so the body's own page scrollbar and the tab rail keep their current behaviour.

## Session note (2026-11-28) — the sizer card's padding token, and a silently dropped utility

The rendered `RiskSizerBar` markup carried `class="… p-3.5.5"` and its odds bar and tiles sat flush against the
card border inside `TickerDetailDialog`. `p-3.5.5` is not a step on Tailwind's spacing scale, `cn()` is a plain
joiner that validates nothing, and Tailwind emits no rule for an unknown step — so the token reached the DOM and
produced zero CSS (it is in the bundle text but there is no `.p-3.5.5` rule in the sheet).

| Command | Result |
| --- | --- |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 225ms`; CSS hash unchanged (`index-C24awTrx.css`) — `p-3` was already emitted for other cards |
| `cd frontend && npm test` | `ℹ tests 90 · ℹ pass 90 · ℹ fail 0` |
| `grep -rn 'p-3\.5\.5' frontend/src frontend/dist` | no match |
| css probe (`dist/assets/index-*.css`) | `.p-3{padding:calc(var(--spacing) * 3)}` present; `.text-fg-subtle` emits after `.text-fg`, so the subtle override was already winning |

**What changed** (`frontend/src/components/RiskSizerBar.tsx`, 1 file)

1. Both `<section>` wrappers — the pre-ledger notice and the live card — now use `p-3`, the padding every sibling
   `rounded-xl border border-line/70 bg-ink-850/60` card uses in `TickerDetailDialog`, `ScorecardDialog` and
   `PortfolioDialog`.
2. The `Risk-sized` tile passes `tone={shares > 0 ? undefined : 'text-fg-subtle'}` instead of `'text-fg'`, so the
   rendered class list no longer repeats `text-fg text-fg` (`SizerTile`'s base class already sets it).

**Decision recorded**

- **A malformed utility fails silently; there is no guard.** `cn()` joins strings, so an unknown class costs a
  missing style, never a build error. The visual regression is the only detector today — a class-token check
  would be new tooling, so it was not added for a one-character typo.

## Session note (2026-11-28) — the refit, and a dividend column that cannot learn yet

Executing step 1 of the previous note (`POST /api/signals/train-all`, then decide the ±12pp widening **from the
numbers**). The refit ran on the real `pse_signals.db` — nothing was listening on `:5236` or `:5299` — and the
measurement exposed a problem that had to be fixed before its numbers meant anything: the trailing-dividend
column came back **inert** (weight `0`, stats `mean 0 / scale 1`) on all four books, even though the dividend
feed reported 50 successes in that very run.

| Command / probe | Result |
| --- | --- |
| `cd backend && dotnet build PseSignalDesk.slnx --nologo -v q` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `dotnet test tests/PseSignalDesk.Tests/PseSignalDesk.Tests.csproj --nologo -v q` | `Passed! - Failed: 0, Passed: 578, Skipped: 1, Total: 579` (9 s) — 577 → 578, **+1** |
| `POST /api/signals/train-all` on `:5299` (real DB, stopped after) | **200** in **39–41 s**; four books, **14 weights each** |
| `GET /api/health/feeds` during the refit | `Ok 2026-11-27` — `PseEdgeDividends Ok 50/14/0`, `PseEdgeHistory Ok 76/0/0`, `YahooCharts Ok 5/76/0` |
| instrumented run (temporary log, then removed) | `stocks 61, withDividends 47`; `metrics 7038, withYield 371`, first `ICT 2026-06-15 1.88%` → the *metric* has yields, the *fit* never sees them |
| live depth probe of the dividends table (`/tmp/probe_dividend_depth.py`) | oldest ex-date anywhere: **`Dec 5 2025`** (GLO), `Dec 16 2025` (JFC), `Apr 16 2026` (TEL), `Dec 29 2025` (BDO) |
| regression bite check | with the floor temporarily reverted to the old `< 2` rule the new test **fails** (`Failed: 1`) |
| `lsof -ti :5299` | empty — operator's instance and DB untouched |

**Before → after** (stored fits; `PRIOR_FALLBACK` cannot price)

| Horizon | Brier before → after | Log-loss before → after | Status |
| --- | --- | --- | --- |
| DAY | `0.22911` → **`0.22346`** (baseline `0.22984`) | `0.65180` → `0.63868` | `PRIOR_FALLBACK` → `PRIOR_FALLBACK` |
| WEEK | `0.24912` → **`0.23518`** (`0.23863`) | `0.69303` → `0.66301` | `PRIOR_FALLBACK` → `PRIOR_FALLBACK` |
| MONTH | `0.25016` → **`0.24155`** (`0.24254`) | `0.69435` → `0.67630` | `LEARNED` → **`PRIOR_FALLBACK`** |
| YEAR | `0.23733` → **`0.23138`** (`0.23569`) | `0.66832` → `0.65538` | `LEARNED` → `LEARNED` |

**What changed**

1. **`MoneyManagerTrainingService.MinimumFeatureObservations = 25`** — `FitFeatureStats` now returns the
   per-column observation count; a column under the floor keeps a neutral mean (`0`) and unit scale, is zeroed
   in the design matrix for **both** slices, and is stored with weight `0`. `Standardize` takes the mask.
2. **`Fit_gives_no_weight_to_a_factor_the_training_slice_barely_observed`** — four in-slice declarations of
   `±100` in a 200-trade tape yield weight `0` / stats `(0, 1)`, while a fully reported column keeps its fitted
   mean. Verified to fail under the old rule.

**Decisions recorded**

- **The dividend column is inert, and that is correct.** The exchange's dividends table lists only about a year
  of ex-dates, and the 70% training slice ends `2025-03-03`, so no training trade can observe a trailing yield.
  Live dividend influence stays with the **structural** tilt in `ProbabilisticEdgeService`; the learned column
  starts pricing when the training slice itself reaches December 2025. Nothing was faked to make it learn.
- **The ±12pp widening does not ship.** All four Brier scores improved, but the funded-policy expectancy gate
  still fails on DAY/WEEK/MONTH, and `MONTH` was demoted from `LEARNED` (its old `0.25016` row predated the
  `< 0.25` gate). A wider tilt bound only `YEAR` could use would be manufacturing confidence.
- **Coverage is a gate, not a hope.** Any factor seen in fewer than 25 training trades is weightless by
  construction, so a short feed history can never silently become a coefficient.

**Next**

1. Revisit the ±12pp widening only when more than one book clears the funded-policy expectancy gate; the weekly
   scheduler refit will pick up the deeper dividend history by itself.
2. Inspect the golden diff after a future refit — none today: the goldens are JSON replays and never read
   `pse_signals.db` (all four still match).
3. Pillar 3 only after label/ledger parity is settled (`ComputeRecommendedTrimShares` can return **0**, and a
   half-banked target inflates `ValidationWinRate`, which `LiveDriftPolicy` throttles against).
4. Pillar 1B (`CorporateActionAdjuster`) still needs a terminal `CORPORATE_ACTION` outcome rule; the dividends
   feed cannot supply a ratio (cash only).

## Session note (2026-11-28) — dividend truth (Pillar 1A) and entry geometry (Pillar 2A)

The four-pillar plan ("capital preservation → long-horizon PSE wealth compounding") was reviewed against
the source and the live tape; this pass ships the two slices that no open decision blocked. **Split
adjustment, the ±12pp tilt widening, Pillar 3 and Pillar 4 are deliberately untouched.**

| Command | Result |
| --- | --- |
| `cd backend && dotnet build PseSignalDesk.slnx --nologo -v q` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `dotnet test tests/PseSignalDesk.Tests/PseSignalDesk.Tests.csproj --nologo -v q` | `Passed! - Failed: 0, Passed: 577, Skipped: 1, Total: 578` (8 s) — 561 → 577, **+16**, all Golden tests green |
| `cd frontend && npx tsc --noEmit && npm test` | `tsc` clean, `ℹ tests 90 · ℹ pass 90 · ℹ fail 0` — untouched |
| live `:5299` on a **copy** of `pse_signals.db` | `GET /api/research/{JFC,GLO,SCC,MAC,TEL}` → 200 ×5; trailing per share **JFC 5.55 / GLO 100.00 / TEL 92.00 / MAC 0.11 / SCC `null`**, yields 3.78 / 7.78 / 9.78 / 3.37 / — % |
| same instance, `GET /api/health/feeds` | **7 feeds**, `PseEdgeDividends Ok` (4 successes, 1 skip, 0 failures) |
| live Edge cross-check | JFC `2.11 + 1.33 + 2.11` = 5.55 ✓; GLO `4 × Php25` = 100 with `GLOBA`/`GLOBB` coupons excluded ✓; TEL `2 × P46.00` = 92 ✓; SCC `no data.` ✓; every row of 12 checked names is `Type of Dividend = Cash` |
| `lsof -ti :5299` | empty — operator's `:5236` instance/DB untouched |

**What changed**

1. **`PseEdgeDividendSource`** (Infrastructure, `internal`): `POST companyPage/dividends_and_rights_list.ax?DividendsOrRights=Dividends`
   with `cmpy_id`; **`COMMON` + `Cash` only** (JFC prints `JFCPB` at Php10.60 beside `COMMON` at Php2.11);
   defensive peso parser (`Php2.11`, `Php 0.11`, `P0.133/Share`, `Php0.11733697`, bare `0.63`; rejects `N/A`,
   `%` coupons, prose); `Nov 23, 2026` / `May 04, 2026` / `Jul 2, 2026` ex-dates; one circular = one
   declaration; same-ex-date declarations summed; future ex-dates dropped; `no data.` → skip (null yield,
   never 0%). Cached `PseEdgeDividendsCacheMinutes` (360) so four horizon runs download it once.
2. **`PseMarketDataProvider.WithEdgeDividendsAsync`** merges only when the chart carries **no** dividends, so a
   live Yahoo answer always wins; soft failure, ledgered under the new `FeedSource.PseEdgeDividends`. The read
   rides with `EnablePseEdgeHistory` (Edge off = zero Edge traffic) and `EnablePseEdgeDividends` is the narrower
   rollback.
3. **`QuantitativeFilterService.ScoreEntryGeometrySleeve`**: `(Close − Ema20) / Atr14` — `≥ 2.5` ATRs costs 6 on
   DAY/WEEK/MONTH (YEAR exempt), `−0.5 … 1.0` ATRs above a rising `Sma200` earns 5 on WEEK/MONTH/YEAR (DAY
   exempt). Persisted inputs only: no fetch, no migration.
4. **`TrainedModelFeatures` 12 → 14**: `dist_from_ema20_atr` + `trailing_dividend_yield_pct` appended.
   `ResidualLogOdds` resolves weights by key, so a 12-key stored fit prices identically (pinned by a test) and
   the next refit learns two more weights. `rsi_14` was **not** added — it is perfectly collinear with the
   existing `rsi_distance_from_50`.

**Decisions recorded**

- **Cash only, no split inference.** Every row of the dividends table is `Type of Dividend = Cash` and MAC's
  21% stock dividend is not published there at all, so `CorporateActionAdjuster` remains the only path to
  adjusted prices — and it still needs a terminal `CORPORATE_ACTION` outcome rule before it can grade stored
  history.
- **Yahoo wins when it answers.** The Edge table fills a gap; it never overrides a feed that reported, so the
  yield cannot depend on fetch order.
- **Feature columns append, never reorder.** `ResidualLogOdds` keys by name, which is what makes the growth
  backward compatible without a `FeatureKeysJson` migration.

**Next** — superseded by the refit note above, which ran the `train-all`, recorded the before/after Brier and decided the ±12pp widening (**not shipped**).

1. Pillar 3 only after the label/ledger parity question is settled (`ComputeRecommendedTrimShares` can return
   **0**, and a half-banked target inflates `ValidationWinRate`, which `LiveDriftPolicy` throttles against).
2. Pillar 4: inspect the golden diff after the refit (none — the goldens never read `pse_signals.db`).


## Session note (2026-11-28) — an empty Ollama answer no longer fails the run

Reported as `Signal generation failed — Ollama Cloud returned an empty assistant message` with a
payload whose `message.content` was `""` and whose `message.thinking` stopped mid-sentence. Cause:
`num_predict` (4,096) caps the reasoning trace **and** the answer together, and
`deepseek-v4.1-flash` thinks by default when `think` is omitted, so a whole horizon's budget went
into the trace and no JSON was ever emitted. `OllamaSignalEngine` read only `content`, ignored
`done_reason`, and threw `SignalGenerationException` (`502`) — so every horizon failed the same way.

Backend only: `OllamaSignalEngine` + `OllamaCloudOptions` doc comments, three new tests, `README.md`
and this memory bank. No DTO, schema, fee, indicator, golden snapshot or dependency change.

| Command | Result |
| --- | --- |
| `cd backend && NUGET_PACKAGES=$PWD/.nuget/packages dotnet build PseSignalDesk.slnx --nologo -v q` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `dotnet test … --filter 'FullyQualifiedName~OllamaSignalEngineTests'` | `Passed! - Failed: 0, Passed: 11` — 8 → 11, **+3** |
| `dotnet test PseSignalDesk.slnx --no-build --nologo -v q` | `Passed! - Failed: 0, Passed: 561, Skipped: 1, Total: 562` (8 s) — 558 → 561, all Golden tests green |

**What changed**

1. **The envelope now says why.** `OllamaChatEnvelope` reads `done_reason` (`stop`, `length`, …) and
   `OllamaChatMessage` reads `thinking`, so an empty `content` is diagnosable instead of opaque.
2. **Recovery, not a hard failure.** On an empty answer the engine logs the stop reason, completion
   tokens, reasoning length and the upstream body (the body is no longer copied into the `502`
   detail), then retries **once** with `think: false` so the whole budget is available for the JSON
   contract. The model is remembered (`_reasoningOverrunModel`) and every later call on that engine
   instance sends `think: false` from the first request, so a corrective retry or an evaluation loop
   does not pay for the same overrun. (The typed client is resolved per run, so the latch is per
   run, not per process.)
3. **Provenance stays honest.** The recovery increments `ModelRetryCount` (it is added to the
   corrective-retry count, not substituted for it). A second empty answer throws an actionable
   `SignalGenerationException` naming `done_reason`, the token count and the two settings that
   prevent it. When thinking was already off, an empty answer is not retried — repeating the same
   request would only cost another call.

**Next**

- With `OLLAMA_API_KEY` set, one `run-now` per horizon to confirm the live account now returns a
  book (`modelProvenance.modelRetryCount` reports `1` for a run whose thinking call overran and was
  retried, `0` when `ReasoningEffort=off` avoided it), then Phase 4.
- If the reasoning trace regularly overruns, prefer `OllamaCloud:ReasoningEffort=off` (deterministic,
  no extra call) or raise `OllamaCloud:NumPredict`; the retry is a safety net, not a budget.

## Session note (2026-11-28) — Forecast accuracy remediation & LLM benchmark harness (Phases 1–3)

Prompted by "is our LLM properly trained to be accurate on its forecasts?". Audited the codebase and `pse_signals.db`: the Ollama Cloud LLM is an untrained prompt/RAG ranker with 0 graded picks in the store, while the 12-feature L2 logistic trainer had 6 mathematical/parity bugs (including `MONTH` promoted at `0.2502` Brier, worse than a 0.25 coin flip, because it compared only against a degraded constant train-slice mean).

| Command | Result |
| --- | --- |
| `dotnet build backend/PseSignalDesk.slnx --no-restore --nologo -v q` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `dotnet test backend/PseSignalDesk.slnx --no-build --nologo -v q` | `Passed! - Failed: 0, Passed: 558, Skipped: 1, Total: 559` (8 s) — 548 → 558, **+10**, all Golden tests green |
| `cd frontend && npx tsc --noEmit && npm test && npm run build` | `tsc` clean, `ℹ tests 87 · ℹ pass 87 · ℹ fail 0`, Vite build clean (`✓ 135 modules transformed`) |

**What changed**

1. **Statistical trainer & probability engine (Phase 1).** `MoneyManagerTrainingService` now charges date-correct CMEPA tax (`tradeDate`) and fills gap-down stops at `bar.Open` (`ResolveStopFillPrice`), enforces `MeetsLiquidityFloor` in `IsEligible`, supplies O(n) causal prefix `EmpiricalWinRate` to `ComputeStructuralPriorProbability` to remove negative intercept skew, scores inner/outer validation with the deployed `BlendWeight`/`MaximumTilt` residual formula, and requires `trainedBrier < min(baselineBrier, priorBrier)`, `trainedBrier < 0.25`, `trainedLogLoss <= min(baselineLogLoss, priorLogLoss)`, and `policyExpectancyR > 0`. `TrainedModelPresenter` reports the exact failing gate. `ProbabilisticEdgeService` suppresses bull/neutral learned tilts and Kelly scaling during `MarketRegime.BEARISH`. `SignalOutcomeService` uses `ResolveStopFillPrice` on post-entry gap-downs and date-correct fees. `SignalPipelineService` (fresh fetch) and `TickerResearchService` wire `BarrierStatistics` (and `LearnedFeatures` in research) without altering `StockDailyMetric` or breaking golden snapshots.
2. **LLM prompt, RAG grounding & F-03 safety (Phase 2).** `MarketDataMapper.ToCandidate` attaches `HorizonScore` and tick-valid ATR reference plans; `SignalPipelineService` and `OllamaPromptBuilder` preserve horizon-adjusted `ComputeHorizonScore` ordering (fixing the raw `QuantPreScore` mismatch), emit `DATA_QUALITY_WARNINGS`, fence untrusted disclosures/playbooks/notes/prior theses in `<untrusted_data>` tags (F-03), and align `MONTH`/`YEAR` missions with available inputs. `KnowledgeBase:MaxSnippets` increased `6 → 10` (`MandatorySnippetCount` `2 → 4`), `IndexBuiltInAsync` re-embeds unchanged built-in docs with null vectors once embeddings are configured, and `OllamaSignalEngine` supports opt-in `OllamaCloud:ArchivePrompts`.
3. **Offline LLM benchmark & UI transparency (Phase 3).** Added `PromptEvalService` + `POST /api/signals/eval-llm` (`DeskRateLimitPolicies.Expensive`, `DeskWorkGate`, 1..20 sessions) to grade LLM Top-10/Top-3 vs. Pure Quant Top-10/Top-3 causally on real forward OHLC bars. Updated `ScorecardDialog` to surface `rankingQuality` (LLM vs. Quant Top-3 + Spearman ρ) and `ModelTrainerPanel` to distinguish the local statistical odds model from the Ollama Cloud LLM ranker.

## Session note (2026-11-26) — the LLM pass: measure the ranking, then clean the contract

Prompted by "make the signal LLM more intelligent". The diagnosis was that **the model's rank order *is*
the product** (`SignalPipelineService` keeps the model's array order and answers `502` when no pick
survives), yet its skill had never been measured: no quant rank was persisted, no prompt fingerprint, no
model-vs-quant read, and the request was a plain chat completion with `format: "json"`, a hardcoded
`temperature: 0.1`, no `seed`/`num_ctx`, no `think`, and a prompt that asked for `rank`, `drift_status`
and `previous_rank` — fields the server validates and then overwrites.

**Slice A (measure) + Slice B.1–B.3 (contract and controls), backend + two frontend type files.** No new
dependency, no new architectural layer, and every server-owned invariant is intact (prices, ticks, band,
sizing, probability, EV, verdict, drift, drops still server-computed; `502` when no pick survives;
citations still verified against the retrieved set). The raw-response archive and the replay endpoint were
deliberately **not** built: they need the archive this pass only prepares.

| Command | Result |
| --- | --- |
| `cd backend && dotnet build PseSignalDesk.slnx --nologo -v q` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo -v q` | `Passed! - Failed: 0, Passed: 548, Skipped: 1, Total: 549` (8 s) — 538 → 548, **+10** |
| `dotnet ef migrations add AddSignalRankingProvenance …` | `20261126124346_AddSignalRankingProvenance` — 12 `SignalRuns` columns + 2 `SignalItems` columns, all defaulted so legacy rows read "unmeasured" |
| `cd frontend && npx tsc --noEmit` | clean (exit 0) |
| `cd frontend && npm test` | `ℹ tests 87 · ℹ pass 87 · ℹ fail 0` — unchanged, no test touched |

Not run: a live `run-now` (still needs `OLLAMA_API_KEY`, unset in this shell), so whether Ollama Cloud
honours the schema, `seed`, `num_ctx` and `think` is **unverified against the real endpoint**. The schema
path is therefore defended in code: a `400` on schema-constrained output is retried once in plain JSON mode
and the schema is latched off for the process.

**What it built**

1. **Provenance travels with the book.** `SignalRun` gained `EngineName`, `ModelName`, `PromptHash`
   (SHA-256 of system + user prompt), `ModelTemperature`, `ModelSeed`, `ModelRetryCount`,
   `ModelLatencyMs`, `PromptTokens`, `CompletionTokens`, `PromptCharacters`, `SchemaConstrained` and
   `FastExtractionApplied`; `IOllamaSignalEngine.GenerateSignalAsync` now returns
   `OllamaSignalResult(Output, OllamaGenerationMetadata)` and `ApplyModelProvenance` stamps the run.
   `SignalRunDto.ModelProvenance` exposes it (null on pre-pass rows).
2. **Quant rank is stored per pick.** `SignalItem.QuantPreScore` + `QuantRank` (1-based position in the
   candidate table the prompt prints: score, then turnover, then ticker). `SignalItemDto` carries both.
3. **The scorecard can now answer "did the model add anything?".** `RankingQualityDto` on
   `SignalScorecardDto`: runs measured, picks with a quant rank, mean Spearman rho (model order vs the
   quant order *re-ranked within the picks it made*, so the coefficient stays in `[-1, 1]`), and the
   realized win rate / mean R of each side's top three. Null until a graded run stores a quant rank.
4. **The response contract is a JSON schema, not just JSON mode.** `OllamaPromptBuilder.ResponseSchemaJson`
   / `FastExtractionSchemaJson`; `format` carries the schema, `drop_category` is an `enum`, and only
   `ticker`/`conviction_score`/`entry_price`/`stop_loss`/`target_price`/`thesis`/`bear_case` are required.
5. **The dead fields are gone.** `OllamaTopPick.Rank`/`DriftStatus`/`PreviousRank` were deleted with their
   parser validation, the system-prompt contract and the correction-prompt reminder; rule 8 and the TASK
   line now say *the array order IS the ranking* and ask the model to compare the whole candidate set
   before choosing. A model that still echoes `rank`/`drift_status` no longer burns the corrective retry.
6. **Sampling and context are controlled.** `OllamaCloudOptions` gained `Temperature` (0.1), `Seed` (42),
   `NumCtx` (16 384 — the old ~8k-token prompt had no explicit window), `NumPredict` (4 096), `TopP`
   (null = provider default), `ReasoningEffort` (blank = no `think`; `off`/`on`/`low`/`medium`/`high`/`max`
   mapped, unknown values omitted rather than sent) and `UseStructuredOutput` (true). Only configured knobs
   are serialised, and `RequestTimeoutSeconds` moved 120 → 180 because a thinking model needs headroom.

**Decision.** Measurement first, and measurement must cost nothing at run time: provenance and quant rank
are written from data the pipeline already has, and the scorecard reads the stored ledger. The prompt
archive and the replay endpoint stay out until there is a graded sample to replay against — an eval harness
with no ground truth is just latency.

**Next**

- Set `OLLAMA_API_KEY`, probe `GET /api/tags` for the strongest reasoning model, then run one session per
  horizon and compare `GET /api/signals/scorecard` → `rankingQuality` before/after, with
  `modelProvenance.promptHash` proving the inputs are comparable.
- Then: prompt archive behind `Signals:ArchivePrompts` (default off) + `eval-prompt-replay` under the
  `Expensive` policy; slice 3's "trap flags are unenforced this session" warning; the F-03 fencing patch for
  retrieved/untrusted text; `KnowledgeBase:MaxSnippets` 6 → 8–10 so more `pse_rules` sections are guaranteed.

## Session note (2026-11-26) — `More ▾` no longer hides under the desk (frontend only)

Prompted by "it is hiding under" on the header's `More ▾` panel. The cause was **layering, not
positioning**: `index.css`'s `.panel` applies `backdrop-blur`, so every panel — including `<header>`
— is a stacking context. The menu's `absolute right-0 z-40` therefore ranked only *inside the header*,
and because the header was `position: static; z-index: auto` it painted before the `.panel` cards that
follow it in `<main>` (`HowToReadStrip`, `WelcomeSetupBanner`, `#market-call`, `AdviceCardList`), so the
open menu was swallowed by whichever card sat underneath it. One file (`components/TerminalHeader.tsx`),
**no new dependency, no API or data change, no second component tree**:

1. **The header owns a rung.** `<header>` is now `panel relative z-30` — above the in-flow panels
   (`z-auto` = 0) it overlaps and below every portalled overlay (`Dialog` / `Select` / `Tooltip` are all
   `z-50`). The menu keeps `z-40`, so it still clears the header's own tab row.
2. **The menu closes like a menu.** One `document` listener pair (inside `MoreMenu`) closes it on the
   next outside `pointerdown` — capture phase, so it lands before whatever is underneath acts — and on
   `Escape`, which also returns focus to the summary. A press *inside* the menu is left to the item
   handler. No React state, so no extra renders and no fight with `closeThen`.

| Command / probe | Result |
| --- | --- |
| `cd frontend && npm test` | `ℹ tests 87 · ℹ pass 87 · ℹ fail 0` (≈0.36 s, exit 0) — unchanged, no test touched |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 135 modules transformed`, `✓ built in 239ms`, exit 0 |
| built-bundle audit | `grep -c "panel relative z-30" dist/assets/index-*.js` → `1`; CSS unchanged at `61.85 kB / 11.55 kB gzip` |
| real built app — `dist/` on `127.0.0.1:5399`, legal flag seeded, 1280×940 iframe, headless Chrome `elementsFromPoint` | **fix kept:** `NATURAL menuOnTop=true`; with a `.panel` card inserted under the header `CARD+FIX => menu P/DIV.absolute z-40 > SECTION.panel, menuOnTop=true`. **Defect reproduced** by forcing the old `static/z-auto` back: `CARD+BEFORE => SECTION.panel > menu, menuOnTop=false` |
| same page — dismissal | `pressInsideStaysOpen=true · pressOutsideClosed=true · escapeClosed=true · focusBackOnSummary=true · reopens=true` |

Not run: `dotnet test` (nothing in `backend/` changed) and a Safari/Firefox pass. No automated
regression test was added: the suite is DOM-free `node:test` over `lib/`, and a class-string assertion
would only restate the JSX. The layering rule now lives in `systemPatterns.md` under *Conventions*.

## Session note (2026-11-26) — wayfinding pass (frontend only)

Prompted by "make the frontend the most intuitive, easy-to-understand UI/UX possible". Six defects were
diagnosed from the code, not from taste: a first-time reader landed on a call bar and a list with no
in-place explanation (the guide was buried in `More ▾` / the ☰ sheet); there was **no** keyboard
navigation and no skip link; Simple mode said "Today's trade signals" over a *stored past* session;
the guide said "Press **Record This Trade**" while the sheet said "Practise This Trade" (contradicting
the rule that Simple mode always says *Practise* — the account is paper); rows ended in a bare `▸ Why?`
that was **hidden below `sm`**, so a phone showed only a chevron; and the list-header eyebrow did three
jobs in one 100-character line.

Frontend only: **6 new files**, **13 edited**, plus `README.md` and this memory bank. **No backend file,
no API contract, no new dependency, no new architectural layer**, and every server-owned number, verdict
and label is unchanged.

| Command | Result |
| --- | --- |
| `cd frontend && npm test` | `ℹ tests 87 · ℹ pass 87 · ℹ fail 0` (≈0.30 s, exit 0) — 71 → 87, **+16** |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 135 modules transformed`, `✓ built in 232ms`, exit 0; `KeyboardShortcutsDialog` ships as its own **1.65 kB** chunk |
| built-CSS audit | `.kbd{border,background,min-width:1.5rem,font-size:var(--text-2xs),…}` emitted once — the keycap is a real rule, not a utility pile at each call site |

Not run: a real-browser capture (headless Chrome still hangs on the seeded app here) and `dotnet test`
(nothing in `backend/` changed). Every shortcut is verified by the pure resolver's `node:test` cases
rather than by pressing keys in a browser.

**What it built**

1. **`lib/shortcuts.ts` — one source of truth.** `SHORTCUT_GROUPS` (Move / Act / Change what you see /
   Help) is rendered by the shortcut sheet, quoted by the guide and reflected into each control's
   `aria-keyshortcuts` via `keysForAction(action)`, so a key cannot be documented-but-unbound or
   bound-but-invisible. `resolveShortcut(input, context)` is pure and DOM-free with ordered rules:
   any modifier → `null` (⌘R stays the browser's); a typing target → `null`; a sheet open → only `?`;
   a non-printing key → `null`. `isTypingTarget` reads `tagName`/`isContentEditable`/`role` structurally
   (an open picker `listbox` owns its letters; a *closed* combobox trigger does not), so all of it is
   testable without a DOM. `Esc` is documented in the Help group **without** an action —
   Radix already owns it, and wiring it would double-close.
2. **`components/KeyboardShortcutsDialog.tsx`** renders that list as keycaps, reachable from `?`, the
   `More ▾` menu and the phone ☰ sheet, and preloaded by `preloadKeyboardShortcutsDialog()`.
3. **`lib/howToRead.ts` + `components/HowToReadStrip.tsx`** — three steps above the list whose buttons
   *are* the actions (jump to the call, open the best-ranked name, open My Trades). Dismissal is one
   remembered flag (`psedesk.howToReadDismissed`) with the `legalConsent` storage contract (injected
   storage, silent on blocked quota/private mode), and the footer's "How to read this screen" restores it.
4. **`App.tsx`** wires one global `keydown` listener through `resolveShortcut` + `isTypingTarget`, with a
   computed `anyDialogOpen` (every sheet, plus the legal gate) so a keystroke never reaches the page
   behind a sheet; `runShortcut` calls the same setter each visible button calls. Added a skip link and
   a `<main id="main-content">` wrapper, and a footer row with `How it works G`, `Keyboard shortcuts ?`
   and `How to read this screen`.
5. **Honest copy.** The Simple list heading names the stored date (`Trade signals · Wed, Nov 25`) instead
   of "Today's" whenever a past session is on screen; `DAY`'s friendly eyebrow lost its "Today's";
   `Record` → **Practise** in the guide, the blotter button and the blotter's `take` tab in Simple mode;
   rows now end in `View plan ▸` at every width with an `sr-only` "Opens the full plan in a detail sheet";
   and `describeNextStep()` prints one sentence under the header naming the control a reader should press
   (it never turns an empty session into a nudge to trade).

**Decision.** Shortcuts accelerate a visible control; they never replace one. Every key in the map has a
button on screen, the sheet is reachable by clicking, and the handler refuses to fire while the reader is
typing or while a sheet is open — so nothing in the desk becomes keyboard-only knowledge.

## Session note (2026-11-26) — abuse-protection hardening

Triggered by *"does it have abuse protection?"* after the security audit: the desk had one hourly
budget (the expensive run/train endpoints) and no origin check, so `GET /api/research/{symbol}`,
knowledge ingestion and any CORS-simple cross-site write were uncapped. This pass closes that
without adding a dependency or an architectural layer. **4 new source files, 3 new test files, 8
edited source files, 2 edited tests; no API contract change outside the new `400`/`403`/`429`
answers.** `dotnet build` → 0 warnings/0 errors; `dotnet test` → **538 passed + 1 skipped (539
total, +42)**; `npm test` → **71 passed**. Live smoke on `:5421` proved the origin guard, the two new
budgets and the lookback `400`; `:5422` proved `401 ×4 → 429 + Retry-After: 300 → correct key still
429`.

**What changed**

1. `ComplianceOptions` gained `ResearchRequestsPerHour` (120, clamp 1–10 000) and
   `KnowledgeRequestsPerHour` (10, clamp 1–1 000); `DeskRateLimitPolicies` gained `Upstream` and
   `Model`; `Program.cs` registers all three fixed windows and one `OnRejected`. The research action
   and the two knowledge writes opt in with `[EnableRateLimiting]`; `SignalsControllerRateLimitTests`
   reflects over all three controllers.
2. `DeskRequestLimits` caps `lookbackDays` at 1 825 days and answers `400` outside `1..1825` on
   `backtest`, `train` and `train-all`; the helper is unit-tested independently of the controller.
3. `KnowledgeUploadPolicy` allows only `.md`/`.markdown`/`.txt`/`.pdf`; the controller rejects anything
   else with `400` before reading the body.
4. `FrontendCorsOptions` is the single origin list shared by `AddCors` and
   `ComplianceGuardMiddleware`; unsafe methods from an unknown `Origin` (or a browser
   `Sec-Fetch-Site: cross-site` with no Origin) get `403`. Same-origin writes are recognised by
   authority, so an API-served terminal still works.
5. `OperatorKeyThrottle` (singleton, in memory, five failures / five minutes per source address)
   makes the constant-time key comparison rate-limited; a correct key resets the record. The
   middleware still sits before `UseRateLimiter`, so a refused `403` burns no hourly budget.
6. Docs: README, THIRD_PARTY_NOTICES, `systemPatterns.md`, `techContext.md`, `progress.md` and this
   file. The no-`ForwardedHeaders` caveat is now explicit: do not put a personal desk behind a
   same-machine reverse proxy.

**Next:** the remaining data-truth slices 3–4 are unchanged. If the desk is ever deployed as
multi-user, the next abuse work is per-caller (not global) partitioning behind a trusted proxy and a
real identity provider — neither is needed for the loopback personal posture.

## Session note (2026-11-26) — port 5173 held by an orphaned dev server

Prompted by `error when starting dev server: Error: Port 5173 is already in use` (followed by *"Waiting for the
debugger to disconnect"*) when launching the Vite dev server. `vite.config.ts` pins `strictPort: true`, so Vite
never falls back to 5174 — a leftover server is a hard failure, not an inconvenience. Tooling only
(`.vscode/tasks.json`, `.vscode/launch.json`) plus this memory bank: **no application code, no API contract, no
dependency, no test count moved**.

| Command | Result |
| --- | --- |
| `lsof -nP -iTCP:5173 -sTCP:LISTEN` | `node 85742` on `[::1]:5173`, with an `ESTABLISHED` peer from the VS Code process |
| `ps -o pid,ppid,stat,lstart,etime,command -p 85742` | `PPID 85727`, started `17:22:34`, 45 min old; parent 85727 is `npm run dev` with **PPID 1** — orphaned, and it still answered `curl / → 200` |
| `kill -TERM 85742 85727` | both gone; `lsof` empty; a real `bind()` probe on `127.0.0.1:5173` **and** `[::1]:5173` → OK; `curl` → `000` |
| `frontend: free port 5173` against an occupied port | `freeing :5173 — SIGTERM to 95119` · `:5173 is free now` · `:5173 refuses connections`, exit 0 |
| same task, port already free | `:5173 is already free` · `:5173 refuses connections`, exit 0 |
| same task, SIGTERM-ignoring listener | SIGTERM → 6 s poll → `:5173 still held by 95767 after 6s — SIGKILL` → `:5173 is free now`, exit 0 |
| `cd frontend && npm run dev` after the fix | `VITE v8.3.8 ready in 274 ms`, `Local: http://localhost:5173/`, `GET /` → **200**; server then stopped and the port left free |
| config checks | `tasks.json` parses (6 tasks); `launch.json` parses with 4 configurations + the compound |

**What changed**

1. **`frontend: free port 5173` (new task)** — the mirror of `backend: free port 5236`: SIGTERM the listener,
   poll for 6 s, escalate to SIGKILL, re-check, then finish with a real `curl` probe. Killing the *node child*
   is sufficient — the orphaned `npm` parent exits with it.
2. **`Frontend: Vite dev server (frees :5173 first)` (new launch config, `pwa-node`)** — runs `npm run dev`
   with that task as `preLaunchTask`, so an F5 on the frontend cannot hit the error again, and a
   `serverReadyAction` opens a debuggable Chrome once Vite prints `Local: …`.

The port is **free now**, so the operator's own launch can bind immediately; nothing is committed.

## Session note (2026-11-26) — per-company PSE Edge disclosures (data-truth slice 2)

The trap pillar (`SRO_DILUTION`, `TENDER_OFFER_PIN`, `TRADING_HALT_RISK`) was inert because disclosure
**attribution** was a headline-to-company-name match over a market-wide table that names the issuer only
sometimes — a live run attributed filings to **3 of 60** names, so a rights offering titled just "Rights
Offering" reached no ticker. This slice fetches each screened candidate's own Edge page instead. Backend only:
**1 new source file** (`Infrastructure/MarketData/PseEdgeDisclosureSource.cs`), **7 edited**
(`IMarketDataProvider` — one *defaulted* method so no existing fake broke; `QuantitativeFilterService`
(`SelectDisclosureFanout`); `SignalPipelineService` (`EnrichCompanyDisclosuresAsync`); `MarketDataOptions`
(`DisclosureCompanyFanoutLimit = 25`); `PseEdgeHistorySource` (`ReadCompanyId` delegates to the shared
`EdgeSymbolSearch`); `PseMarketDataProvider`; `appsettings.json`), **1 new test file + 3 extended**. No
dependency, no DTO, no fee, no golden snapshot, and nothing in `frontend/`.

| Command | Result |
| --- | --- |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo -v q` | `Passed! - Failed: 0, Passed: 496, Skipped: 1, Total: 497` (9 s) — 485 → 497, **+12**, no existing test edited |
| `dotnet test --list-tests` | `PseEdgeCompanyDisclosuresTests` 8 (new), `QuantitativeFilterServiceTests` 38 → 40, `SignalPipelineServiceTests` 12 → 13, `PseMarketDataProviderTests` 33 → 34 |
| live harness (`/tmp/livecheck`, real exchange, outside the repo) | JFC/SM/BDO/TEL resolved to an id, `ZZZZ` → **skip not failure**; **JFC 47 / BDO 41 / TEL 40 / SM 22 filings** with real dates; ledger `Ok — 4 of 5 screened name(s) filed through their own Edge page` |
| same harness, full market-wide tape (`FetchAsync`) | `session 2026-11-25, 60 names, **3** with attributable filings` (BDO, SM, BPI) — the fallback's true ceiling |
| live instance on `:5299` (`--no-launch-profile`, real `pse_signals.db`, stopped after) | `GET /api/research/SM` → **200** (2 588 B), `disclosures: []` — correct point-in-time: the only SM row is dated `2026-11-26`, after the stored session; `GET /api/health/feeds` → **200**, six feeds, `storedSessionCount: 1` |
| `lsof -ti :5299` | empty — the operator's `:5236` instance was not touched |


**The planned route was dead.** The plan said `companyPage/companyDisclosures.do?cmpy_id=<id>` and defaulted
the template to *empty* so nothing could regress — which would have shipped an inert fan-out. The probe showed
**HTTP 404**. The working call is `GET companyDisclosures/search.ax?keyword={cmpy_id}` (`keyword` is the hidden
field the page's own search form posts): the company's newest-first 50-row table, `Total 424` for JFC. Because
the route is now confirmed, the fan-out ships **on**; `DisclosureCompanyFanoutLimit = 0` is the documented
rollback (zero per-company requests).

**What it built**

1. **`PseEdgeDisclosureSource`** — `internal sealed record EdgeFiling(DateOnly, string Headline, TimeOnly?
   FiledAtPht)`, `EdgeSymbolSearch.ReadCompanyId(json, ticker)` (shared with the history source) and
   `FetchAsync(ticker, sessionDate, ct)`: resolve the id, read the company table, filter to the rolling window
   (`MaxRollingDisclosureLookbackDays`), newest-first, cache both responses 10 min
   (`edge-symbol:{ticker}`, `edge-company-disclosures:{id}`), record success/skip/failure on
   `FeedSource.PseEdgeDisclosures`. Every failure is soft (`MarketDataUnavailableException`/`JsonException` →
   empty) because the market-wide attribution still stands.
2. **`IMarketDataProvider.FetchCompanyDisclosuresAsync(tickers, sessionDate, ct)`** — a *defaulted* interface
   method returning an empty map, so no existing fake broke; `PseMarketDataProvider` implements it with
   `Parallel.ForEachAsync` at 8-way concurrency into a `lock`-guarded dictionary, then records **one
   aggregated** ledger line rather than 25.
3. **`QuantitativeFilterService.SelectDisclosureFanout(metrics, horizon, limit)`** — the liquidity-floor
   candidates in pre-trap score order (`ComputeHorizonScore`, then turnover, then ticker), `Take(limit)`,
   `limit <= 0` → empty. Tested against `SelectCandidates` so the two lists cannot drift.

4. **`SignalPipelineService.EnrichCompanyDisclosuresAsync`** — runs **before** `MergeRollingDisclosuresAsync`
   because attribution must precede disqualification: a rights offering only the company page names has to be in
   the candidate's disclosures before the traps are read. Merges through
   `MarketDataMapper.Deserialize/SerializeDisclosures` + `MergeRollingDisclosures`; any failure logs a warning
   and keeps the market-wide attribution, so a disclosure outage never fails a run (proven by
   `RunAsync_disqualifies_a_name_whose_rights_offering_only_the_company_page_names`).
5. **Two parser bugs the probe exposed in the fallback, fixed.** The disclosure table prints
   `Nov 26, 2026 05:20 PM`, which the numeric-only date regex missed — so the *timestamp* survived as a subject
   and every row was back-dated to the session — and the PSE form/report numbers after the subject (`13-1`,
   `C08413-2026`) became subjects too, turning one filing into three. `AnnounceDateRegex` + `BuildDate` read both
   formats and `FilingIdentifierRegex` drops the identifier cells; pinned by
   `FetchAsync_reads_the_live_disclosure_table_date_and_ignores_its_identifier_columns` against the captured
   markup.

**Next (the rest of the plan — not started)**

- **Slice 3 — surface it.** When disclosures answer but attribute nothing, emit the existing
  `SignalDtos.Warnings` line "trap flags are unenforced this session", and flag an index-proxy fallback the same
  way. The ledger reports it after the fact; this puts it on the screen the picks are read from.
- **Slice 4 — measure the model.** Migration `AddQuantRankToSignalItems` (`QuantPreScore`, `QuantRank`); a
  model-vs-quant scorecard block (hit rate, Brier, mean realized R, model Top 10 vs quant Top 10 over the same
  sessions and barriers); opt-in prompt archive (`Signals:ArchivePrompts`, default off) +
  `POST /api/signals/eval-prompt-replay` behind the existing `Expensive` policy.
- **Not observed yet:** a full live `run-now` (needs `OLLAMA_API_KEY`, unset here, and it would overwrite the
  stored WEEK run), so the fan-out's ledger line has only been seen from the harness.
- **Still out of scope:** `CorporateActionAdjuster` (splits still distort ATR/RS63/barriers), the dividends
  feed, embedding access, and the F-03 prompt-fencing patch (`security_audit_report.md:1561`, drafted but
  unapplied — keep it separate so a prompt change is never conflated with a data fix).

## Session note (2026-11-26) — feed health ledger (data-truth slice 1)

Prompted by the assessment "are our data sources reliable and is the model properly trained/measured?" — the short answer was *the model is untrained and its skill unmeasured, and the worst data defect is silent rather than loud*. This pass is the observability half: nothing about the pipeline's behaviour changed, it can now **say** what it read.

Frontend untouched. **4 new source files** (`Application/Models/FeedHealthModels.cs`, `Application/Interfaces/IFeedHealthRegistry.cs`, `Infrastructure/Diagnostics/FeedHealthRegistry.cs`, `WebApi/Controllers/FeedHealthController.cs`) plus **4 edited** (`PseMarketDataProvider`, `PseEdgeHistorySource`, `OllamaEmbeddingClient`, `Program.cs` — the three services only to accept an optional registry) and **2 new + 1 extended test files**. No indicator, plan level, fee, prompt, DTO or existing status code moved; no dependency added.

| Command | Result |
| --- | --- |
| `cd backend && dotnet build PseSignalDesk.slnx -c Debug --nologo -v q` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo -v q` | `Passed! - Failed: 0, Passed: 484, Skipped: 1, Total: 485` (8 s) — **464 → 484**, +20, **zero existing tests edited** |
| live instance (`ASPNETCORE_URLS=http://127.0.0.1:5299 dotnet run --no-launch-profile --no-build`, real `pse_signals.db`, stopped afterwards) | `GET /api/health/feeds` → **200** `application/json`: `overallStatus: Unknown` (no run yet), `storedFactsAvailable: true`, `latestStoredSessionDate: 2026-11-25`, `storedSessionCount: 1`, `configuration {pseEdgeHistoryEnabled: true, quotationReportTemplates: 0, embeddingsConfigured: false, embeddingModel: nomic-embed-text}`, all six feeds in enum order with `status: Unknown` |
| `lsof -ti :5299` after shutdown | empty — the test instance was stopped; the operator's own `:5236` instance was **not** touched (the first attempt died on `address already in use` because `dotnet run` ignores `ASPNETCORE_URLS` without `--no-launch-profile`) |

Not run here: a **full live `run-now`**, so the ledger has not yet been observed carrying real PSE Edge numbers (that needs `OLLAMA_API_KEY`, unset in this shell, and would overwrite the stored WEEK run). The disclosure-degraded state is proven by a stubbed test instead — `FetchAsync_reports_the_disclosure_feed_degraded_when_edge_answers_with_no_filings` drives the exact `200`/"no records found" page the live site serves.


**What it built**

1. **`IFeedHealthRegistry`** (Application) with four recording verbs — `RecordSuccess`, `RecordDegraded`, `RecordFailure`, `RecordSkipped` — plus `BeginRun()` and `Snapshot()`. `FeedHealthRegistry` (Infrastructure/Diagnostics, **singleton**, in memory) is thread-safe under one lock and keeps counters, last item count, a 240-char last message and the last success/failure timestamps per `FeedSource`.
2. **Status is derived from counters, never from the last write.** 58 symbols are fetched concurrently, so `failures > 0 && successes == 0` → `Failed`; `failures > 0 || degraded > 0` → `Degraded`; `successes > 0` → `Ok`; only skips → `Degraded`; nothing observed → `Unknown`. A **skip** is not a fault (Edge listing no security, a Yahoo `404`, an unpublished DQR template) — but a feed that only ever skips is degraded.
3. **Hooked at every upstream, one terminal observation per run.** Edge history records success/skip/failure at the parse seam; `FetchDisclosuresAsync` records one verdict for the whole scrape (`no filing rows` / `N filings, none attributable` → degraded, attributed → ok); charts record `404` as skip and non-2xx/timeout/transport as failure; the macro dials report `0/3` → failed, `1–2/3` → degraded; the DQR records not-published/skip, non-2xx/failure and unparseable/degraded; `OllamaEmbeddingClient` records the `401` that forces lexical retrieval.
4. **`GET /api/health/feeds`** returns the six feeds, `overallStatus` (computed from the **load-bearing three** only, so a dark EPHE quote cannot paint the desk red), the stored-session facts and the configuration that explains an `Unknown`. `NoStore`; an unreadable store yields `storedFactsAvailable: false` with a fixed sentence instead of a `500` or a file path; the API key is never reflected (a test serialises the report and asserts the key string is absent).
5. **Run-scoped vs process-scoped counters.** `BeginRun()` is the first line of `FetchAsync`: the five tape feeds start blank for the new session, while `Embeddings` (exercised at indexing time) and the timestamps survive. Cache hits still count, because recording happens after the body is parsed rather than at the HTTP layer — otherwise the second of four horizon runs would report the tape as unobserved.

**Next** — slice 2 has since shipped (see the note at the top of this file); slices 3 and 4 remain as described
there.

## Session note (2026-11-26) — "clickable items should show hand cursor"

Tailwind v4's preflight dropped the `button, [role="button"] { cursor: pointer }` rule that v3 shipped, so every
control on the desk — the filled Run button, the four horizon tabs, a Simple signal row, a drawer toggle, a `?`
pill, the trading-day picker, the `More` summary — computed `cursor: default` under a mouse and signalled
clickability only through its hover tint. Frontend only: `src/index.css` plus this memory bank. **No backend
file, no API contract, no new dependency, no new architectural layer**, and no server-owned number, label or
verdict moved.

| Command | Result |
| --- | --- |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 240ms`, exit 0 (CSS `59,339` bytes) |
| `cd frontend && npm test` | `ℹ tests 71 · ℹ pass 71 · ℹ fail 0` (503 ms, exit 0) |
| built CSS audit | one rule emitted in `@layer base`: `button:not(:disabled),[role=button]:not([aria-disabled=true]),[role=tab]:not(…),[role=option]:not(…),[role=menuitem]:not(…),a[href],summary{cursor:pointer}`; `.cursor-pointer` utility still present for the Pro row/card |
| layer probe (headless Chrome `--dump-dom` over the built stylesheet) | `button=pointer` · `button[disabled]=default` · utilities-layer `cursor: default` opt-out = `default` · utilities `cursor: not-allowed` = `not-allowed` · `summary=pointer` · `[role=tab]=pointer` · `[role=tab][aria-disabled=true]=auto` → **utilities still beat the base rule**, so a call site can override and a dead control never shows a hand |
| real built app (`dist/` copy served on `127.0.0.1:5311`, legal gate + welcome seeded, 1280×940) | 19 rendered controls measured: `Open desk controls`, `Run Latest Screen`, `My Trades`, `More▾`, `How it works` / `Check a Stock` / `Past Results`, all four horizon tabs, `☀Light` / `☾Dark`, `Simple` / `Pro`, `Technical details` and `Review the notice` all compute `cursor=pointer`; the **disabled** trading-day picker computes `cursor=not-allowed` |

**What changed**

1. **`src/index.css` — one `@layer base` rule** beside the existing interactive-surface block: the hand on
   `button:not(:disabled)`, `[role="button"|"tab"|"option"|"menuitem"]:not([aria-disabled="true"])`, `a[href]`
   and `summary`. Disabled and `aria-disabled` controls keep the arrow (and their own
   `disabled:cursor-not-allowed`), and a focusable tooltip badge (`<span tabIndex={0}>`) is deliberately left
   as `auto` — it explains, it does not act.
2. **Nothing else needed the class.** Every interactive surface in `src/` is already a `<button>`, a Radix
   trigger that renders one, a `<summary>`, `<a>`, or a row/card that carries its own `cursor-pointer`
   (`SignalTable`'s `<tr>`, `ProSignalCard`'s `<li>`), so the rule is the single source of truth instead of 100+
   call-site classes. The two `<summary>` elements keep their explicit `cursor-pointer` as intent documentation.

**Decision.** The cursor is a base-layer default, not a per-component prop. It matches how `.type-*`, `.shell`,
`.scroll-x` and `.tap` already work here: one rule with a doc comment in `index.css`, utilities free to win.

## Session note (2026-11-26) — "clicking a row should open a modal"

The Simple list expanded a row **in place** (a single-open accordion) while every Pro row already opened
`TickerDetailDialog`. Two ways to reach the same numbers, and the default surface disagreed with the
reader's expectation. Frontend only: `AdviceCardList.tsx`, `TickerDetailDialog.tsx`, `SignalTable.tsx`,
`TerminalHeader.tsx` (one hint string), `App.tsx`, plus `README.md` and this memory bank. **No backend
file, no API contract, no new dependency, no new architectural layer**; every figure is the same server
field, only laid out in the sheet.

| Command | Result |
| --- | --- |
| `cd frontend && ./node_modules/.bin/tsc --noEmit` | clean (exit 0) |
| `cd frontend && npm test` | `ℹ tests 71 · ℹ pass 71 · ℹ fail 0` (219 ms) |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 249ms`, `TickerDetailDialog` still its own 19.92 kB chunk |
| `grep -rn 'aria-haspopup' src` | one site, `AdviceCardList.tsx:385` (the row button) |
| headless Chrome (CDP) on `localhost:5173` with the running API (`:5236`, run 17 / WEEK / 10 items) | **0** dialogs before the click; **3** rows carry `aria-haspopup="dialog"`; clicking row 1 opened `[role="dialog"]` titled **“Philippine National Bank”** containing the wave plan, `Ticket: 50 shares`, the win-chance meter (42%), the *Show the math* drawer and *Sizing & odds*; screenshot `/tmp/psedesk-row-modal.png` |
| same session, Close path | the sheet's `Close` → **0** dialogs, list intact, the next row opened (“Aboitiz Equity”) immediately; a synthetic `keydown: Escape` (Radix `DismissableLayer`) → **0** dialogs |
| Pro at 500px (`psedesk.viewMode=pro`) | **10** phone cards; clicking a card opened the same ticker sheet; its `Take` button opened **only** the portfolio blotter (no ticker sheet), i.e. the stop-propagation works |
| same session, the math drawer after the `MathRows` narrowing | *Show the math behind this pick* opened (`aria-expanded="true"`) with **“The pick”** and **“The ticket”** columns (`Quarter-Kelly`, `Risk governor` present) and **no** `RSI14` / `Raw indicators` / `Volume vs 20D` / `Filings on file` / `Why it moved`; the deep drawer still carries `RSI 14`, `Weinstein stage`, `Rank trajectory`, `Recent disclosures` — each figure once; `/tmp/psedesk-math-drawer.png` |

**What changed**

1. **`AdviceCardList`** — `SignalRow` is now a single `<button aria-haspopup="dialog">` that calls
   `onSelect(ticker)`; the accordion panel, `openTicker` state, `useId`/`aria-expanded`/`aria-controls`
   and the row's `onTakeTrade` prop are gone (so `App` no longer passes it). The component keeps
   exporting the pieces the modal reuses: `PlanSteps`, `WavePlanGrid`, `WavePlanSteps`, `Meter`
   (now exported), `OrderBox`, and `MathRows` (was `TechnicalRows`; narrowed to the sizing maths so the
   sheet never prints the indicator table twice).
2. **`TickerDetailDialog`** (the modal every row opens) — its Simple branch now carries everything the
   accordion used to: `WavePlanSteps` (four-step roadmap, legacy fallback intact) instead of the three
   price tiles, the hold line, the `OrderBox`, the full-width win-chance `Meter`, the
   “Desk confidence N / 100 · …” sentence, and a *Show the math behind this pick* drawer holding
   `MathRows` — the sizing maths only (“The pick” / “The ticket”). The sheet's existing *Sizing & odds*
   drawer, thesis, pre-mortem, the full indicator table with rank history and filings, and the citations
   follow unchanged, so nothing was dropped and nothing is printed twice.
3. **`SignalTable`** — the Pro phone card (`ProSignalCard`) is clickable anywhere and opens the same
   modal; its `Take` button and trap-flag badge call `stopPropagation` so they keep their own actions.
4. **Copy** — the list header reads “tap a row to open its details” (was “for the why”), the header's
   Simple/Pro hint now says “tap a row to open its detail sheet”, and the row keeps its `▸ Why?`
   affordance because the sheet *is* the why.

**Decision.** One detail sheet, not two. The product copy used to promise “row = the why, Full Details =
the sheet”, but the sheet already held the same thesis, plan, order box and odds — a second modal would
have been a second code path over one payload. The row now opens that sheet, and the accordion's unique
content moved into it.

## Session note (2026-11-26) — typography, colour theory and whitespace

Prompted by a straight design critique of the built UI: 9–11px type on the reading path, prose lines running
well past 100 characters, 0.12–0.28em tracking used as decoration, sub-AA grey, and card padding that changed
at every call site. Frontend only — `src/index.css` plus every `.tsx` under `src/` (28 files, mostly class
lists). **No backend file, no API contract, no new dependency, no new architectural layer**, and no
server-owned number, label or verdict moved.

| Command | Result |
| --- | --- |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 131 modules transformed`, `✓ built in 264ms`, exit 0, `dist/assets/index-*.css` 59.30 kB (11.0 kB gzip) |
| `cd frontend && npm test` | `ℹ tests 71 · ℹ pass 71 · ℹ fail 0` (411 ms, exit 0) |
| built-CSS audit | `.type-eyebrow`, `.type-badge`, `.type-caption`, `.type-body`, `.type-lead`, `.type-title`, `.type-figure`, `.measure`, `.measure-tight`, `.measure-wide` all emitted with their `62ch` / `46ch` / `78ch` caps; `--text-2xs:.6875rem`, `--tracking-label:.08em` present; `[data-view-mode=simple] .type-badge{letter-spacing:0;font-size:.75rem}` present; `text-slate-*` utility count **0**; `.tracking-label` **utility** gone (nothing uses it — the variable it fed is still referenced by `.type-eyebrow`) |
| `grep -rn -E 'text-\[(8\|9\|10\|11\|12)px\]\|text-slate-\|text-white' src` | 3 hits, all comments / one `@apply` inside `index.css` — **0** in `.tsx` |
| `grep -rn 'uppercase' src` | only `.type-eyebrow`'s own `text-transform` plus one code comment; no `uppercase` utility on any element |
| `grep -rln 'type-badge' src` | 15 files: `index.css`, `VerdictBadge`, `DriftBadge`, `RegimeStrip`, `SignalTable`, `DropPanel`, `TerminalHeader`, `AdviceCardList`, `MarketDirectionHero`, `PortfolioDialog`, `TickerDetailDialog`, `ResearchDialog`, `ModelTrainerPanel`, `KnowledgeBaseDialog`, `WelcomeSetupBanner` |

Not run: a real-browser capture (headless Chrome still hangs on the seeded app here) and `dotnet test` (no
backend file changed), so the visual result is verified through the emitted CSS and the type roles, not pixels.

**What it built**

1. **The ramp.** Five sizes with an 11px floor (`--text-2xs`), and role classes instead of repeated class
   strings: `.type-eyebrow` (the only legal uppercase + 0.08em), `.type-badge` (**new** — 11px/600/0.02em and
   deliberately *not* uppercase, for chips that carry words like “Qualifies (Full)”), `.type-caption`,
   `.type-body` (13px/1.65 + `text-wrap: pretty`), `.type-lead`, `.type-title`, `.type-figure`. Colour stays
   composable at the call site.
2. **Measure.** `.measure` / `.measure-tight` / `.measure-wide` in `ch` (62/46/78) replace `max-w-3xl`
   (48rem); the old cap let an 11px paragraph run ~130 characters per line. `text-wrap: balance` on h1–h3.
3. **Colour.** `text-slate-400/500/600` → `text-fg-muted/subtle/faint`, `text-slate-100…300` → `text-fg(-muted)`,
   `text-white` → `text-fg` (21 sites). The `fg` ramp is re-measured for light theme rather than inverted, and
   light-theme `mint-400` moved `#0b8a5f` → `#087a53` (4.02:1 → 4.95:1). `--color-slate-*` stays for badge tints.
4. **Whitespace.** Inner cards `px-3.5 py-3`, panels `p-4 sm:p-5`, rows `px-4 py-3.5`, stacks `space-y-1`
   (warnings) / `gap-2.5` (steps) / `gap-4`–`gap-5` (sections). The table header, footer and both dialog
   surfaces moved to the same rhythm.
5. **Controls are sentence case.** `Button`, `TabsTrigger`, the segmented controls, the `More` summary and the
   menu items dropped `uppercase tracking-label` and sit at 12px (13px in Simple via `.ui-button`/`.ui-tab`).

**Decision.** `.type-eyebrow` keeps uppercase because a rubric label (“PLAN & SIZE”, “TAPE · WEEK HORIZON”) is
scanned, not read; anything that carries a *sentence* — a friendly verdict chip, a table field label, a form
label, a menu row — uses `.type-badge`, `.type-caption` or `.type-body` instead, so no sentence is shouted at 11px.

## Session note (2026-11-26) — "keep it ultra simple: a list of trade signals"

Prompted by "as a common person I just expect to see a list of trade signals, expanding it will tell me
the details of why — if the user understands trades then we offer pro views right?". The answer is yes,
and `Simple | Pro` already existed; the *Simple* screen was what disagreed with it: a full market-call
hero (traffic light, 10–90 gauge, reasons, sector chips, trust line, three summary cards) followed by
three **already-expanded** plan cards and a "show more" toggle. A first-time reader had to read three
trade plans before choosing one.

Frontend only: `AdviceCardList.tsx`, `MarketDirectionHero.tsx`, `App.tsx`, `TerminalHeader.tsx`,
`lib/plainAdvice.ts`, `lib/__tests__/plainAdvice.test.ts`, `RidingNowStrip.tsx` (**deleted**), plus the
docs and memory bank. **No backend file, no API contract, no new dependency, no new layer**; Pro, the
ticker/research dialogs and every server-owned number are untouched.

| Command | Result |
| --- | --- |
| `cd frontend && npm test` | `ℹ tests 71 · ℹ pass 71 · ℹ fail 0` (≈0.38 s, exit 0) — 66 → 71 with five `describeSignalRow` cases |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 131 modules transformed`, `✓ built in 211ms`, exit 0 |

Not run: a real-browser capture (headless Chrome still hangs on the seeded app here) and `dotnet test`
(nothing in `backend/` changed).

**What it built** *(the accordion described below was replaced by the row-opens-modal pass at the top of this file — the row content and `describeSignalRow` are unchanged, the panel now lives in `TickerDetailDialog`)*. `AdviceCardList` now renders **every** buyable pick in rank order as one
`<button aria-expanded>` row — rank, company name, ticker, verdict, entry chip, drift, `Buy … · Target …
· Cut-loss …` and the entry-timing line — with a single-open accordion panel holding the thesis, the
four-step `WavePlanGrid` (or the legacy `PlanSteps`), the hold line, the `OrderBox`, the win-chance meter,
the confidence line, the pre-mortem, `Practise This Trade` / `Full Details` and the *Show the math*
drawer. The top-three slice, the “Show N more” button and `RidingNowStrip` are gone; “inside the band”
became an `entryChip` on the row, sourced from the server's `EntryStatus`. `MarketDirectionHero` is a
**call bar** (traffic light + instruction + one sentence) with the gauge, reasons, sector flows, trust
line, summary cards and institutional tiles in one *Why this call* drawer whose collapsed pills preview
PSEi, cash and horizon. `describeSignalRow` in `plainAdvice.ts` composes only existing copy. The
`Simple | Pro` switch keeps its labels/persisted value and gained a `title` + `aria-description` hint.

**Decision.** The market call stays in Simple, but as one bar: dropping it leaves a list context-free on
a risk-off day, and keeping the hero re-creates the wall the list replaces.

## Session note (2026-11-26) — typeface is Outfit ("use Outfit font from google font instead")

Frontend only: `src/index.css`, `index.html`, `scripts/fetch-fonts.mjs`, `public/fonts/` (the new woff2 +
`OFL.txt`; the Google Sans Flex binary was deleted), and the three notices. **No backend file, no API
contract, no new dependency** (the fetcher uses Node's global `fetch`), no indicator/plan/fee/golden
moved. The vendoring contract is unchanged: the face is committed and preloaded, never CDN-linked.

| Command | Result |
| --- | --- |
| `node scripts/fetch-fonts.mjs` | `outfit-latin.woff2 32228 bytes` · `OFL.txt 4389 bytes`, exit 0; MD5 `98ccc2b…` |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 285ms`; `grep -c @font-face dist/assets/index-*.css` → **1**; `dist/fonts/` carries only the woff2 + `OFL.txt` |
| `cd frontend && npm test` | `ℹ tests 87 · ℹ pass 87 · ℹ fail 0` (≈0.37 s) |
| `python3 -m http.server` + `curl` | `/` `200 text/html`; `/fonts/outfit-latin.woff2` `200 font/woff2` (32,228 bytes) |
| headless Chrome, built app over `http://127.0.0.1:8732` (legal gate seeded, dark Pro) | 1280px and 430px both render in the new face with **no wrap/clip regression**; screenshots `/tmp/outfit-desktop2.png`, `/tmp/outfit-mobile2.png` |
| `document.fonts` probe | 1 face, `Outfit loaded`, `document.fonts.check("40px 'Outfit'")` → `true`; advance `A` = **27.84 px** at 40 px vs **25.78** for `ui-sans-serif, system-ui`; computed `body` family starts with `Outfit` |

**The measurement that shaped the change.** The upstream `Outfit[wght].ttf` cmap was parsed (throwaway
Node script, no new dependency): 360 glyphs, and **no** `₱` (U+20B1), **no** `▲`/`▼` (U+25B2/U+25BC).
`→` (U+2192) *is* in the font, but the served `latin` `unicode-range` omits it, so it still falls back.
Outfit's `latin-ext` sheet is the trap: its `unicode-range` lists `U+20B1` (inside `U+20AD-20C4`) yet the
font carries no such glyph — shipping it would add 14,760 bytes for zero usable glyphs. So `SUBSETS`
stays `latin` and `₱`/`▲▼`/`→` come from the system font, exactly as they did with Google Sans Flex.

**What it built**

1. **`public/fonts/outfit-latin.woff2` + `OFL.txt` (committed).** Outfit, variable `100 900`, `latin`
   subset, 32,228 bytes (14.8 kB lighter than Google Sans Flex), OFL 1.1 with the licence beside it
   (OFL §1 requires the licence to travel with a redistribution).
2. **`src/index.css`.** One `@font-face` (`font-display: swap`, the API's own `unicode-range`) and
   `--font-sans: 'Outfit', 'Inter', ui-sans-serif, …` — Inter kept as a local-install fallback,
   `--font-mono` untouched (tickers stay monospace).
3. **`index.html`.** `<link rel="preload" as="font" type="font/woff2" crossorigin>` for the latin file
   (`crossorigin` is required on a font preload even same-origin).
4. **`scripts/fetch-fonts.mjs`.** Re-pointed at `family=Outfit` / `ofl/outfit` and `outfit-<subset>.woff2`;
   it still reads the CSS with a desktop UA, **verifies the `wOF2` signature** before overwriting (an HTML
   error page can never replace a good binary), writes the licence, and `--check` prints the upstream URLs.
5. **The notices stay true.** `PRIVACY.md` §5 states the font is bundled rather than CDN-linked (the only
   page-load requests are to the desk's own API); `THIRD_PARTY_NOTICES.md` §4's *Bundled assets* table names
   Outfit and the measured coverage; `README.md` documents the asset and the command. No copy in the legal
   gate changed, so `CURRENT_LEGAL_VERSION` did **not** need a bump.

Out of scope (not done): a wordmark typeface for the logo, per-weight `.woff2` instancing, and any
change to `--font-mono` (tickers keep their monospace). Google Sans Flex was the face from earlier the
same day until this switch; no other CSS token or type-scale step moved.

## Session note (2026-11-26) — compliance hardening (is this government compliant?)

Prompted by "is this government compliant? am I not violating any laws as a developer?". Answered with a
technical compliance review rather than an opinion, then closed the three gaps that review called *one
action away* from mattering. **No indicator, plan level, fee, prompt, golden or API contract changed** —
the four endpoints kept every status code they had and gained two.

| Command | Result |
| --- | --- |
| `cd backend && NUGET_PACKAGES=$HOME/.nuget/packages dotnet build PseSignalDesk.slnx --nologo` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo` | `Passed! - Failed: 0, Passed: 464, Skipped: 1, Total: 465` (8 s) — 451 → 464 with 13 new cases |
| `cd frontend && npm test` | `ℹ tests 66 · ℹ pass 66 · ℹ fail 0` (≈0.42 s) — 60 → 66 with `operatorKey.test.ts` |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 189ms` |
| live smoke (`:5411`, throwaway DB, every upstream pointed at `127.0.0.1:9`, `ExpensiveRequestsPerHour=2`) | `GET /api/signals/dates` → **200** (uncapped); `POST run-now` → **503, 503, 429**; the 429 body is `application/problem+json` with `Retry-After: 3600` |
| live gate proof (`:5412`, Python listener that accepts and never answers, 30 s timeout) | first `run-now` hangs inside the fetch, second concurrent `run-now` → **409** `application/problem+json` "The desk is already running a job" / `"first -> 503"` after the slow upstream timed out |

**What changed, in the order it matters**

1. **`LICENSE` (new).** Not open source: one personal non-commercial copy on a machine you control; no
   redistribution, hosting for others, selling or derivative distribution; "as is" + liability cap;
   termination on breach; explicit that market data is not licensed. The repo previously had only
   `THIRD_PARTY_NOTICES.md`, so `DISCLAIMER.md`'s warranty cap bound nobody.
2. **`DISCLAIMER.md` §7 (new) + §7/§8 renumbered to §8/§9**, and **`legalConsent.ts`** gained the matching
   "Written for one reader" card with `CURRENT_LEGAL_VERSION` bumped `2026-11-v1` → **`2026-11-v2`**, so
   every browser re-reads the gate. This is the one compliance point no code can enforce: Simple mode is
   deliberately *instruction-shaped* ("buy in this band", "cut here", "lock break-even at +1R"), which is
   clarity for one self-user and the exact shape of personalised advice for a third party. The text now
   says so, names RA 8799 / the SRC, and forbids running anyone else's money through the paper book.
3. **The licensed path is now operable.** `lib/operatorKey.ts` (new, React-free) decides the header; the
   `signalsApi` client spreads it in on `POST`/`PUT`/`PATCH`/`DELETE` from `VITE_OPERATOR_API_KEY`, and
   reads never carry it. `Compliance:AllowedHosts` replaces the loopback-only `AllowedHosts` **only** when
   `DeploymentMode` is `LicensedCommercial`, applied in `Program.cs` before `Build()` — previously a
   licensed deployment behind a domain answered `400` to everything, and the SPA answered `401` to every
   write.
4. **The expensive endpoints are bounded.** `DeskWorkGate` (singleton semaphore, `WebApi/Services`) makes
   `run-now`/`train`/`train-all` mutually exclusive (`409`), and `AddRateLimiter` gives those three plus
   `backtest` a fixed one-hour window (`Compliance:ExpensiveRequestsPerHour`, default 30, clamped 1–1000)
   answering `429` + `Retry-After` through an `OnRejected` ProblemDetails writer. `UseRateLimiter()` sits
   **after** `ComplianceGuardMiddleware`, so a refused caller never consumes the operator's budget.
   `DeskRateLimitPolicies.Expensive` is one constant shared by `Program.cs` and the attributes.

**Deliberately not done** (the audit's P0/P1 perimeter work, still open under *Remaining* in
`progress.md`): authentication on every endpoint (F-01), the origin/`Sec-Fetch-Site` guard (F-02), prompt
fencing for uploaded text (F-03), security headers + TLS enforcement (F-08), the `lookbackDays`/price
clamps (F-04/F-05), `0600` on the SQLite file (F-11). None of them is needed to keep the personal posture
honest; all of them are pre-hosting gates.


## Session note (2026-11-26) — responsive pass, 320px → 2560px

Prompted by "make the terminal fully responsive from 320px phones to ultra-wide monitors". Frontend only:
`index.css` + 19 components (`App.tsx`, `ui/Button`, `ui/Dialog`, `ui/Tabs`, `ui/TechnicalDisclosure`,
`TerminalHeader`, `SignalTable`, `AdviceCardList`, `DropPanel`, `RegimeStrip`, `MarketDirectionHero`,
`BacktestPanel`, `ModelTrainerPanel`, `RiskSizerBar`, `PortfolioDialog`, `ResearchDialog`,
`TickerDetailDialog`, `ScorecardDialog`, `BeginnerGuideDialog`). **No backend file, no API contract, no new
dependency, no new architectural layer** — every rule is addendum CSS or a class list.

| Command | Result |
| --- | --- |
| `cd frontend && npm test` | `ℹ tests 60 · ℹ pass 60 · ℹ fail 0` (0.15–0.19 s, exit 0) — run before, during and after |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 131 modules transformed`, `✓ built in ~190ms`, exit 0 — re-run after the `App.tsx` grid/Suspense restructure, after the sheet edits and after the final `xs:` sweep |
| built-CSS breakpoint audit | `@media (width>=30/40/48/64/80/96/120/160rem)` all emitted → `xs`, `3xl`, `4xl` are real |
| built-CSS utility audit | `.tap{` inside `@media (pointer: coarse)`, `.scroll-x{`, `.shell{`, `.text-fluid-hero`, `pb-safe`, `2.75rem`, `container-type` all present |
| container audit | `@container` root + `(width>=24/28/32/36/42/56/64/80rem)` rules for `@sm/@md/@lg/@xl/@2xl/@4xl/@5xl/@7xl` |
| `git status --porcelain` | the 20 intended modified paths; nothing deleted, no new file |

Not run: a real-browser capture at 320px or 2560px (headless Chrome still hangs on the seeded `dist/` page
here — see `techContext.md`), so the two extremes are reasoned from the emitted CSS, not observed pixels.
`dotnet test` was not re-run because no backend file changed.

**What it built.** Three new stops in `@theme` (`xs` 30rem, `3xl` 120rem, `4xl` 160rem); `.shell` as the
single `clamp()` gutter (replacing `px-3 py-4 sm:px-5 sm:py-6`) plus `env(safe-area-inset-left/right)` on
`body`; `.text-fluid-hero` / `.text-fluid-metric` for the two sizes that were wrong at both ends; `.scroll-x`
(momentum, `overscroll-behavior-x: contain`, a reserved 6px bar that now rests transparent until hover,
`:not(.no-scrollbar)` so the two utilities cannot fight
over `scrollbar-width`); `.tap` (44px floor, `pointer: coarse` only) on `Button`'s base and the compact row
actions; `@container` roots on `DialogContent`, the advice card and `DropPanel`, with the inner grids moved
from viewport prefixes to `@sm:`/`@md:`/`@lg:`/`@xl:`/`@4xl:`/`@5xl:`/`@7xl:`; `dvh` sheet heights, the
`3xl` width steps, a prose-measure override for the guide sheet, `xs:grid-cols-3` on every 2→6 tile ladder,
and a `3xl:grid-cols-9` tape / `3xl` Pro-sidebar (`22rem`, `26rem` at `4xl`) whose panels then reflow by
container rather than by window.

**Two traps found and recorded** (`systemPatterns.md` conventions + `techContext.md` gotchas): `cn()` cannot
arbitrate `hidden` against a breakpoint display utility (the later media query wins, so a control meant to
stay hidden until `md` reappears at `sm` — put the visibility on a wrapper), and a container variant silently
falls back to its base column count when no ancestor is a container root.

Next: the visual capture at 320 and 2560 plus the VoiceOver/NVDA pass (both still open under *Remaining* in
`progress.md`); nothing is committed — the operator asked for no commits unless explicitly requested.

## Session note (2026-11-26) — `address already in use` on :5236

Prompted by the debugger aborting with `System.IO.IOException: Failed to bind to address
http://127.0.0.1:5236: address already in use.` (inner `SocketException`). One `.vscode` task edited
plus the memory bank — **no application code, no API contract, no dependency**.

| Command | Result |
| --- | --- |
| `lsof -nP -iTCP:5236 -sTCP:LISTEN` | PID `59738` on **both** `127.0.0.1:5236` and `[::1]:5236` |
| `ps -o pid,ppid,stat,lstart,command -p 59738` | `PPID 1`, `STAT S`, started 11:58:37, `bin/Debug/net10.0/PseSignalDesk.WebApi` — a **debuggee apphost** orphaned 3h55m earlier (no `dotnet run` parent) |
| `curl -sv --max-time 3 http://127.0.0.1:5236/health` | connected, request sent, **0 bytes received**, timed out — the host was hung, not serving |
| `kill -TERM 59738` | **still alive after 3 s and still holding both sockets** — graceful shutdown could not complete |
| `kill -9 59738` | process gone, `lsof` empty, `curl` exit **7** (connection refused), real `socket.bind(('127.0.0.1', 5236))` **OK** |
| `ASPNETCORE_URLS=http://localhost:5236 … dotnet run --no-launch-profile --no-build` | `Now listening on: http://localhost:5236`, `Application started`; `GET /health` → **`200`**; test instance then stopped, port left free for F5 |
| hardened task, path 1 (port free) | `:5236 is already free` · `:5236 refuses connections — ready for F5`, exit 0 |
| hardened task, path 2 (SIGTERM-ignoring listener on :5236) | `freeing :5236 — SIGTERM to 42311` → `:5236 still held by 42311 after 6s (hung host ignores SIGTERM) — SIGKILL` → `:5236 is free now`, exit 0 |
| `python3 -c "json.load(open('.vscode/tasks.json'))"` | parses, command 764 chars |

**What changed**

1. **`.vscode/tasks.json` → `backend: free port 5236`.** The old command sent one SIGTERM, slept 2 s
   and printed `lsof` output — which, on the hung host above, would have reported a *failure* with no
   remedy. It now: returns early when nothing listens; SIGTERMs and polls `lsof` for up to 6 s;
   **falls back to `kill -9`** and re-checks; exits `1` only if the port is still held (that means a
   second *live* debug session, which the operator must stop); and closes with a `curl /health`
   probe so the task's last line states whether the port is bindable.
2. **`techContext.md`** — the leftover-host gotcha now names both culprits (`dotnet run` *and* an
   orphaned debuggee apphost), records the observed SIGTERM-ignoring hang, and gains the
   `--no-launch-profile` trap (`ASPNETCORE_URLS` unset → the host lands on **`http://localhost:5000`**,
   which is how the first verification attempt silently "failed" to listen on 5236).

Verified and left free: nothing is listening on `:5236` now, so F5 binds immediately. The port is not
owned by this session — the app is not running.


## Session note (2026-11-26) — brand mark and icon set

Prompted by "implement a fitting favicon + logo". Five frontend files plus `index.html` and `package.json`;
**no backend file, no API contract, no new dependency** (the generator writes PNG/ICO through `node:zlib`).

| Command | Result |
| --- | --- |
| `cd frontend && npm run icons` | `favicon.svg 704 bytes` · `favicon.ico 1466 bytes (16/32/48 px)` · `apple-touch-icon.png 1319 bytes (180 px)` · exit 0 |
| `file public/favicon.ico` | `MS Windows icon resource - 3 icons, 16x16 … 32x32 … with PNG image data, 32 bits/pixel` |
| ICO entry extraction (`node` + the header directory) | 3 entries, each a valid `PNG` blob at offset 6/…; `sips` reads the 180px touch icon as `180 x 180` |
| `cd frontend && npm test` | `ℹ tests 60 · ℹ pass 60 · ℹ fail 0` (≈0.2 s, exit 0) — 55 → 60 with `deskMark.test.ts` |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 304ms`, exit 0; `dist/` carries `favicon.ico`, `favicon.svg`, `apple-touch-icon.png` |
| `vite preview --port 5199 --host 127.0.0.1` + `curl` | `index 200 text/html` · `favicon.svg 200 image/svg+xml` · `favicon.ico 200 image/x-icon` · `apple-touch-icon.png 200 image/png` |
| headless Chrome screenshot of a static `/tmp` preview | 36px and 44px badges in **both** palettes next to the wordmark, plus the real 16/32px bitmaps in a light and a dark tab strip |

Not run: a screenshot of the **running app**. Headless Chrome hangs on the seeded `dist/` page in this
environment (it produced files only for static `file://` pages), so the header was checked through a static
preview of the same markup and palette rather than the live React tree. `dotnet test` was not re-run because
no backend file changed.

**What it built**

1. **`src/lib/deskMarkGeometry.ts` (new, zero imports).** The one description of the mark — "the desk tick":
   three ascending PSE candlesticks, oldest on the left — as data: 32-unit viewBox, per-candle `center` /
   body / wick / `opacity`, body 6 units, wick 1.6 units overhanging 3.5, tile radius 7, and the three baked
   colours (`#3ce6a8` mint, `#0a1e1c` = mint-400 at 10% over ink-950, i.e. the header badge's own tint).
2. **`src/components/DeskLogo.tsx` (new).** `DeskMark` renders the candles in `currentColor` over a
   `mint-400/10` tile with a `mint-400/30` ring — the exact badge classes from the old `PS` div — at `sm`
   (`size-9 rounded-lg`, phone) and `md` (`size-11 rounded-xl`, desktop). `aria-hidden` and no props beyond
   `size`, because the `<h1>` already names the desk.
3. **`scripts/generate-icons.mjs` (new, zero dependencies).** Imports the geometry straight from the `.ts`
   file (Node 24 type stripping), supersamples the rounded rects 8×8 (≤48px) / 4×4, composites the mint over
   the opaque tile, deflates the scanlines with `node:zlib`, and writes the PNG, a hand-built ICO container
   (16/32/48, PNG entries) and the SVG. `--preview <path>` dumps a 512px PNG.
4. **`public/favicon.svg`, `public/favicon.ico`, `public/apple-touch-icon.png` (new, committed).** One drawing,
   three files. The 180px touch icon is a **full-bleed opaque square** because iOS masks it itself and paints
   transparent corners black.
5. **`index.html`.** `link rel=icon` (ico → svg) + `apple-touch-icon` + `application-name` /
   `apple-mobile-web-app-title`; the `.ico` stays because Safari before 26 and iOS Safari ignore SVG favicons.
6. **`TerminalHeader.tsx`.** Both `PS` divs (`:329` phone, `:383` desktop) are now `<DeskLogo size="sm" />`
   and `<DeskLogo />`; nothing else in the header moved, so the two-row layout is untouched.
7. **`lib/__tests__/deskMark.test.ts` (new, 5 cases).** Three candles, strictly ascending bodies/wicks, every
   shape inside the tile and the trio centred, neighbouring bodies never closer than 2 units (at 16px a merge
   reads as one blob), and exactly one full-strength candle.

**Design decisions worth keeping.** Body radius is deliberately small (a pill body reads as a map pin); the wick
is thin with a long overhang (a thick nub turns the trio into three batteries at 512px); emphasis is group
`opacity`, never `fill-opacity`, so a wick crossing its own body does not double-darken; and the tile is baked
dark rather than `prefers-color-scheme`-adaptive, so the tab, the home screen and the header badge are the same
object in both palettes.

Out of scope (not built): a wordmark lockup, `site.webmanifest` + 192/512 install icons, `og:image`, an
adaptive favicon, and the mark on the legal gate or the guide sheet.


## Session note (2026-11-26) — header visual organization

Prompted by "content has no proper visual organization" on the desktop command bar. Three frontend files
plus the memory bank; no backend file, no API contract, no new dependency and no new architectural layer.

| Command | Result |
| --- | --- |
| `cd frontend && npm test` | `ℹ tests 55 · ℹ pass 55 · ℹ fail 0` (0.34 s, exit 0) |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 129 modules transformed`, `✓ built in 231ms`, exit 0 |
| `npm run preview -- --port 5199 --host 127.0.0.1` | `index:200`, serves `assets/index-BTiMI5v1.js`; server stopped afterwards |
| built CSS inspection | `sm:h-10`, `sm:h-full`, `bg-mint-500`, `text-ink-950` all emitted |

Diagnosis: the desktop bar mixed **25px** (both switch groups, collapsed under `sm:min-h-0`),
**36px** (`More`) and **40px** (buttons, select) in one row; six near-identical tiles carried no grouping;
and identity (≈504px) + controls (≈827px) could not fit between 1024 and ~1439px, so the whole cluster
wrapped under the logo. The switch groups were also the last 10px uppercase labels left in Simple mode.

What changed:

1. `SegmentedControl` — one component behind `ThemeSwitch` and `ViewModeSwitch`, with a `sm:h-10` frame and
   `sm:h-full` pills that carry `.ui-button` (so the Simple type floor reaches them). `More` is `h-10`;
   `TabsList`/`TabsTrigger` use the same frame pair, so dialog rails match their 40px buttons too.
2. Desktop row 1 = identity + trading day + divider + `My Trades` + the filled `Run` + `More ▾`; row 2 =
   the four horizon tabs (helper label only from `xl`) + the two appearance switches + a quiet `N days saved`.
3. `Button` gains an opt-in `variant="cta"` (filled `mint-500` / `ink-950`, AA in both palettes), used only
   by the header Run on phone and desktop; `primary` keeps its previous look everywhere else.
4. `More` groups *Learn* / *Tools*; the tagline is one `truncate` line with the full sentence on `title`;
   the 10px uppercase sessions/RAG sentence was deleted (the footer already states fees + Manila time).
5. The tablet-only `Check a Stock` / `Past Results` pills were removed — they squeezed the horizon rail
   until `Long-Term (1+ Yr)` was clipped and wrapped their own labels; both actions live in the ☰ sheet.

Verified in a real browser for the first time: a static copy of `dist/` was served from `/tmp` with
`psedesk.legalAcceptedVersion` seeded, then captured with headless Chrome at 390 (inside a 390px iframe,
because headless Chrome clamps `--window-size` to 500px), 768, 1024, 1280 and 1440 Pro. Every header
control measured 40px, row 1 never wrapped, all four horizon tabs were visible at 768+, and the light CTA
sampled `#0a6f4d` on `#f3f6fb`.

Deliberately not done: the page-body hierarchy pass (tracked as **Phase 2** under *UI/UX follow-ups* in
`progress.md`), an icon-only theme toggle (this audience needs the visible state), and any restyle of
`primary` outside the header. Still not run: 320px, 2560px and a VoiceOver/NVDA pass.

## Session note (2026-11-26) — UI/UX legibility pass

A frontend-only pass, prompted by "what makes a good UI/UX for this type of app?". Seven files under
`frontend/src` changed plus one new suite; **no backend file, no API contract and no server number moved**.

| Command | Result |
| --- | --- |
| `cd frontend && npm test` | `ℹ tests 55 · ℹ pass 55 · ℹ fail 0` (≈0.3 s, exit 0) — 49 → 55 with `formatters.test.ts` |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 129 modules transformed`, `✓ built in 235ms`, exit 0 |
| `npm run dev -- --port 5199 --host 127.0.0.1` | `index:200`; `App.tsx` and `AdviceCardList.tsx` transform; server stopped afterwards |
| built CSS inspection | `.simple-label` 0.75rem (old 0.6875rem gone), `.simple-note`, `.run-progress` + keyframes + reduced-motion override, `sr-only` all emitted |
| `git status --porcelain` | `M App.tsx`, `M AdviceCardList.tsx`, `M RegimeStrip.tsx`, `M TerminalHeader.tsx`, `M ui/Button.tsx`, `M index.css`, `M lib/formatters.ts`, `?? lib/__tests__/formatters.test.ts` |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo` | `Passed! - Failed: 0, Passed: 451, Skipped: 1, Total: 452` (8 s, exit 0) — regression check, no backend file changed |

Not run: a real browser/screen-reader pass (no jsdom or component-test harness exists; adding one would be
a new dependency, which the memory-bank rules forbid without a recorded decision).

**What it fixed, in priority order** (from the audit in the same conversation):

1. **Nothing was announced.** `grep -rn 'aria-live\|role="status"\|aria-busy' src` returned **zero** hits, so a run result, an amber stale-data line or a failure was silent for screen readers. `App.tsx` now mounts one `aria-live="polite" aria-atomic` node from the first render; `Button` sets `aria-busy`; the Pro "Refreshing…" line is a `role="status"`.
2. **The smallest text explained the biggest number.** 262 occurrences of `text-[9px]`/`text-[10px]` (46 at 9px) sat on the Simple reading path. `.simple-label` is now 12px and a new `.simple-note` (13px / 1.55) replaced every 9–10px explanatory line in the advice card, order box, watch list and card headers. Both rules are scoped to `[data-view-mode='simple']`, so Pro density is unchanged.
3. **`run-now` looked hung.** It is a minutes-scale operation (a few hundred PSE Edge POSTs + four model calls) behind a disabled button. A strip under the header now counts elapsed seconds (`formatElapsedSeconds`) beside an indeterminate bar and states that the previous session stays on screen until the new one lands. It narrates elapsed time only — never a stage or percentage the server did not confirm.
4. **Simple cards carried two bordered meter blocks.** The promised win-chance meter is now full width; confidence folded into one line ("Desk confidence 82 / 100 · …") with its plain sentence, and the raw score remains a `TechRow` in the drawer.
5. **Colour could be the only channel.** `directionGlyph` / `formatDeltaPercent` / `formatDeltaBasisPoints` now prefix every toned 20D delta (USD/PHP, US 10Y bps, Brent, EPHE, rotation RS) with `▲`/`▼` — insurance against the reversed red-up/green-down palette common in PH broker apps and against colour-vision deficiency.
6. **Unit and absence discipline is now tested.** `formatters.test.ts` pins "a value always carries its unit" and "unreported renders `—`, never `0`" for `formatPrice`, `formatCompactPeso`, `formatPercent`, `formatRatio`, the delta formatters and the elapsed clock.

Deliberately **not** done: a stage-by-stage progress estimate (would fabricate what the server has not
reported), any new dependency, and any colour-semantics change (needs the 3–5 reader check recorded
under *Remaining* in `progress.md`).


## Session note (2026-11-26) — "where are the tickers?"

Read-only inventory; no source file changed. Two different lists exist and they are easy to confuse:

| List | Lives in | Reaches the browser via | Size / state |
| --- | --- | --- | --- |
| **Tracked universe** (static metadata, no prices) | `backend/src/PseSignalDesk.Infrastructure/MarketData/PseTickerCatalog.cs` → `PseTickerCatalog.All` | `GET /api/research/catalog` → `ResearchController.GetCatalog()` → `TickerResearchService.GetCatalog()` → `IMarketDataProvider.GetCatalog()` | **64 names** (verified live: ICT … RCR) — ⚠️ **superseded 2026-12-01**: the *traded* universe is now `PseEdgeCompanyDirectory` (283 equities live); this catalog is naming metadata only |
| **Tickers on the desk** (the ranked book) | SQLite `SignalItems.Ticker` rows joined to `SignalRuns` | `GET /api/signals/latest?horizon=…` → `run.items[].ticker` | whatever the last stored run for that horizon produced |

Rendering: Pro → `frontend/src/components/SignalTable.tsx`; Simple → `AdviceCardList.tsx` (one row per signal under `MarketDirectionHero`'s call bar; the row opens the detail sheet); detail sheet → `TickerDetailDialog.tsx`; catalog search → `ResearchDialog.tsx` + `lib/pseNicknames.ts`.

Local `backend/src/PseSignalDesk.WebApi/pse_signals.db` at the time of the check: runs **14 (WEEK, 9 names)** and **15 (MONTH, 10 names)**, both `RunDate 2026-11-25`; **no DAY or YEAR run**, so those two horizons legitimately render the "Market data loaded, no signal run yet" empty state. `DailyMarketSnapshots` 1 row / `StockDailyMetrics` 60 rows, all `2026-11-25`.

Verified commands:
- API on a throwaway DB (`Data Source=/tmp/psedesk-tickers.db`, port 5399, `KnowledgeBase__IndexOnStartup=false`): `/health` `200`; `GET /api/research/catalog` `200` with **64** entries; `GET /api/signals/latest?horizon=WEEK` `200` with `run: null`, `dates: []` (fresh DB → no book, catalog still full). Throwaway DB removed afterwards; the real `pse_signals.db` was only opened read-only via `sqlite3 -readonly`.

## Verified in the fast-model fix (2026-11-26)

The operator's debugger showed two first-chance lines: `SignalGenerationException` in
`PseSignalDesk.Infrastructure.dll` and the same exception surfaced from `System.Private.CoreLib.dll`,
with `Ollama Cloud returned HTTP 404 (Not Found). {"error": "model 'qwen3.5:4b' not found. Try
glm-5.3-flash:cloud."}`.

| Finding | Evidence |
| --- | --- |
| **The fast-extraction default was never a cloud model.** | `GET https://ollama.com/api/tags` (Bearer user-secret key) → `200`, **25 models**: `deepseek-v4.1-flash`, `deepseek-v4.1-flash:1017`, `deepseek-v4-pro:0813`, `glm-5.2`, `glm-5.3`, `glm-5.3-flash`, `gpt-oss:20b/120b`, `kimi-k2.6/2.7-code/3/3.1-pro`, `mimo-v2.6-flash/pro`, `minimax-m3/3.1-flash`, `mistral-large-4`, `gemma4:31b`, `clef:27b`, `nemotron-3-super/ultra`, … — no `qwen3.5:4b`. |
| **The 404 is the *optional* pass, not the ranking.** | `POST /api/chat` with `qwen3.5:4b` → `404`; `deepseek-v4.1-flash` → `200`; `glm-5.3-flash` → `200`; `mimo-v2.6-flash` → `200`. The exception was caught by `EnrichWithFastExtractionAsync` (warning, run continues), which is why the run still produced a book — the debugger was reporting first-chance throw sites. |
| **`glm-5.3-flash` answers the real fast prompt.** | The exact fast system/user prompt (two candidates, `format: json`, `temperature 0.1`) → `200` and a parseable object: `{"summary": "In a BULLISH regime, ICT shows the cleanest structure: STAGE_2 uptrend … Avoid MER on dilution", "trap_flags": [...]}`. |
| **Embeddings are unavailable for this key, by design harmless.** | `POST /api/embed` with `nomic-embed-text`, `nomic-embed-text:latest` and even `glm-5.3-flash` → `401 {"error": "unauthorized"}`; legacy `/api/embeddings` → `404 path not found`. `OllamaEmbeddingClient` logs and returns `null`, so retrieval stays lexical. |

| Command | Result |
| --- | --- |
| `cd backend && dotnet build PseSignalDesk.slnx --nologo` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo` | `Passed! - Failed: 0, Passed: 451, Skipped: 1, Total: 452` (8 s, exit 0); the skip is the manual replay benchmark |
| `dotnet test … --filter FullyQualifiedName~OllamaSignalEngineTests` | `Passed! 4/4` — fast 404 keeps the ranking, one 404 per engine (latch), ranking 404 still `SignalGenerationException`, blank fast model makes no call |
| live `curl` probes (see the table above) | `/api/tags` `200` (25 models); `qwen3.5:4b` `404`; `glm-5.3-flash` / `deepseek-v4.1-flash` / `mimo-v2.6-flash` `200`; `/api/embed` `401` |

Not run in this pass: a full `run-now` past the LLM step (the fast prompt was exercised directly against
the live endpoint instead), and the frontend suites (no frontend file changed).

## What the fast-model fix changed

Four files plus the memory bank; no indicator, plan level, fee, prompt or golden moved.

- **`OllamaCloudOptions.FastExtractionModel`** default and **`appsettings.json`** → `glm-5.3-flash` (the model the provider itself pointed at, validated `200`); `README.md`'s env example follows.
- **`OllamaSignalEngine`** now separates "the endpoint answered non-success" from "the ranking failed": `SendChatAsync` throws a private `ChatResponseException(status, message)`, `SendRankingChatAsync` re-wraps it as `SignalGenerationException` with the identical text (the API's `502` contract is untouched), and `EnrichWithFastExtractionAsync` treats `404` as a configuration error — one warning naming the setting and the reasoning model, then `_fastExtractionUnavailable` (volatile) latches the pass off for the life of the engine, so the four horizons stop repeating the call.
- **New `OllamaSignalEngineTests`** (4 cases, stub `HttpMessageHandler` routed by the request body's `model`, no sockets): fast 404 keeps the book, one 404 per engine across two horizons, ranking 404 still `SignalGenerationException` with the upstream detail, blank fast model makes zero fast calls.

## Where the desk stands

A single-operator research desk for the Philippine Stock Exchange, with all four horizons live:

- **Ingestion.** Yahoo Finance v8 charts (`PSEI.PS` or an equal-weight heavyweight proxy, `PHP=X`, `{TICKER}.PS`) **plus the PSE Edge daily-history fallback that now supplies every PSE series** (Yahoo answers `404` for all `{TICKER}.PS`), PSE Edge filings (row-attributed, word-boundary matched), an optional official PSE Daily Quotation Report (live templates or operator upload) and three best-effort macro series (`^TNX`, `BZ=F`, `EPHE`). A session fetches everything in one fan-out and each download is reused for ten minutes (charts) / five (Edge pages) per request URL, so the four horizons of one run share one network call. No synthetic series and no demo tape exist.
- **Screening.** A deterministic quant pass (Wilder RSI-14, ATR-14, EMA-20, SMA-50/150/200, 52-week high, Weinstein stage, RS63d, ATR%, VCP, turnover/volume), a hard PHP 5M floor on **both** the average and the 20-session median turnover plus ≥16 active sessions, a top-25 cap, market breadth and sector rotation. History is read point-in-time: no live foreign-flow print and no filing dated or timestamped after the session's close.
- **Ranking.** One strict-JSON Ollama call per horizon, grounded in retrieved knowledge sections, then server-owned post-processing: unknown ticker / thesis-less / hard-trap discard, tick-grid normalisation, the `DAY` static band and net-R:R gate, drift recomputation, drop classification and citation verification.
- **Pricing.** `ProbabilisticEdgeService` owns the win probability, break-even rate, EV, Quarter-Kelly stake and `TRADE` / `SMALL_SIZE` / `WATCH_ONLY` verdict. An optional **promoted** per-horizon logistic model (a residual over the prior, ±6pp tilt, Kelly rescale) and a live calibration offset feed in; the desk memory (realized record, sectors that paid/bled, stop-outs, ranked factors) is printed into the prompt.
- **Sizing.** `OrderTicketCalculator` builds one ticket per pick from a `BookSizingSnapshot` (risk budget, free cash, heat, sector room, 2% of 20-day turnover, governor multipliers, the live-drift throttle, slippage/ADV participation, execution guidance), settles the fees including the PHP 20 commission floor, and routes a same-ticker order into a legal pyramid add.
- **Grading and replay.** The forward-outcome ledger grades only plans the tape actually filled; `BacktestService` replays the same rules causally (point-in-time filings, median liquidity, fees dated to each trade, gap-open stop fills) into a multi-slot, benchmarked equity curve with a rolling walk-forward refit.
- **Paper book.** A cash ledger with raise-stop, close, trim and pyramid merge, plus expectancy / profit factor / payoff telemetry, drawdown posture and alerts.
- **Terminal.** **Simple** (a compact call bar, then one row per trade signal; the row opens the ticker's detail sheet) and **Pro** (dense table and tiles) read one payload; an automatic day/night palette (light 06:00–18:00, dark overnight, no switch), bottom-sheet dialogs, card fallbacks from 320px up, a zero-dependency SWR cache with intent preloaders, and a first-run legal gate.
- **Knowledge base.** 8 built-in documents / 46 sections in SQLite, BM25 + cosine RRF retrieval with mandatory guardrails and horizon/sector/trap boosts, optional embeddings, and uploads behind a rights attestation.

## Verified in the Yahoo-delisting pass (2026-11-26)

The operator hit `MarketDataUnavailableException` — "No PSEi index series … 0 of 12 constituents" — on a healthy network. The cause is upstream: **Yahoo stopped publishing PSE equities.**

| Finding | Evidence |
| --- | --- |
| **Every PSE equity chart is gone from Yahoo.** | `query1.finance.yahoo.com/v8/finance/chart/JFC.PS` (and `SM.PS`, `TEL.PS`, `BDO.PS`, …) → `404` "No data found, symbol may be delisted"; `PSEI.PS?range=1y` → `200` with a sparse legacy series (~quarterly) and a live `regularMarketPrice`, but no bar on the session date. |
| **The Yahoo workarounds do not exist.** | A crumb/cookie handshake, the mirror host `query2` and the Yahoo search endpoint all return the same `404`; search only resolves the symbol, never a chart. |
| **PSE Edge still publishes the exchange's own daily bars.** | `autoComplete/searchCompanyNameSymbol.ax?term=JFC` → `cmpyId 86`; `companyPage/stockData.do?cmpy_id=86` → `security_id 158`; `POST common/DisclosureCht.ax` with `{cmpy_id, security_id, startDate, endDate}` → `chartData[{OPEN,HIGH,LOW,CLOSE,VALUE,CHART_DATE}]` back 3–5 years (283 sessions for `date=2026-11-25`). |
| **Edge reports peso value, not share volume.** | `VALUE` is the exact turnover; `VALUE / ((HIGH+LOW+CLOSE)/3)` reproduces the exchange's own share count within ~0.01% on a real JFC print, which keeps `Close × Volume` equal to the turnover the PHP 5M floor is measured on. |
| **Edge has no index series at all.** | `psei/form.do` is a company-news search (`/psei/search.ax`), `index/form.do` a company lookup, and `?term=PSEI` answers `[]` — so the equal-weight proxy of 12 heavyweights stays the only live path for regime, breadth and realised volatility. |
| **The extra cache traffic exposed a real cache race.** | `MarketDataCache.EvictOldest` dereferenced an entry whose value a concurrent `Clear()` had already removed → `NullReferenceException` → `GET /api/research/RCB` answered `500` mid-session. Reproduced in a stress probe in 133 ms, then fixed and pinned by a test. |

| Command | Result |
| --- | --- |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo` | `Passed! - Failed: 0, Passed: 447, Skipped: 1, Total: 448` (8 s, exit 0); the skip is the manual replay benchmark |
| `dotnet build PseSignalDesk.slnx --nologo` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `curl` probes against the live feed | `JFC.PS` / `SM.PS` / `TEL.PS` / `BDO.PS` → `404`; `PSEI.PS` → `200` with `regularMarketPrice` and a sparse legacy series; all three Edge endpoints → `200` |
| fresh-DB smoke run (`Data Source=/tmp/psedesk-fresh.db`, port 5299), `POST /api/signals/run-now?date=2026-11-25` | reached the LLM step (`400 Ollama Cloud is not configured`) with **280 Edge chart POSTs / 284 Yahoo `.PS` requests / 0 failures**, **283 daily bars** per ticker, the proxy note *"The PSEi index has no live history; reading the 11/25/2026 trend from an equal-weight proxy of 12 PSE heavyweights"*, and 4 honest skips (`VLL` 2026-06-01, `RRHI` 2026-07-10, `VREIT` 2026-06-01, `RCB` one session behind — all stale on Edge itself) |
| `GET /api/research/JFC` on the same build | `200` — close `147.20`, turnover `₱72,828,984`, `rsi14 49.67`, `sma200 156.84`, `maxDrawdown252dPct 44.39`, `asOfDate 2026-11-25`, `dataSource live` |
| `GET /api/research/{RCB,VLL,RRHI,VREIT}` | `RCB` `200` after the cache fix (was `500`); `VLL`/`RRHI`/`VREIT` `503` **"no live chart with 200 sessions"** — correct, Edge stopped printing them |
| `dotnet test … --list-tests` (delta) | +8 provider tests (`PseMarketDataProviderTests` 22 → 28) and +1 cache race test (`MarketDataCacheTests` 8 → 9) |

Not run in this pass: any run past the LLM step (`OLLAMA_API_KEY` unset), and the frontend suites (no frontend file changed).

## What the Yahoo-delisting pass changed

Four files, all in the *feed* layer; no indicator, plan level, fee or golden moved.

- **`PseEdgeHistorySource`** (new, `internal`) + `EdgeBarFetch(Bars, Failure)`: resolve (symbol search → `cmpyId`, company page → `security_id`) then one chart POST, parsed into one bar per session, 10-minute `MarketDataCache` TTL per call, per-request timeout, and every failure returned as a reason instead of thrown.
- **`PseMarketDataProvider.WithEdgeHistoryAsync`** is the seam, called at exactly three points (single-symbol research, the stock fan-out, the proxy constituent fetch) and only when the Yahoo chart is unavailable or shorter than the caller's requirement. A replacement logs `Reading {TICKER} from PSE Edge ({n} daily bars) because …`; a short Edge series now reports `PSE Edge: {count} bar(s), newest {date}.` instead of a blank reason (the live run printed `PSE Edge: .` before this fix).
- **`MarketDataOptions`** gained `EnablePseEdgeHistory` (default `true`), `PseEdgeChartUrl`, `PseEdgeSymbolSearchUrl`, `PseEdgeCompanyPageUrl`, mirrored in `appsettings.json`; `EnablePseEdgeHistory = false` keeps the strict Yahoo-only contract.
- **`MarketDataCache.EvictOldest`** filters a value that a concurrent `Clear()` already removed before sorting, so eviction can no longer fault a request.


The operator pasted the debugger output of a failing `run-now`: `MarketDataUnavailableException`, "equal-weight heavyweight proxy could only use **0 of 24** constituents (6 required)" with `PSEI.PS: 0 bar(s), 200 required` listed **twice** and duplicated/scrambled constituent names.

| Finding | Evidence |
| --- | --- |
| **The upstream really is degraded here** (so the `503` was correct *at that time*, not a code fault — the Yahoo-delisting pass above then found the cause and the fix). | `curl` to `query1.finance.yahoo.com/v8/finance/chart/PSEI.PS?interval=1d&range=1y` → `200` with `regularMarketPrice: 5465.79` and **exactly 1 timestamp/close**; `SM.PS`, `TEL.PS`, `BDO.PS`, `JFC.PS` → **404**; after ~6 chart calls every symbol (incl. `AAPL`, `EPHE`) → **429 Too Many Requests**. |
| **`ConfigurationBinder` appends instead of replacing.** | `MarketDataOptions` initializes `IndexYahooSymbols`/`IndexProxyConstituents`; the shipped `appsettings.json` repeats both lists, so binding produced **2** index symbols and **24** constituents. Pinned by `MarketDataOptionsTests.Normalize_undoes_the_doubling_a_real_configuration_section_causes` (asserts 2/24 raw → 1/12 normalised). |
| **The failure message raced.** | `FetchProxyConstituentBarsAsync` had 24 tasks appending to one shared `List<string>`; that is why the reasons were duplicated *and* out of order. |

| Command | Result |
| --- | --- |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo` | `Passed! - Failed: 0, Passed: 439, Skipped: 1, Total: 440` (7 s, exit 0); the skip is the manual replay benchmark |
| `dotnet test … --list-tests` | 440 rows over 32 test files (`PseMarketDataProviderTests` 22, `MarketDataOptionsTests` 4) |
| `dotnet build PseSignalDesk.slnx --nologo` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| smoke run: `ASPNETCORE_URLS=http://127.0.0.1:5299 … Data Source=/tmp/psedesk-verify.db KnowledgeBase__IndexOnStartup=false dotnet bin/Debug/net10.0/PseSignalDesk.WebApi.dll`, then `POST /api/signals/run-now?horizon=WEEK` | `/health` `200`; the run answered `503 Market data unavailable` with **"could only use 0 of 12 constituents (6 required): PSEI.PS: 0 bar(s), 200 required; TEL: HTTP 404 for TEL.PS; SM: …; GLO: HTTP 404 for GLO.PS. The live market feed is unavailable."** — one entry per distinct constituent, configured order, no double period. Throwaway DB and process removed afterwards; the real `pse_signals.db` was never opened. |

Not run in this pass: anything that needs a healthy Yahoo feed (a real Top-10 run, DQR live templates, the replay benchmark), and the frontend (`npm test` / `npm run build` — no frontend file changed).

## What the feed-diagnostics pass changed

Three defects, all in the *failure* path (the success path is byte-identical — no golden moved, no plan level or fee changed):

- **Normalised symbol lists (`MarketDataOptions.Normalize()`, `DistinctNonBlank`).** `ConfigurationBinder` adds a bound section to a collection the class already initialized, so a section that repeats the defaults doubles the list. `MarketDataOptions.Normalize()` trims, drops blanks and de-duplicates (`IndexYahooSymbols`, `IndexProxyConstituents`, `PseDailyQuotationUrlTemplates`, case-insensitive, first spelling wins), and `Program.cs` applies it in a `PostConfigure` on the `MarketData` options registration. An operator can still *extend* a list from configuration — a repeated entry is simply read once.
- **The provider normalises again in its constructor** into `_indexSymbols` / `_proxyConstituents`, so a hand-built `Options.Create(new MarketDataOptions())` (every test, any DI-free caller) fetches one download per distinct symbol and reports an honest `of N constituents`.
- **Deterministic, thread-safe failure reasons.** `FetchProxyConstituentBarsAsync` now returns a `ProxyConstituentFetch(bars, reason)` per constituent and collects the reasons **after** `Task.WhenAll`, in configured order — no shared `List<T>` written by parallel tasks, no duplicated or shuffled entries. `JoinReasons` trims the period each reason already ends with so the `503` detail does not print `GLO.PS..`.
- **Behaviour is unchanged where it matters:** the index still needs 200 bars, the proxy still needs 6 of the configured heavyweights, and nothing is fabricated — the upstream outage still answers `503`.

## Verified in the performance pass (2026-11-26)

| Command | Result |
| --- | --- |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo` | `Passed! - Failed: 0, Passed: 433, Skipped: 1, Total: 434` (7 s, exit 0); the skip is the manual replay benchmark |
| `dotnet test … -c Release --filter FullyQualifiedName~Benchmark_reports --logger "console;verbosity=detailed"` | **before** (3 runs) 6,554 / 6,327 / 6,224 ms, 1,708.4 MB allocated on every run; **after** (3 runs) 4,741 / 5,649 / 6,247 ms, 1,401–1,404 MB |
| same benchmark, published numbers | identical on both sides: DAY 48 trades / 89,975.20 / −10.02 %, WEEK 36 / 89,709.45 / −10.29 %, MONTH 30 / 88,919.05 / −11.08 %, YEAR 27 / 89,081.12 / −10.92 % |
| `git stash push -u -- backend/src`, then the golden suite against the **pre-optimisation** source | `Passed! 5/5` — the four replay goldens and the filter golden match the optimised tree byte-for-byte, i.e. the refactor moved no number |
| `dotnet test … --list-tests` | 434 rows over 31 test files (`MarketDataCacheTests` 8, `PseMarketDataProviderTests` 20, `QuantitativeFilterServiceTests` 38, `BacktestGoldenTests` 5, `QuantitativeFilterGoldenTests` 1) |
| `git status --porcelain` | the intended 9 modified + 7 new paths only; all three comparison stashes popped (`git stash list` empty) |

The wall clock is noisy on this laptop — the three "after" runs span 4.7–6.2 s and one baseline run was as slow as the old median — so the **allocation** figure (1,708.4 MB → ~1,402 MB on every run, all four horizons) is the reliable signal; wall-clock is ~11 % faster on the medians and ~24 % on the best pair. Run the benchmark in `Release` only; the earlier `Debug` numbers (7.3 s vs 9.6 s) were noise, not a regression.

## Verified in the accuracy pass (2026-11-26 — counts as of that pass)

| Command | Result |
| --- | --- |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo` | `Passed! - Failed: 0, Passed: 416, Skipped: 0, Total: 416` (~1 s, exit 0) |
| `cd frontend && npm test` | `tests 49 · pass 49 · fail 0` (≈0.2 s) |
| `cd frontend && npm run build` | `✓ built in 248ms`, exit 0 |
| `ls backend/src/PseSignalDesk.Infrastructure/Migrations` | eleven migrations; `20261125212733_AddRobustLiquidityColumns` and `20261125214041_AddLiveDriftState` both present, `Up`/`Down` in place |
| `dotnet ef migrations script 20261125212733_AddRobustLiquidityColumns` | renders `LiveDrift TEXT NOT NULL DEFAULT 'STABLE'` and `LiveDriftGradedPicks INTEGER NOT NULL DEFAULT 0` |
| `sqlite3` against a **copy** of `pse_signals.db` | both `ALTER`s apply; `PRAGMA table_info` ends at `LiveDrift` / `LiveDriftGradedPicks` with the intended defaults |
| `dotnet run` on a throwaway DB (`Data Source=/tmp/psedesk-smoke.db`) | eleven migrations applied; `/health`, `/api/portfolio`, `/api/signals/latest?horizon=WEEK`, `/api/portfolio/order-ticket` all `200`; the real container resolves the new optional `SignalOutcomeService` dependency |
| `dotnet test … --list-tests` | 416 rows over 27 backend test files |

Not run in this pass: `dotnet ef database update` against the real SQLite file (the migrations apply at next startup through `Database.MigrateAsync`; the `AddLiveDriftState` SQL was instead rendered with `migrations script` and applied to a throwaway copy), and anything needing network.

## What the performance pass changed

Four layers, each gated on the snapshot suite added first:

- **Output equivalence first (Phase 0).** `SyntheticMarketFixture` (seeded, clock-free synthetic tape), `GoldenSnapshot` (approval-style file compare, `PSEDESK_UPDATE_GOLDEN=1` records), `BacktestGoldenTests` (four horizons, plus a `Skip`ped benchmark `[Fact]` that prints elapsed time and allocations) and `QuantitativeFilterGoldenTests`, with `Application/Golden/backtest_{DAY,WEEK,MONTH,YEAR}.json` + `quantitative_filter_metrics.json` checked in. Every later step had to leave these byte-identical.
- **A per-URL download cache (Phase 1a).** `MarketDataCache` (singleton, `TimeProvider`-injectable, bounded at 200 entries, oldest-`CreatedAt` eviction) caches the **task**, not the value, so concurrent callers share one HTTP GET; a failure is evicted before the exception escapes (never remembered); the shared fetch runs on `CancellationToken.None` while each caller waits with `Task.WaitAsync(token)`, and the download keeps its own `RequestTimeoutSeconds` timeout — an abandoned tab can neither cancel nor poison a shared download. Keys are the absolute URL (`chart:` 10 min, `edge:` 5 min), so `(symbol, window)` variants separate naturally and parsing (tick rounding, volume filter, date clamp) still runs per call. `IMarketDataProvider.InvalidateCache()` landed as a default no-op; `PseMarketDataProvider.InvalidateCache()` clears the map and `POST /api/signals/run-now` calls it.
- **One fan-out per session (Phase 1b/1c).** After the index fixes the session date, `FetchAsync` starts the FX series, the Edge pages, the DQR, the macro dials and the ticker charts together and `Task.WhenAll`s them; `FetchStocksAsync`/`FetchStockAsync` now take the disclosure `Task<…>` and await it only after their own chart lands. The disclosure path was restructured (`throwOnFailure` deleted: `DownloadDisclosureHtmlAsync` always throws, `FetchDisclosureHtmlAsync` caches, `TryFetchDisclosureHtmlAsync` is the best-effort wrapper). The typed client got a pooled `SocketsHttpHandler` (`AutomaticDecompression = All`, `UseCookies = false`, `PooledConnectionLifetime = 5 min`) and the catalog endpoint a one-hour client cache.
- **The O(B²) indicator work is gone (Phase 2).** `ComputeEmaSeries` is the single O(n) EMA (seed = `period`-bar SMA, `null` before it), used by `ComputeEma`, `BacktestService.BuildCausalEma20` and the replay's new `BuildEma20Series` (one series per ticker instead of one per bar); `EvaluateStock` calls `IsAscendingByDate` to skip its defensive sort and fills every trailing-20-session statistic (mean, median, active days, up/down volume, CMF, turnover) in one pass; the Weinstein prior average, the short ATR and Kaufman's efficiency window are summed by index; `ComputeMedianTurnover` sorts a reused `decimal[]`; `BacktestService` memoises the index regime per date in `regimeByDate`.

New tests: `MarketDataCacheTests` (8 — concurrency, no-refetch, failure-not-cached, TTL, abandoned caller, pre-cancelled, `Clear`, oldest eviction), two `PseMarketDataProviderTests` cache cases (reuse + `InvalidateCache`), two `QuantitativeFilterServiceTests` (`ComputeEmaSeries` matches `ComputeEma` on every prefix, `IsAscendingByDate`), five golden rows and the skipped benchmark.

## What the accuracy pass changed

Eleven accuracy/leakage gaps, five pillars:

- **Pillar 1 — point-in-time (core done).** `QuantitativeFilterService.EvaluateStock` takes `includeLiveForeignFlow` (replay/training pass `false`, so `NetForeignTodayPhp` is null in history) and scopes its own `stock.Disclosures` through `ScopeToSession`; `IsAvailableBy` drops filings dated after the session or filed after `PseTradingSessionRules.MarketClose` on the same day; `StockDisclosure.FiledAtPht` (`TimeOnly?`) carries the timestamp. **Remaining:** `CorporateActionAdjuster` (dividend/split via `events=div,split` + `adjclose`), listing dates in `PseTickerInfo` for survivorship, macro-series retention (`^TNX`, `PHP=X`).
- **Robust liquidity.** `StockDailyMetric.MedianTurnover20dPhp` + `ActiveTradingDays20d`, `ComputeMedianTurnover20d`, `MeetsLiquidityFloor(avg, median, active)` (median ≥ floor **and** ≥16 active sessions, mean-only fallback for legacy `0`/`0` rows), wired into `SelectCandidates`, both `IsEligible` gates and `TickerResearchService`. Migration `AddRobustLiquidityColumns`.
- **Pillar 2 — volume/lookback gates.** `MoneyManagerTrainingService.DefaultLookbackCalendarDays` 1080 → 1820 (five years); horizon `MinimumVolumeRatio` now DAY 1.2 / WEEK 1.2 / MONTH 1.1 / YEAR 1.0 (relaxed from an intended 1.0/0.8 after the replay and training suites failed); `WeekdaySessionsBetween` delegates to the holiday-aware `PseTradingSessionRules.TradingSessionsBetween`.
- **Pillar 4 — walk-forward friction.** `BuildCandidate` and `LabelOutcome` are date-aware, stops fill at the gap open (`ResolveStopFillPrice`), and every fee call in `Simulate` passes the session date (`ComputeRealizedNetPnlPhp(shares, entry, exit, entryDate, exitDate)`, `ComputeInitialNetRiskPhp(..., tradeDate)`). Pre-CMEPA history pays the 0.60% sale tax it really paid. Walk-forward *folds* (multiple disjoint train/test windows) are **not** done — the replay still refits a single rolling model.
- **Pillar 5a — sizing.** The commission floor (PHP 20 + 12% VAT, ~PHP 8,000 gross/leg) makes per-share identities wrong on small clips, so `OrderTicketCalculator` publishes settled `NetRiskPhp`/`NetRewardPhp` and steps whole lots down until the risk fits, refusing with `"cannot carry a {lot}-share lot"` when one lot already exceeds the budget.
- **Pillar 5b — live drift (logic + wiring).** `LiveDriftPolicy` (pure, `MinimumGradedPicks` 15, win-rate gap in percentage points, expectancy gap in R, hysteresis) plus `OrderTicketContext.LiveDrift*`; the multiplier is applied **after** the `[0.50, 1.50]` governor clamp so `HALTED` reaches 0.00x. The `Classify` unit bug (fraction-vs-percentage-points) is fixed. **Now wired:** `SignalOutcomeService.EvaluateLiveDriftAsync(horizon)` grades the last 30 realized picks against the promoted model's own `ValidationWinRate` / `ValidationExpectancyR`, persists the verdict on `TrainedHorizonModel.LiveDrift` / `LiveDriftGradedPicks` (so the release hysteresis survives a restart) and returns a `LiveDriftSnapshot`; `PortfolioService.GetBookSizingSnapshotAsync(ct, horizon)` evaluates it once per book and `BookSizingSnapshot.For(ticker)` stamps every ticket. The pipeline, the terminal envelope and the research endpoint pass their horizon; a prior-priced book and the horizon-less portfolio ticket stay `STABLE`. A ledger read failure is logged and leaves the ticket unthrottled rather than failing the page.
- **Pillar 3 — calibration.** `SelectLambda` scans the L2 grid on a nested chronological inner split (`InnerTrainFraction = 0.80`, same purge) and only then reads the held-out slice for the promotion gate; thin slices fall back to the strongest regularisation instead of peeking.

Still open from the wider plan: `FeatureKeysJson` per-horizon schema persistence, `OllamaTopPick` audit-only fields, `PseDisclosureClassifier` category extensions, frontend unions (`types/signals.ts`, `plainAdvice.ts`), `InvalidationFirstPlanBuilder` / pipeline inversion, `TradeExitLadderPolicy` unification.

## Invariants that must not be relaxed

- **The server owns every invariant.** Prices, tick rounding, board lots, the static band, the net-R:R gate, sizing, odds, verdicts, drift, drop category, citations and the bear-case fallback are computed in code after the model answers. The model never supplies a probability, a size or a drift status.
- **Fees are per leg *and* dated, because the tax changed.** `BuyLegFeeRate` 0.295% and `SellLegFeeRate` 0.395% (the sell leg carries the 0.10% stock transaction tax) sum to `RoundTripFeeRate` 0.690% — but only on or after `CmepaEffectiveDate = 2025-07-01`. `StockTransactionTaxRate(date)` returns 0.60% before it, so historical calls take their own date. The commission floor (PHP 20, +12% VAT) means risk is settled pesos, never `shares × spread`.
- **A replay sees only what had printed.** No live foreign-flow print, no disclosure dated after the session, and nothing filed after the close on the session's own day; a stop fills at the gap open, never at the stop it gapped through.
- **A cache may serve an older real body, never a synthetic one.** Charts live ten minutes and Edge pages five, in memory only, and a manual run clears them first. The cached object is the downloaded body, so tick rounding, the date clamp and the volume filter are still applied per caller.
- **A delisted feed is replaced by the exchange's own tape, never by an invented one.** When Yahoo has no PSE series, `PseEdgeHistorySource` supplies real Edge sessions inside the requested window; a row without a usable OHLC print is dropped rather than carried forward, and Edge's peso `VALUE` becomes volume through `VALUE / ((HIGH+LOW+CLOSE)/3)`. `MarketData:EnablePseEdgeHistory = false` restores the strict Yahoo-only contract.
- **Eviction never trusts an entry it just enumerated.** A value a concurrent `Clear()` removed is skipped, not dereferenced.
- **Output equivalence beats a speed claim.** Any change to an indicator, a plan level or a fee must leave the checked-in goldens byte-identical, or explain the diff.
- **Liquidity is a median.** The floor requires the mean **and** the 20-session median to clear PHP 5M with ≥16 active sessions; a legacy row with `0`/`0` falls back to the mean rather than being rejected.
- **Only an executed entry can be graded.** No fill inside the horizon window is `UNFILLED` — null exit, null R, excluded from the win rate, profit factor, Brier score and `openCount`.
- **Slippage is one cash debit.** The replay charges it at entry, stores it per trade and subtracts it from realized P&L, so `NetReturnAfterSlippagePct` equals `NetReturnPct` by construction.
- **A proxy index may drive context, never a level.** When the PSEi series is unusable, `PseiClose` / `PseiSma50` / `PseiSma200` stay unreported (`0`) and the regime note says "proxy".
- **A missing cell is a null, never a neighbour.** A `-`/`N/A` DQR marker keeps its own column, and a row with no net-foreign figure is dropped.
- **The browser never sizes.** `lib/riskSizing.ts` renders the server ticket; `lib/plainAdvice.ts` only re-words server values.
- **Hyper-parameters never see the promotion slice.** λ is chosen on a nested inner split; the held-out slice decides only promotion.
- **Live-or-fail.** A missing feed is a `503`, a missing key a `400`, an empty candidate set a `502`; nothing is persisted in any of those cases.

## Open work, in priority order

### 1. Accuracy pillars — remainder (next up)

1. **Surface the drift verdict in the UI.** Sizing already throttles and the ticket carries the `Describe` warning, but no DTO exposes `LiveDriftStatus`, so the Signals/Portfolio pages cannot badge "throttled to 65%" or explain the recovery rule. Additive `liveDrift` field on the ticket/book payloads + a `types/signals.ts` union.
2. **Pillar 1 remainder.** `CorporateActionAdjuster`: fetch `{TICKER}.PS` with `events=div,split` plus `adjclose`, build split/dividend factors and use adjusted prices for indicator and barrier history (raw prices for order levels). `PseTickerInfo` needs listing/delisting dates so the universe is point-in-time and delisted names stop appearing. Retain the macro series (`^TNX`, `PHP=X`) alongside each snapshot instead of overwriting.
3. **Pillar 2 remainder.** `FeatureKeysJson` on `TrainedHorizonModel` so a model's feature vector is versioned, and the loader refuses a book trained on a different key set instead of silently zero-filling.
4. **Pillar 5 remainder.** `InvalidationFirstPlanBuilder` (stop/invalidation before target, with the pipeline refusing a plan whose invalidation is not level-based), `TradeExitLadderPolicy` as the single implementation the trainer, replay and wave plans all call, and `OllamaTopPick` audit-only fields so the raw model ranking can be compared with the server's without affecting the run.
5. **Pillar 4 remainder.** True walk-forward folds (disjoint rolling train/test windows with a fold report) rather than the current single rolling refit.
6. **Frontend + docs.** Mirror new server fields in `types/signals.ts` / `plainAdvice.ts` unions, extend `PseDisclosureClassifier` categories, and refresh the memory bank.

### 2. Performance pass — follow-ups (small)

1. **Invalidate from the other manual entry points** if a warm body ever proves stale there: `DailyQuotationImportService` (a DQR upload re-saves a session) and `POST /api/signals/train-all` currently reuse whatever the cache holds; the daily run, research and replay deliberately want the warm cache.
2. **Confirm the disclosure pagination split against a live outage.** A failed *first* page still fails the run (disclosures are part of the live contract) while a failed *extra* page is logged and skipped — that split is now explicit in code (`DownloadDisclosureHtmlAsync` throws, `TryFetchDisclosureHtmlAsync` swallows) instead of being a boolean parameter, but only a real PSE Edge failure can confirm the behaviour end-to-end.
3. **Keep the benchmark honest.** It is `Skip`ped and Release-only; the `Debug` figures collected mid-pass (7.3 s → 9.6 s) were scheduler noise, not a regression.
4. **Watch the cache bound.** 200 entries covers the 64 tracked names plus index/FX/macro/mirror-host variants; a much larger universe would need the bound raised (or keyed per session date).

### 3. Security remediation still open

`docs/audits/security_audit_report.md` (2026-11-26, read-only) records 15 findings. `ComplianceGuardMiddleware` now covers most of F-01/F-02 (loopback-only in `PersonalLocal`, constant-time operator key on writes in `LicensedCommercial`, `AllowedHosts` narrowed). Still open and confirmed in the code:

- **F-03 — prompt fencing:** retrieved playbook text still reaches the prompt without untrusted-content delimiters (`OllamaPromptBuilder.AppendPlaybooks`).
- **F-04 — lookback clamp:** closed at the HTTP edge. `DeskRequestLimits` rejects `lookbackDays` outside `1..1825` on `backtest`, `train` and `train-all` with a `400`, so one request cannot ask for a century of bars; `PseMarketDataProvider.NormalizeLookback` itself still has a floor but no ceiling, so a non-HTTP caller could pass a huge value.
- **F-05 — price bounds:** partially closed. `PseBoardLotService.IsTradablePrice` (`> 0`, `<= MaximumTradablePrice = 1_000_000`) now guards `ComputeLegFeePhp`, `ResolveStopFillPrice`, every net-risk/reward/P&L identity and `ProbabilisticEdgeService`; what is still missing is a guard inside `GetBracket`/`RoundToValidTick` themselves and a rejection path in the WebApi for an absurd `entry`/`stop`/`target` payload.
- **F-06 — error detail:** `KnowledgeController` still returns `ex.Message` to the client.
- **F-07 — chunk/embed bounds:** `KnowledgeDocumentParser.ChunkPlainText` still bypasses `SplitLong`, and `OllamaEmbeddingClient.EmbedAsync` still sends every chunk in one request.
- **F-08 – F-15** — security headers/HSTS, unbounded free text (`title`, tags, notes, file name), regex timeouts/response caps, SQLite file mode, lock files + `NuGetAudit` + a `PdfPig` bump, `GET` mutating state, unbounded raw model response persistence.
- **F-01/F-02 remainder** — there is still no user authentication and no per-user throttling; the cross-site write guard and the four hourly budgets (`Expensive`, `Session`, `Upstream`, `Model`) now cover drive-by writes and loop abuse, so keep the desk on `127.0.0.1` until a real identity provider lands.

### 4. Live verification backlog (needs network + `OLLAMA_API_KEY`)

- `POST /api/signals/run-now` for all four horizons; a second session for real drift and drop categories.
- `POST /api/signals/quotation-report` against a stored session; confirm `foreignFlowSource` and the suspension trap.
- `POST /api/signals/train-all`, then read the four books: `optimalKellyFractionMultiplier`, the Brier/log-loss pair, `validationExpectancyR` and the status (`LEARNED` vs `PRIOR_FALLBACK`).
- `GET /api/signals/backtest?horizon=WEEK` and a real Top-10 run now that the tape resolves from PSE Edge; compare `ExcessReturnPct` with a prior-pinned baseline, and read the dated-friction fields (`feesPaidPhp` per trade) against a hand-computed pre-CMEPA and post-CMEPA round trip.
- The bootstrap's success path (`Bootstrap money-manager refit finished … LEARNED`, then `skipped: every horizon already carries a fitted model`).
- Ticket parity: `SignalItemDto.orderTicket` vs `GET /api/research/{ticker}` vs `GET /api/portfolio/order-ticket` on the same plan.
- A real browser/device pass (Simple and Pro) at 320–2560px; no component/DOM suite exists, so this is the only UI verification.

### 5. Tuning questions (policy defaults, not fitted)

- Direction pillars (20/14/8/6/6), the 60/45 call thresholds and the 1.25 net-R:R chase floor (2.0 on `DAY`).
- The `+1R` break-even / `+1.5R` EMA20-trail ladder, and the 5%/10% drawdown ladder — they exist in three places (training, replay, wave plans) until `TradeExitLadderPolicy` lands.
- The `[0.50, 1.50]` governor band, the 2% Kelly reference, the 6% heat ceiling, two names / 35% notional per sector, fixed λ = 25 in the replay refit, and whether `EV > 0` is too strict on a thin tape.
- The per-horizon volume ratios (1.2 / 1.2 / 1.1 / 1.0) and the `MinimumActiveTradingDays20d = 16` median-liquidity gate — both were relaxed once already to keep the replay and training suites populated; a thinner tape may need them lower still.
- The drift thresholds (15 graded picks, 20pp / 0.60R minimum gaps, 1.00 / 0.65 / 0.35 / 0.00 multipliers, half-gap release) — policy numbers, not fitted.
- The horizon-neutral priors (`DAY` 0.34 / `WEEK` 0.37 / `MONTH` 0.39 / `YEAR` 0.38), 12 pseudo-observations, the effective-sample shrinkage (`Trials / ForwardWindowBars`) and the ±10pp offset clamp once ≥30 picks are graded.
- The slippage model (`2 × tick / price` + √impact, capped at 1.5%) against real fills.

### 6. Documentation upkeep

Follow the sync rules in `techContext.md` (*Documentation map*): behaviour → README + memory bank; compliance/copy → the three notices + `legalConsent.ts` (bump `CURRENT_LEGAL_VERSION`) + README; a fee/rule change → `PseBoardLotService` + `backend/knowledge-base/` + README + memory bank. Record counts only after running the commands.

## Session checklist for contributors

1. Read the `memory-bank/*.md` files before starting (begin with `activeContext.md` and `projectbrief.md`).
2. Confirm the baseline: backend `dotnet test PseSignalDesk.slnx` (**721 passed + 1 skipped benchmark = 722**), `cd frontend && npm test` (**104**), `npm run build`.
3. Update `activeContext.md` when starting/finishing a task and `progress.md` when status changes.
4. Keep `systemPatterns.md` in sync with architectural changes and `techContext.md` with tool/config changes.
5. Never persist secrets (`OLLAMA_API_KEY`, `OllamaCloud:ApiKey`, `PSEDESK_OPERATOR_API_KEY`) — env or user-secrets only.
6. Never add a fallback that fabricates market data, never let a test hit the network, never compute a risk number in the browser.
7. Keep the compliance posture intact: loopback-only by default, no soliciting copy, simulated results labelled simulated, uploads behind the rights attestation, and the legal notices in sync with `lib/legalConsent.ts`.

