# Progress — PSE Signal Desk

**Recent changes (2026-12-14):** the LLM-versus-Quant benchmark gained a **third book — the veto arm**: the
screen's own ranking restricted to the names the model endorsed (`PromptEvalService` + `PromptEvalVetoDiagnosticsDto`),
with the names the model struck off the screen's top ten priced and graded on the same barrier ladder, so the
*veto's precision* is now measured instead of assumed. Persisted through migration `20261214092801_AddPromptEvalVetoCohort`
as nullable columns (`VetoTotalPicks`/`VetoedCount` = "measured at all"), so a pre-veto row reads `null` — not an
empty book — and `AccuracyBenchmarkPanel` shows the third card plus a plain sentence from `describeVetoOutcome`.
The live pipeline is untouched and no golden snapshot moved. **Verification: `dotnet test` 881 passed + 1 skipped /
0 failed; `npm test` 121/121; `npm run build` clean.**

**Status snapshot:** 2026-12-12 — a four-horizon probabilistic PSE research desk with conglomerate look-through risk caps and horizon-appropriate trailing exits, implementing the full adapted 5-tier institutional workflow: Tier 1 PSE Edge fundamentals & Form 13-1 insider parsing, Tier 2 interactive Valuation & Factor Comps Screener vs. sector medians, Tier 3/4 point-in-time Ticker Research Vault & ticker-scoped RAG uploads, and Tier 5 multi-day DQR foreign streaks, 9 cross-asset macro dials & PH/global event calendar — built on live-only ingestion behind a per-URL download cache, deterministic point-in-time screening and tick-grid plans, server-owned odds / EV / Quarter-Kelly, one self-trained money-manager book per horizon, server-sized order tickets, a paper blotter with legal pyramiding/trims, a forward-outcome ledger, a **graded screening-funnel audit** (every name the screen evaluates is stored with the disposition that refused it and graded in R), benchmarked causal replay, on-demand research, a Simple/Pro terminal that reflows from 320px to 2560px, and a **Flutter companion client** in `mobile/` that reads every screen and can start one confirmed scan. The 2026-12-12 signal-accuracy audit (read-only, no code change) re-confirmed the ledger's **FAILING** verdict — 4 wins / 30 graded, endorsed 0-for-6 — and named the tape's 8-session depth, not the selection, as the binding constraint.

**Latest verification:** **881 backend tests green + 1 skipped (882 total) / 121 frontend tests green**
(2026-12-14; the veto-arm pass — `dotnet test PseSignalDesk.slnx` 0 failed, `npm test` 121/121, `npm run build`
clean, `dotnet ef migrations script` valid SQL, no golden moved). Before it, 2026-12-11: **877 backend tests
green + 1 skipped (878 total) / 120 frontend tests green / 83 Flutter tests green** on a **live run on macOS**. The API was started on
`127.0.0.1:5236`, the macOS client read four stored books over loopback and switched horizons live, then
`POST /api/signals/run-all` was fired to age the desk forward. The first attempt returned **200 → then 500**
because `PseMarketDataProvider.AttributeFilings` took the winning disclosure match with
`scored.Max(entry => entry.Match)` over `CompanyMatch`, a value record that is **not `IComparable`** — so any
headline matching two of the 283 listed names threw *"At least one object must implement IComparable"*. Fixed
by comparing the two axes separately (highest tier, then longest phrase inside it); `AttributeFilings` and
`RawFiling` are now `internal` so `DisclosureAttributionTests` (5 facts) pins the ranking and the crash. The
second run completed and stored all four horizons at **2026-12-10** (the newest session whose tape is
published: DAY 2 names, WEEK 10, MONTH 9, YEAR 10; every book 100 % cash, `BEARISH`, 0 ticketed).
Before it, the 2026-12-10 twenty-third pass — **the screen grows a memory**. The two stateful refusals the live
audit implied are now deterministic gates in front of the ranking: (1)
`QuantitativeFilterService.BuildHardTrapMemory` reads the **unscoped** 120-day disclosure history and
`Screen(..., hardTrapMemory:)` merges its hard flags into each name before the trap check, so a tender
offer no longer vanishes when a WEEK book's 21-day news window rolls past it — the live AC case was 8
picks, 8 graded losses, −0.90 R, with the 2026-10-29/30 `Tender Offer Report` stored on every one of
those sessions and only `EX_DIVIDEND_DROP` ever recorded in the funnel; (2)
`SignalOutcomeService.BuildStopOutCooldownAsync` refuses a name this book stopped out on until
`profile.MaxEntryWaitBars` sessions have elapsed, as the new `EXCLUDED_STOP_OUT_COOLDOWN` disposition
(funnel `Excluded` cohort, plain-words copy in `plainAdvice.ts`, frontend union). Both are optional
`Screen` parameters, so no golden moved; `PricingRules.CurrentVersion` is now `2026-12-r2`. No
migration, no dependency added.
Before it, the 2026-12-09 twenty-second pass — **the desk is now an installable app, served by the API it talks
to**. (1) `Startup/TerminalAssets` + `WebApplicationExtensions` serve a built terminal from
`wwwroot` (`UseDefaultFiles`, `UseStaticFiles`, and a `MapFallback` that answers the shell for every
other GET/HEAD but never for `/api`, `/health`, `/openapi` or a missing asset), `.webmanifest` mapped
to `application/manifest+json`, `/assets/*` immutable and everything else `no-cache`. (2)
`SecurityHeadersMiddleware` now ships **two** policies, chosen from the response content type at
`OnStarting`: `default-src 'none'` for JSON, a same-origin
script/style/font/img/connect/manifest/worker policy for the document — which is why the pre-paint
palette moved out of `index.html` into `public/boot-theme.js`. (3) `public/manifest.webmanifest`,
`public/sw.js` and the generated `public/icons/{192,512,512-maskable}.png` make the terminal
installable; the worker caches the **shell only** and hands `/api`, `/health` and `/openapi`
straight to the network, so an offline launch fails visibly instead of quoting a stale price.
`lib/installApp.ts` (tested) gates registration to a built bundle on a secure context, and
`TerminalHeader` offers *Install app* from the More menu and the phone sheet — parked
`beforeinstallprompt`, retired by `appinstalled`, with iOS given the Share-sheet sentence. (4)
`npm run package` (`frontend/scripts/package-app.mjs`) builds, publishes and stages the bundle into
`<publish>/wwwroot`; a built bundle also defaults its API base to its own origin. No migration, no
golden moved, no dependency added; the packaged binary was smoke-tested on `127.0.0.1:5399`
(`/`, manifest, worker, icons, hashed assets, `/health`, `404` on `/api/nope`, deep link, missing
asset).)
Before it, the 2026-12-08 twenty-first pass — **Step 1 of the desk redesign: measurement & feeds**. (1) `PricingRules`
stamps every run and pick with the rule set that priced it (`2026-12-r1`; pre-stamp rows read `''`), and the
endorsed record counts only current-rule rows while `LegacyPricingPickCount` reports the rest. (2) Both
`SAMPLE_SIZE` gates read distinct **ticker-session** bets — the cross-horizon one reads the *union* of the four
books, not the sum of their rows. (3) Market-direction calls are graded on `DailyMarketSnapshot.IndexReturn1dPct`
compounded over the forward window, and the report says `UNMEASURABLE` with a reason when the benchmark feed is
dark instead of printing `0.0%` over `0` calls. One migration (`AddPricingRuleVersionAndIndexReturn`, applied,
`integrity_check` `ok`, backup in `/tmp`), zero goldens moved, live smoke test on the real ledger.)
Before it, the 2026-12-05 twentieth pass — **the signal-accuracy report audited against the live ledger, and the two defects
that made it under-count fixed**: (1) `SignalPipelineService.GradeOpenOutcomesAsync` grades **all four books** once
per session tape (`ResolveOpenSignalsAsync(horizon: null)`, `SessionTape.OutcomesGraded`), because horizon-scoped
grading had frozen DAY/MONTH/YEAR since 2026-11-27 while only WEEK ran; (2) `CALIBRATION_HONEST` now reads
**endorsed** Brier *and* **endorsed** `ExpectedCalibrationErrorPct` (`ActionableRecordDto`), instead of pairing an
endorsed Brier with the whole-book ECE; (3) `ActionableRecordDto` publishes `DistinctTickers` /
`DistinctResolvedTickers` and the `SAMPLE_SIZE` detail plus `AccuracyBenchmarkPanel` name how much of a graded book
is repetition. Audit verdict unchanged and confirmed: **FAILING** (22/97 graded, 12.5% wins, −0.65 R, PF 0.26;
endorsed 0-for-4 across 2 names at −1.00 R). Zero migrations, zero goldens moved; the working DB was not written.
Before it, the 2026-12-05 nineteenth pass — **AI ↔ App Logic signal-accuracy handoff tightened across Phases 1–3**: `PromptEvalService` hybrid parity with server-edge hints + `ApplyAtrStopFloor` + `VerdictTier` sorting; request-aware `SignalJsonParser.ValidateAgainstRequest` wired into `OllamaSignalEngine`'s single corrective retry; `ProbabilisticEdgeService` bear-tape `<20%` breadth cash-preservation gate, per-horizon EV noise floor, asymmetric conviction-tilt guard, and `VerdictReason` surfaced on `SignalItemDto` + `AdviceCardList`; `BuildFastExtractionPrompt` sorted by `HorizonScore` up to 25 names with cross-book session union; per-candidate `PortfolioConstraintNote` from `BookSizingSnapshot`; funnel-inclusive `QuantTop3` attribution in `RankingQualityDto` and `FUNNEL_FEEDBACK` in `DeskMemorySummary`. Before it, the 2026-12-04 **six-phase repository reorganisation** — folders, composition root and
controller split only, zero behaviour change, evidence in the section below. Before it, the 2026-12-02
**accuracy & AI-test report** — `PromptEvalRuns` persists every
LLM-versus-Quant benchmark, `GET /api/signals/accuracy` answers "can any of this be trusted yet?" across
all four books with five PASS/FAIL/PENDING readiness gates, and the scorecard sheet gains a fifth tab
("Accuracy & AI test" / Simple "Can we trust it?"). Before it, the **Simple/Pro UI pass** — the scorecard family keeps its plain half on screen
and pushes its mechanical half one drawer down in Simple, while Pro is unchanged. Before it, **recommendations-plan Phase P1** — the screening funnel is published:
`GET /api/signals/funnel?horizon=` grades the refused half of every screen into three cohorts, a
per-disposition table with the commonest server-written reasons, a liquidity-floor sensitivity table
(`<₱1M` / `₱1M–₱3M` / `₱3M–₱5M` / `≥₱5M` by `min(avg, median)` turnover) and the worst avoided losses /
best missed winners, all as their **own** DTO — nothing enters the scorecard, `ActionableRecord`,
Brier, calibration or the verdict counts — and the scorecard sheet reads it in a new "Screening funnel"
tab. Backend was 793+1 before it; no golden moved, no migration. Before it, **Phase P0** — the ranking
call runs with `think: false` by default, an unauthorised `/api/embed` latches embeddings off for the
process after one warning, the terminal exposes **Run All 4 Horizons**, and a live `train-all` re-fit
left **every** `TrainedHorizonModels` row `IsActive = 0`. Before that, the **funnel-audit slice** — every
name the screen evaluates is persisted with the disposition that decided its fate, and the refused
cohort is graded in R on the same ladder as a pick, so the PHP 5M floor, the trap screen, the 25-name cap
and the model's own ranking stop being unfalsifiable (backend was 773+1 before it). Builds on the
2026-12-01 calibration-semantics + outcome-cause pass: `WinProbability` is graded only against the event
it actually names, “profitable after fees”, through one `SignalOutcomeSemantics` seam, and every
resolution records a deterministic `SignalOutcomeCause`. **No golden snapshot moved.**)

## Signal-accuracy audit of the stored ledger (2026-12-12 — read-only, no code change)

Question: *are the returned signals actually accurate?* Answered from `pse_signals.db` alone (copied **with**
`-wal`/`-shm`, `PRAGMA integrity_check` → `ok`) and published as
**`docs/audits/2026-12-12-signal-accuracy-audit.md`**. Nothing was written to the book and no code, prompt or
threshold moved.

| Claim | Evidence | Verdict |
| --- | --- | --- |
| Signals are accurate | 4 wins / 30 graded = **13.3%** (Wilson 5.3–29.7%), −17.285 R, mean **−0.576 R**, PF **0.27** | **FAIL** |
| `WinProbability` is calibrated | **ECE 14.7 pp**; every bucket over-forecasts; realized *falls* as printed p rises | **FAIL** |
| The endorsed subset is the best subset | `SMALL_SIZE` 22 picks / 6 graded / **0 wins** / −0.864 R each; `WATCH_ONLY` 4-for-24 | **FAIL** |
| The screen adds value | picks −0.54 R vs `CANDIDATE_NOT_PICKED` −1.00 R vs `EXCLUDED_LIQUIDITY` −0.90 R — but `EXCLUDED_RANK_CAP` −0.46 R beat the picks | **WEAK PASS** (relative) |
| There is a track record | 19 graded ticker-sessions / 9 names / all 30 unversioned / 71% of picks `OPEN` | **not yet** |

- **Sample:** 16 runs (2026-11-25 → 2026-12-10), 138 picks over 22 tickers, 1,587 funnel rows, 8 stored sessions;
  98 `OPEN`, 10 `UNFILLED` (25% of resolved attempts never filled), 30 graded. Mean printed p **0.281** against a
  mean fee break-even of **0.341** and a mean printed EV of **−0.150 R** — the average plan was one the desk itself
  graded as negative expectancy.
- **Calibration:** 0.10–0.19 → 0/3 realized, 0.20–0.29 → 3/16 (18.8% vs 26.4% printed), 0.30–0.39 → 1/11 (9.1% vs
  32.8%). No graded pick ever printed above 0.384, so the top of the range is untested.
- **Endorsed record:** the six graded `SMALL_SIZE` rows are **two names on one session** (AC and AEV, 2026-11-25)
  against **+2.16 R** of claimed expectancy; they returned −5.19 R. Split at the desk's own break-even line the
  record inverts — `p ≥ breakEven` 0-for-6, `p < breakEven` **4-for-24**, so all four wins came from plans printed
  as bad bets. `TRADE` is 0 of 138: every session is `BEARISH` with `RecommendedCashPct = 100`.
- **Concentration:** IMI carries the entire positive side (+5.42 R, the same ~PHP 5.47 setup regraded three times);
  AC (−7.19 R; 7 of its 8 graded rows are `TRAP_FILED_AFTER_ENTRY`, the 2026-10-29/30 tender offer) and LTG
  (−4.28 R) are 66% of all losses. Without IMI the book is −22.7 R over 27 grades; without AC and LTG it is +5.13 R
  over 17 — the sign of the result rests on two names.
- **Coverage is the real limit:** all 30 graded rows predate `2026-12-r1`/`r2`, the tape is 8 sessions so MONTH
  (42 bars) and YEAR (126) can only be graded by an early barrier hit, and the five `EXPIRED_*` rows are all DAY
  (the only horizon whose window fits). `PseiClose`/`Sma50`/`Sma200` are `0.0` on all eight snapshots, so the
  market call stays `UNMEASURABLE`.
- **The 2026-12-10 gates are in place and ungraded:** `EXCLUDED_HARD_TRAP` 12 rows / 0 graded,
  `EXCLUDED_STOP_OUT_COOLDOWN` 5 rows / 0 graded — the AC case they were built for is worth −7.19 R here.
- **Recommendations, ranked:** (1) don't size the endorsed tier (0.1–0.25% risk, ≤2 names, journal if you must);
  (2) fix the **tape** — persist the forward bars so long windows complete and a truncated expiry is
  distinguishable — before any geometry work; (3) shrink the *published* p toward the horizon prior and print its
  effective-sample CI; (4) stop leading with a buy band on a plan the desk grades negative-EV; (5) add no new
  `EvaluateSetup` tilts or prompt tweaks; (6) re-audit at ≥30 current-rule endorsed grades.
- **Verification:** `sqlite3` read-only against a WAL-aware copy, `PRAGMA integrity_check` `ok`; no test suite was
  relevant and none was run (no code changed).

## Live run on macOS, and the disclosure crash it exposed (2026-12-11)

The client had never been pointed at a running desk. It was, twice, and the second time the desk was asked to
age itself forward — which is how a live-only crash surfaced that no offline test had touched.

| Step | Command | Result |
| --- | --- | --- |
| macOS build | `DEVELOPER_DIR=/Applications/Xcode.app/Contents/Developer flutter build macos --debug` | `psedesk_app.app`; the Runner needed `com.apple.security.network.client` in **both** entitlements or the App Sandbox denies every request |
| Desk boot | `dotnet run --project src/PseSignalDesk.WebApi --launch-profile http` | `/health` **200**; next scheduled run `2026-12-14 15:35 PHT` |
| Client read | launch the `.app` | stored books WEEK 2026-12-07 / YEAR 2026-11-27; `lsof` `127.0.0.1:54650->127.0.0.1:5236 (ESTABLISHED)` |
| Stored state | copy the DB **with** `-wal`/`-shm`, then `sqlite3` | `SignalRuns` newest `2026-12-07`; `StockDailyMetrics` newest `2026-12-07` (175 names) — the scheduler never back-fills a missed 15:35 fire |
| Refresh attempt 1 | `POST /api/signals/run-all` | **500** — `System.ArgumentException: At least one object must implement IComparable` at `PseMarketDataProvider.AttributeFilings` |
| Refresh attempt 2 | same call, on the fixed build | **200** — four books at `2026-12-10`, `reused: false` |

- **The defect.** `AttributeFilings` kept the strongest match with `scored.Max(entry => entry.Match)`, and
  `CompanyMatch(int Tier, int Length)` is a **record struct**, not `IComparable` — so `Max` threw as soon as a
  headline matched two names. Against the discovered 283-name universe that is the ordinary case, so *every*
  run that reached a shared headline died before storing a book. It is a live-universe regression: attribution
  was widened from the curated catalog to the whole directory without the winner-take-all step being revisited.
  Fixed by comparing the axes separately (`bestTier`, then the longest phrase inside that tier), which is what
  the method's own remarks already promised.
- **Pinned, not just patched.** `AttributeFilings` and `RawFiling` moved from `private` to `internal`
  (`InternalsVisibleTo("PseSignalDesk.Tests")` already existed) so `DisclosureAttributionTests` asserts the
  rules with no HTTP fixture: the longest phrase wins over the parent ("San Miguel Food and Beverage" over
  "San Miguel"), a phrase match beats a bare ticker token, an exact tie is kept by **both** names, an
  unmatched headline goes to nobody, and one unattributable filing does not stop the next.
- **A second, unrelated defect was seen once and not reproduced.** The same first run logged
  `SQLite Error 19: 'UNIQUE constraint failed: StockFundamentalSnapshots.Ticker, StockFundamentalSnapshots.AsOfDate'`
  during fundamentals enrichment. It is non-fatal by construction — `SignalPipelineService` catches it and logs
  *"Live fundamentals enrichment failed … falling back to stored snapshots"* — and the second run logged zero
  occurrences, so the cause (a duplicate row inside one save, or a row the existence query in
  `SignalRepository.SaveFundamentalsAsync` missed) is **unproven**. Recorded as an open defect, not guessed at.
- **Where the desk now stands.** `GET /api/signals/latest` answers `2026-12-10` for all four horizons
  (`DAY` 2 names, `WEEK` 10, `MONTH` 9 with one `SMALL_SIZE`, `YEAR` 10 with one `SMALL_SIZE`), all 100 % cash
  and `BEARISH`, 0 ticketed. Stored, verified off a WAL-aware copy: `SignalRuns` newest `2026-12-10` per
  horizon. The pipeline re-dated the request from the 11th to the 10th because the 11th session's tape is not
  published yet — the documented re-dating, not a failure.
- **Inspecting the dev database needs the WAL.** A plain `cp pse_signals.db` shows the *pre-run* state, because
  the committed pages live in `pse_signals.db-wal`; copy `-wal` and `-shm` alongside it before querying.


## Mobile companion client — `mobile/` (2026-12-11, scan added 2026-12-12)

A second read surface over the same API. The whole point is that it *prints* the desk's numbers and never
computes one, so every panel is a field the server already published. Since 2026-12-12 it also owns exactly one
write: a confirmed **Scan** (`POST run-now`, forced) that asks the desk to price the selected horizon and then
re-reads the stored envelope. Opening the app still only reads.

| Piece | Where | Evidence |
| --- | --- | --- |
| Typed client: `latest`, `by-date`, `catalog`, `research`, `ping`, the report reads and the one write (`runNow`, a forced `POST`); `X-Operator-Key` only when configured; `ProblemDetails` decoded into copy | `mobile/lib/data/{api_config,desk_api,desk_api_exception}.dart` | `desk_api_test.dart` (21) — path/query per call, the scan's method/path/`force=true`, 204 as empty, 403/404/409/429/502 copy, refused socket → offline with the `dotnet run` command, non-object body → malformed, a book-less scan as malformed |
| Total models: missing fields default, a half plan is dropped, a malformed row is skipped | `mobile/lib/models/*.dart` | `models_test.dart` (17) |
| `DeskController` (`LoadingBook`/`LoadedBook`/`FailedBook`), horizon cache, session date, `refreshFailure`, scan state | `mobile/lib/state/desk_controller.dart` | `desk_controller_test.dart` (10) — lazy horizon load then memory, failed refresh keeps the book, failed first load becomes `FailedBook`, `replaceApi` clears the cache, one in-flight load, a scan posts once then re-reads, a failed scan keeps the last book |
| Home: market call → ranked book → drops → trust pulse → provenance, plus the confirmed **Scan** button (dialog → POST → re-read → snackbar) | `mobile/lib/ui/desk_home_page.dart` | `widget_test.dart` (8) — gate blocks the desk, stored book renders, scan confirms before it posts, "Why this call" expands, card opens the detail sheet, tabs read only the tapped book, offline recovers on retry, tape-without-book copy |
| Research: query card, holder question, suggestions, ticket line | `mobile/lib/ui/research_page.dart` | `research_page_test.dart` (4) — lookup prints plan/ticket/advice, holder query sends `averageCost`/`shares`, failed catalog still allows search, 404 renders with its detail |
| Legal gate (five plain points, session-only acceptance) and settings sheet (base URL, key, *Test connection*) | `mobile/lib/ui/{legal_gate,settings_sheet}.dart` | gate covered by `widget_test.dart`; the sheet's `ping()` covered by `desk_api_test.dart` |
| Copy + formatting parity with the terminal's Simple view | `mobile/lib/core/{plain_advice,formatters,horizons}.dart` | `plain_advice_test.dart` (15), `formatters_test.dart` (16) — `—` vs `0`, sub-peso ticks, Manila timestamps, ▲/▼ deltas, unitless `formatDecimal` |
| **Report parity, stage one** — the terminal's read-only dashboards, native: scorecard, funnel, desk memory, accuracy, model report cards, backtest (+ a painted `EquityCurve`), feed health, macro calendar, screener, ticker history, paper book, behind one `ReportIndexPage` | `mobile/lib/ui/reports/{report_widgets,ledger_reports,readiness_reports,market_reports,book_page,report_index_page}.dart` | `reports_pages_test.dart` (5) — the index lists and opens a report, an ungraded book says so, the screener filter narrows the published table, ticker history waits then reads, an unmeasurable market call prints a dash |
| Eleven more typed reads, plus the one write | `mobile/lib/data/desk_api.dart` | `reports_api_test.dart` (15) — wire path + query per call, array-vs-object discipline, nested blocks parse, `null` block stays absent |
| Models for every new payload | `mobile/lib/models/{scorecard,funnel,accuracy,model_report,backtest,desk_memory,feed_health,macro_event,screener,ticker_history,portfolio_summary,learned_factor}.dart` | `reports_models_test.dart` (17) — unreported stays `null`, empty book is empty not failed, `capUsed` clamps, `Unknown` feed ≠ `Failed`, drift + trap flags survive |

- **Bugs the tests found (fixed in `lib/`, not in the tests).** `DeskApiException.friendlyTitle` ignored
  `DeskApiFailure.malformed`, so a shape the app could not read read as "the desk answered with an error"; the
  `429` branch dropped `Retry-After` whenever the server also wrote a detail; `_Suggestions` spun forever when
  the catalog was empty rather than failing (`_catalogLoading` now separates "still reading" from "empty"); and
  `ListTile` inside `SectionCard` tripped Flutter's invisible-ink-splash assertion, now wrapped in
  `Material(type: MaterialType.transparency)`. `DeskApi.research` also upper-cases the ticker.
- **Verified (2026-12-12):** `flutter analyze` → *No issues found*; `flutter test` → **134 passed** (was 127; +4
  API, +2 controller, +1 widget for the scan); `flutter build web --release` → `build/web`. Tests never touch the
  network (injected `MockClient`).
- **Parity scope, stated plainly (2026-12-11, revised 2026-12-12).** Stage one mirrors the terminal's *read*
  surfaces; **Scan** now covers the one write a reader needs day to day — the owner asked to press a button and
  get the latest signals, so `run-now` landed behind a confirmation dialog. What is still absent, and why:
  `run-all`/`train`/`train-all`/`eval-llm` spend model calls, so each needs the same cost-bearing confirmation
  before it exists on a phone; trade writes and notes CRUD are operator actions; DQR import and knowledge upload
  need a file picker, which would be the app's first plugin (and reinstates CocoaPods). The web terminal is
  already a responsive, installable PWA served by the desk, so the alternative to native parity is
  `Compliance:DeploymentMode = LicensedCommercial` + an `OperatorApiKey` rather than new code.
- **Live render pass, without a live click (2026-12-11).** `test/fixtures/*.json` are responses captured from
  `127.0.0.1:5236` (scorecard, funnel, accuracy, model, feeds, portfolio, macro, desk memory, ticker history,
  and a screener trimmed to 6 rows); `reports_fixtures_test.dart` renders each screen from them at 390 × 844.
  That harness found two layout defects a phone would have shown first: the ticker-history header `Row`
  overflowed by 43 px (`Spacer` + an untamed date `Text`) and the screener's rank/tag pills could not shrink.
  Both fixed in `lib/`, pinned by the test. Refresh the fixtures by re-running the same `curl`s when a
  contract changes.
- **Known issue — the desktop click-through is still the owner's to do.** Flutter on macOS exposes no
  accessibility tree, so `System Events` can hit-test only the window's `group`; keyboard traversal *does*
  reach the legal gate's checkbox (Tab, then Space), but the *button* needs a pointer event the sandboxed
  synthetic click never delivers, and accepting a legal acknowledgement on the owner's behalf is not something
  an agent should do anyway. The gate screen is therefore where the app waits.
- **Live pass — macOS desktop (2026-12-11).** `DEVELOPER_DIR=/Applications/Xcode.app/Contents/Developer
  flutter build macos --debug` → `build/macos/Build/Products/Debug/psedesk_app.app`. It first failed to read
  the desk at all: the Flutter template sandboxes the Runner with `network.server` only, so
  `com.apple.security.network.client` had to be added to **both** entitlements files (confirmed with
  `codesign -d --entitlements -`). Against `dotnet run` on `127.0.0.1:5236` the app then rendered the stored
  WEEK book exactly as stored — RED LIGHT, "holds about 100 % cash", 10 names, 0 full / 0 half / 10
  watch-only, run date `Mon, 07 Dec 2026`, PNB 37 % / ABG 38 % / IMI 29 % chance and "does not clear broker
  fees at this price". One click on *Long-Term (1+ Yr)* fetched a **different** book (2026-11-27, "1 setup
  cleared the fee-adjusted edge test", dividend-adjustment chips) — the lazy horizon load works against a
  live desk, and the cash-100 % copy adapts to the book it is printing. `lsof` showed the sandboxed app
  `127.0.0.1:54650->127.0.0.1:5236 (ESTABLISHED)`. `curl` confirmed all four horizons carry 10 names, the
  catalog carries 283, and `/api/research/PNB` returns 200 with `positionAdvice` present **only** when
  `averageCost`/`shares` are sent (which the client does).
- **Still not verified:** the research *screen* was never exercised by a real click — a Flutter desktop app
  exposes no AX tree, so automation is coordinate-only and unreliable; its two endpoints were verified with
  `curl` and its rendering by `research_page_test.dart` (4). No iOS/Android device pass, so the loopback
  caveat copy is unproven at phone widths.
- **Known limits, by decision:** acceptance is session-only (no `shared_preferences`, so no plugins at all);
  the loopback default means a phone cannot read a laptop's desk until the operator changes
  `Compliance:DeploymentMode`; the client exposes no `run-now`, no scorecard and no funnel tab — it is the
  book, the name and the lookup. `/api/research/{ticker}` publishes `fundamentals`, `insiders`,
  `quarterKellyFraction`, `researchNotes` and `foreignFlowStreak`, none of which the client renders (a scope
  choice, not a parse bug — no key the client reads is missing from the live payload).

## Screen memory — stateful hard traps and a stop-out cooldown (2026-12-10)

The live audit's top defect: a hard structural trap **aged out** of the screen. `PrepareBookAsync`
re-scopes every name's disclosures to the book's own news window (DAY 7 / WEEK 21 / MONTH 60 / YEAR 120
days) *before* `Screen` runs, so `DetectTrapFlags` never saw a filing the horizon window had rolled past.
Two stateful gates now run in front of the ranking, and the pricing stamp moved.

| Change | Where | Evidence |
| --- | --- | --- |
| `BuildHardTrapMemory(metrics)` + `HardTrapMemoryDays = 120`; `Screen(..., hardTrapMemory:)` merges remembered hard flags before the trap check (`MergeTrapFlags`, enum order) | `Application/Signals/QuantitativeFilterService.cs`, `Signals/SignalPipelineService.cs` | `Screen_keeps_a_hard_trap_the_books_own_news_window_has_already_rolled_past` (tender offer 30 days old: no memory → candidate, with memory → `EXCLUDED_HARD_TRAP` + `TENDER_OFFER_PIN`), `BuildHardTrapMemory_forgets_a_trap_older_than_the_rolling_history`, `BuildHardTrapMemory_keeps_only_the_hard_flags`, `RunAsync_refuses_a_name_whose_hard_trap_fell_outside_the_weeks_news_window` |
| `ScreenDisposition.EXCLUDED_STOP_OUT_COOLDOWN` + `Screen(..., stopOutCooldown:)`; `BuildStopOutCooldownAsync(horizon, runDate, sessions)` reads graded `LOSS_STOP` picks of the same book inside `profile.MaxEntryWaitBars` | `Domain/Enums/EdgeTypes.cs`, `Application/Signals/QuantitativeFilterService.cs`, `Outcomes/SignalOutcomeService.cs`, `Signals/SignalPipelineService.cs` | `BuildStopOutCooldownAsync_holds_a_stopped_out_name_for_the_books_entry_window` (blocked on 25 & 27 Nov, free on 30 Nov), `…_ignores_other_books_and_everything_that_is_not_a_graded_stop_out`, `…_dates_the_wait_from_the_most_recent_stop_out`, `Screen_refuses_a_name_the_book_just_stopped_out_on`, `RunAsync_waits_out_the_entry_window_after_a_stop_out_in_the_same_book` |
| New disposition in the funnel `Excluded` cohort, the frontend union and the plain-words copy | `Outcomes/SignalOutcomeService.cs`, `frontend/src/types/signals.ts`, `lib/plainAdvice.ts` | `plainAdvice.test.ts` — `Stopped out here recently`, and the explanation names the stop |
| `PricingRules.CurrentVersion = "2026-12-r2"` (a pick taken before these gates is not evidence for the desk that prices today) | `Domain/Services/PricingRules.cs` | `PricingRulesTests.IsCurrent_rejects_the_rule_set_this_one_superseded`, `…trims_a_padded_stamp…` (now derives the current stamp from the constant instead of a literal) |

- **Live proof, read-only.** On every AC run date from 2026-11-25 to 2026-12-07 the stored
  `RecentDisclosuresJson` still carried `2026-10-29 Tender Offer Report` and `2026-10-30 [Amend-1]Tender
  Offer Report`, while the WEEK book's 21-day window had rolled past them on 2026-11-13; the funnel rows
  for AC recorded only `EX_DIVIDEND_DROP`, and its 8 picks graded 8 losses at −0.90 R. With the memory all
  eight are refused at the screen. The 12-03 and 12-07 runs are also inside the cooldown the WEEK book's
  own stop-outs create (2026-12-03 and 2026-12-04 stop dates, 3-session wait).
- **Untouched by design.** Candidate lists, `SelectCandidates`/`Screen` parity and every golden snapshot are
  unchanged, because both gates are optional parameters and the golden fixture carries no stale hard trap.
  No migration: `Disposition` is a `string` column capped at 32 characters and the new value is 27.


Step 1 of the desk redesign: make the grading trustworthy before changing any geometry. Three defects were
fixed and one capability was added.

| Change | Where | Evidence |
| --- | --- | --- |
| `PricingRules.CurrentVersion = "2026-12-r1"` / `Unversioned = ""` / `IsCurrent` / `Normalize`; `SignalRun.PricingRuleVersion` stamped in `BuildRun` and copied onto every `SignalItem` | `Domain/Services/PricingRules.cs`, `Signals/SignalPipelineService.cs`, `Domain/Entities/{SignalRun,SignalItem}.cs` | `Domain/PricingRulesTests.cs` (padded stamp trims, near-miss rejected, entity defaults are the current stamp) |
| Endorsed record restricted to current-rule rows; `SignalScorecardDto.PricingRuleVersion` + `LegacyPricingPickCount` | `Outcomes/SignalOutcomeService.cs`, `Signals/SignalDtos.cs` | `BuildScorecardAsync_keeps_rows_priced_under_an_older_rule_set_out_of_the_current_record` — 1 current winner + 2 legacy rows → record 1/1/1, legacy 2, headline still 3 graded |
| `IndependentBetCount` (ticker-session pairs, union across books) + `ActionableRecordDto.DistinctTickerSessions` / `DistinctResolvedTickerSessions`; both `SAMPLE_SIZE` gates read them | `Outcomes/IndependentBetCount.cs`, `Analytics/AccuracyReportService.cs` | `BuildScorecardAsync_counts_distinct_names_…` (4 picks / 4 ticker-sessions / 3 graded ticker-sessions), `BuildAsync_counts_independent_ticker_sessions_…` (3 rows, 2 bets), `BuildAsync_counts_a_session_republished_into_four_books_as_one_bet_…` (60 rows → 30 bets, gate `PASS`) |
| `DailyMarketSnapshot.IndexReturn1dPct` fed from `ComputeSessionReturnPct` (index bars or proxy); `BuildRegimeNote` prints the session move | `Infrastructure/MarketData/PseMarketDataProvider{,.IndexAndRegime}.cs`, `Application/MarketData/{MarketDataBatch,MarketDataMapper}.cs`, `Persistence/SignalRepository.cs` | `FetchAsync_publishes_the_index_session_return_so_a_stored_session_can_be_graded`, `FetchAsync_reads_the_regime_from_the_heavyweight_proxy_…` (proxy: level 0, return present, note says "moved") |
| `MarketDirectionAccuracyDto.MeasurementStatus` / `MeasurementNote` / `SessionsWithBenchmarkReturn`; forward return compounded from stored session returns | `Analytics/{AccuracyDtos,AccuracyReportService}.cs`, `lib/accuracyLabels.ts`, `AccuracyBenchmarkPanel.tsx`, `types/signals.ts` | `BuildAsync_grades_market_direction_from_the_stored_session_return_when_the_index_level_is_dark` (−2.47% compounded, 4/4 correct), `BuildAsync_says_the_market_call_is_unmeasurable_…`, frontend `an ungraded market call never reads as a score of zero` |
| `ScorecardDialog` names the independent-bet count, the pricing rule and the legacy remainder (and says "nothing graded under today's rules" when the whole book is legacy) | `components/scorecard/ScorecardDialog.tsx` | live payload: WEEK `pricingRuleVersion 2026-12-r1`, `legacyPricingPickCount 47`, `actionableRecord null` |

- **Live proof on the working DB** (backup `/tmp/pse_signals.db.bak-20261208185748`): `PRAGMA integrity_check` →
  `ok`; 97 `SignalItems` and 11 `SignalRuns` defaulted to `''` (unversioned), 6 snapshots carry a null return.
  `GET /api/signals/accuracy` → market direction `UNMEASURABLE`, "6 snapshot(s) stored but only 0 carry a
  benchmark return; grading needs 11 consecutive reported sessions. The calls are unmeasured, not wrong.";
  overall `SAMPLE_SIZE` `PENDING` at 0 independent bets; DAY/WEEK/MONTH/YEAR `SAMPLE_SIZE` each name their legacy
  count (10 / 47 / 20 / 20). Verdict stays `FAILING` — `HOLDOUT_EDGE` fails on all four books (fitted, not
  promoted), unchanged by this pass.
- **Still open, by design.** The *legacy* picks are now history: the current record is 0 picks until the next run
  is stamped and graded, which is the honest reading rather than a defect. The market-direction feed only fills
  from the next live fetch onward (older snapshots never recorded a return).

## Signal-accuracy audit & the two measurement defects (2026-12-05 — "are the returned signals actually accurate?")

The question was answered from the stored ledger alone (read-only `pse_signals.db`: 11 runs, 97 picks over 20
tickers, 716 funnel rows, 4 trained models, 6 sessions) and the report's own verdict — **FAILING** — was confirmed:
22 of 97 picks graded, 2 wins (12.5%, Wilson CI 3.5–36%), mean −0.65 R, PF 0.26; endorsed record 0-for-4 across 2
distinct names at −1.00 R/pick; mean printed `p = 0.288` against a realized 0.125; `LLM_BEATS_QUANT` fails live
(LLM 13.3% / −0.611 R vs quant 25.0% / −0.414 R, ρ = 0.9405); all four learned models `IsActive = 0` with
held-out expectancy −0.247 / −0.063 / −0.143 / −0.046 R. Two defects made the report *under-count* and are fixed:

| Change | Where | Evidence |
| --- | --- | --- |
| Grading runs over **all four books**, once per session tape (`ResolveOpenSignalsAsync(horizon: null)`, `SessionTape.OutcomesGraded`, failure still logged-and-swallowed) | `Signals/SignalPipelineService.cs` (`GradeOpenOutcomesAsync`) | new test `RunAsync_grades_open_picks_from_every_book_not_only_the_one_it_prices` — a DAY pick from 11-23 grades to `EXPIRED_WIN` during a 11-27 WEEK run (0 grading calls before the fix) |
| `CALIBRATION_HONEST` reads **endorsed** Brier *and* **endorsed** ECE; the book figure is quoted, not used | `Analytics/AccuracyReportService.cs` (`BuildCalibrationGate`, `BuildOverallCalibrationGate`) | `BuildAsync_fails_calibration_on_the_endorsed_odds_even_when_the_whole_book_reads_honest` — endorsed ECE 45 pp vs book ECE 5 pp, gate `FAIL` |
| `ActionableRecordDto` gains `DistinctTickers`, `DistinctResolvedTickers`, `ExpectedCalibrationErrorPct` (defaulted) | `Signals/SignalDtos.cs`, `Outcomes/SignalOutcomeService.cs` (`DistinctTickerCount`) | 4 picks / 3 resolved / 3 names / 2 graded names in `BuildScorecardAsync_counts_distinct_names_…`; 60 pp endorsed vs 10 pp book ECE in `…_measures_calibration_error_on_the_endorsed_set_only` |
| `SAMPLE_SIZE` detail names the repetition; panel prints `· N names`; gate copy says "measured on the endorsed set" | `AccuracyReportService.BuildSampleSizeGate`, `AccuracyBenchmarkPanel.tsx`, `lib/accuracyLabels.ts`, `types/signals.ts` | `BuildAsync_counts_distinct_names_in_the_sample_size_gate` |

- **Live proof on a copy of the ledger** (never the working DB): `GET /api/signals/accuracy` → `FAILING`, endorsed
  ECE DAY 28.9 / WEEK 35.4 / YEAR 18.9 pp (book 26.2 / 13.1 / 19.5), `HOLDOUT_EDGE FAIL` on all four books;
  `GET /api/signals/scorecard?horizon=DAY` → endorsed `picks 3 / resolved 1 / distinctTickers 3 /
  distinctResolvedTickers 1 / expectedCalibrationErrorPct 28.9`. Ledger unchanged by the boot (22 graded / 97
  picks / 716 funnel rows identical before and after).
- **Verified:** `dotnet build` 0 warnings / 0 errors; `dotnet test` **822 passed + 1 skipped (823)**; frontend
  `npm test` **115/115**, `npm run build` (tsc + vite) clean; no migration, no golden touched.
- **Known issues / next (in the order that would move the verdict):** (1) tape density — one bar per name per run
  date over six sessions, so the 42/126-bar MONTH/YEAR windows cannot complete and recent runs produced **zero**
  endorsed rows, which is why `SAMPLE_SIZE` cannot advance; (2) no pricing-rule version is stored on
  `SignalItem`/`SignalFunnelEntry`, so picks from before `f05ee27` cannot be separated from the current gate (only
  3 of the 20 graded picks would be endorsed today, all still `OPEN`) — either stamp a rule version or recompute
  the endorsed flag at read time; (3) `SAMPLE_SIZE` still counts rows, not distinct bets; (4) the PSEi index feed
  is dark (`PseiClose`/`Sma50`/`Sma200` = 0.0 on all six snapshots), so `MarketDirectionAccuracyDto` should report
  `unmeasurable` instead of 0.0% over 0 resolved calls; (5) `MONTH` has no endorsed resolved pick at all, so its
  `POSITIVE_EXPECTANCY` leg rests on the all-picks book.

## Repository reorganisation verification (2026-12-04 — six behaviour-preserving phases)

A pure structure pass: nothing on the wire, in the database or in the tests' arithmetic changed. The
before/after evidence is the same suite plus a live boot on a throwaway database.

| Check | Command | Result |
| --- | --- | --- |
| Restore (regenerate) | `dotnet restore PseSignalDesk.slnx --force-evaluate` | clean; the five committed `packages.lock.json` are re-emitted at lock schema **v2** against the CPM graph — every `resolved` version identical, only entries reordered |
| Restore (pinned) | `dotnet restore PseSignalDesk.slnx --locked-mode` | clean (fails if the stale v1 locks are restored — CPM changes what they record) |
| Build | `dotnet build PseSignalDesk.slnx --no-restore` | **0 warnings, 0 errors** |
| Backend suite | `dotnet test PseSignalDesk.slnx --no-build` | **807 passed, 1 skipped (808)** |
| Type gate + bundle | `npx tsc --noEmit` / `npm run build` | clean; every lazy dialog still its own chunk |
| Frontend suite | `npm test` | **110 passed, 0 failed** |
| Boot smoke (temp SQLite) | `dotnet run --no-launch-profile --project src/PseSignalDesk.WebApi` then `curl` | `/health` **200**, `/api/signals/dates` **200** (`[]`), `/api/signals/macro-calendar` **200** (built-ins seeded), `/api/signals/scorecard` **200**, `/api/signals/model` **200** (four `UNTRAINED` books) |
| Goldens | inside the suite | `BacktestGoldenTests` (4 horizons) and `QuantitativeFilterGoldenTests` byte-identical — they moved with their JSON, no re-record |

What moved, and where it now lives:

- `backend/Library/` untracked, `.gitignore` `**/Library/`, `docs/audits/{audit,security_audit}_report.md`,
  `docs/plans/recommendations_plan.md`, root `.editorconfig`.
- `backend/Directory.Build.props` (shared TFM/Nullable/ImplicitUsings + `RestorePackagesWithLockFile`) and
  `backend/Directory.Packages.props` (CPM) — the five `.csproj` files no longer pin versions or the TFM.
- `Application/` → eight vertical slices, 68 files, folder-aligned namespaces, legacy buckets deleted.
- `Infrastructure/MarketData/PseEdge/` (7 adapters) and `PseMarketDataProvider` as 5 partials.
- `WebApi/Program.cs` 465 → 13 lines; `WebApi/Startup/` (composition root, boot pipeline, DB file);
  `SignalsController` 1,180 → 675 lines plus `ScorecardController`, `TrainingController`,
  `MacroCalendarController` and `SignalControllerHelpers`, all on `[Route("api/signals")]`.
- `tests/…/Application/<Feature>/` mirror with co-located `Golden/` folders; `SignalsControllerRateLimitTests`
  now names the controller that owns each action.
- `frontend/src/components/` → `shell/`, `signals/`, `scorecard/`, `portfolio/`, `research/`, `knowledge/`,
  `ui/`; 30 files' import specifiers rewritten.

Known issues / next: the four oversized frontend modules (`App.tsx`, `PortfolioDialog.tsx`,
`plainAdvice.ts`, `types/signals.ts`) are unsplit by decision (no component tests to catch a regression);
`tests/…/WebApi/` is still flat; historical session notes in this memory bank name the old paths
(`Application/Services/...`, `components/ScorecardDialog.tsx`) and are left as the record of those passes.

## Accuracy & AI-test report (2026-12-02 — "show me whether the desk is actually any good")

The scorecard grades one book's picks and the funnel grades what the screen refused, but nothing
answered the reader's real question, and every `LLM_BEATS_QUANT` benchmark was thrown away the moment
the JSON left the process. This pass stores the benchmark and publishes one cross-horizon report.

| Change | Where | Evidence |
| --- | --- | --- |
| `PromptEvalRun` entity + `PromptEvalRuns` table (flat cohort columns, `ResultPayloadJson` audit trail, index `(Horizon, EvaluatedAtUtc)`) | `Domain/Entities/PromptEvalRun.cs`, `PseSignalDbContext`, migration `20261202062717_AddPromptEvalRuns` | applied live, table created with 0 rows, `integrity_check` `ok` |
| `GetAllSnapshotsAsync` / `SavePromptEvalRunAsync` / `GetPromptEvalRunsAsync` | `ISignalRepository` (default implementations) + `SignalRepository` | defaults keep every unrelated test double compiling; the new stub throws on unused members |
| `AccuracyReportService.BuildAsync(asOfDate)` → `AccuracyReportDto` | `Application/Services/AccuracyReportService.cs`, `Application/Models/AccuracyDtos.cs` | 4 horizon rows × 5 gates + overall gates, `PROVEN`/`UNPROVEN`/`FAILING` |
| `GET /api/signals/accuracy`, `GET /api/signals/eval-llm`, `POST /api/signals/eval-llm` now persists | `SignalsController` | POST saves before the response leaves |
| `AccuracyBenchmarkPanel` as the fifth scorecard tab | `frontend/src/components/AccuracyBenchmarkPanel.tsx`, `ScorecardDialog.tsx` | `signalsApi.accuracy` + `evalLlmHistory`, `queryKeys.accuracy` (60 s) / `evalHistory` (30 s) |

- **A gate may only pass on evidence that exists.** `SAMPLE_SIZE` (≥ 30 graded endorsed picks),
  `POSITIVE_EXPECTANCY`, `CALIBRATION_HONEST` (profit Brier ≤ 0.25 and ECE ≤ 10 pp — since 2026-12-05 both
  legs are measured on the *endorsed* subset; the whole-book ECE is only quoted),
  `LLM_BEATS_QUANT` and `HOLDOUT_EDGE`. Missing measurement is `PENDING`; `FAIL` means the evidence
  exists and points the wrong way; `UNPROVEN` is "nothing failed, not everything is measured yet".
- **Endorsed record only.** Every gate reads `TRADE + SMALL_SIZE` rows through `SignalOutcomeSemantics`;
  the all-picks headline (which includes negative-expectancy `WATCH_ONLY`) can never make a gate pass.
- **The newest stored benchmark outranks the live ranking read.** `LLM_BEATS_QUANT` prefers
  `PromptEvalRuns` for the book and falls back to the live top-three ledger only when no run exists.
- **Market direction is re-graded, not trusted.** Each stored session is re-evaluated by today's
  deterministic rules and graded on the PSEi return `ForwardWindowSessions` stored sessions later
  (`WEEK.ForwardWindowBars`); `BE_SELECTIVE` is neutral and excluded; a missing/zero close stays unresolved.
- **Units are pinned.** Cohort rates are fractions and calibration error is in points, so `FormatRate`
  multiplies by 100 and `FormatPct` does not; the two formatters must never be swapped.
- **Live proof** (`:5242`/`:5244`, dev DB): `GET /api/signals/accuracy` → `FAILING`,
  `SAMPLE_SIZE PENDING (3 endorsed graded / 30 needed)`, `POSITIVE_EXPECTANCY FAIL (-1.00R)`,
  `CALIBRATION_HONEST FAIL (0.0888 Brier, 33.2pp worst ECE)`, `LLM_BEATS_QUANT PENDING`,
  `HOLDOUT_EDGE FAIL`; market direction `3 calls / 0 resolved` on a `STAY_IN_CASH` book with no forward
  close yet; `GET /api/signals/eval-llm?horizon=WEEK` → `[]`. Then
  `POST /api/signals/eval-llm?horizon=WEEK&sessions=2` → **200 in 63 s** (`deepseek-v4.1-flash`,
  top-three 0.1667 vs 0.1667, Δ mean realized R **−0.1975**), the run persisted (`Id 1`, `LookbackDays
  730`, payload 1,305 chars) and `accuracy` flipped `LLM_BEATS_QUANT` to **FAIL** on that evidence.
- **Verified:** `dotnet build` 0 warnings / 0 errors, `dotnet test` **807 passed + 1 skipped (808)**,
  `npm test` **110/110**, `npm run build` clean, `PRAGMA integrity_check` `ok`, backup at
  `/tmp/pse_signals.db.bak-20261202144224`.

## Simple/Pro UI pass (2026-12-02 — "keep it simple for normal view, technical on Pro")

Owner instruction: the normal (Simple) view must stay simple; depth belongs to Pro. The shell already split
(`MarketDirectionHero`, `AdviceCardList`, `DropPanel friendly`, `TickerDetailDialog` drawers), so this pass
audited every Simple surface **not** already behind a drawer and fixed the scorecard family.

| Change | Where |
| --- | --- |
| Per-disposition table + liquidity-floor sensitivity bands move into `OptionalDisclosure enabled={simple}` ("How the screen graded them"); plain column heads; `avg screen score` Pro-only; plain closing line | `frontend/src/components/FunnelAuditPanel.tsx` |
| Endorsed record drops `PF`/`Brier` in Simple ("winners cover losers N×"); the raw *Forecast accuracy* KPI tile is Pro-only (Simple keeps four, drawer re-titled "The maths behind these grades"); outcome-cause rows drop the `avg` chip ("−1.00R in total"); `P(win)` → "chance it gave"; plain legacy/odds-migration + cause-panel notes | `frontend/src/components/ScorecardDialog.tsx` |
| Plain intro; per-factor raw weight and impact % Pro-only; "win R ÷ loss R" → "wins vs losses · above 1.00 is good"; "Embargo/bars" → "Cooling-off gap/trading days"; desk-memory line hides Brier + calibration bias in Simple | `frontend/src/components/ModelTrainerPanel.tsx` |
| The rule itself, so the next panel inherits it | `memory-bank/systemPatterns.md` § *Progressive disclosure* |

- **Nothing was deleted.** Pro keeps every field inline; Simple folds the auditing half one drawer down and
  re-words the sentence above it. A Simple reader still sees every number that changes a decision (verdict,
  buy / target / cut-loss, shares, chance it reaches the target, the three grade cohorts, avoided losses and
  missed winners).
- **Left alone on purpose.** `CompsScreenerDialog` keeps its P/E · P/B · yield · insider · foreign table in
  Simple — comparing those columns *is* the tool — and already opens with a plain title and description.
- **Verified:** `./node_modules/.bin/tsc --noEmit` clean, `npm test` **105/105**, `npm run build` clean
  (`tsc --noEmit` + Vite). Backend untouched (no `dotnet test` needed), no migration, no golden moved.

## Recommendations plan — Phase P1: publish the screening funnel (2026-12-02)

Executing `docs/plans/recommendations_plan.md` phase by phase (P0 → P1 → P2 → P3 → P4), running the Section 6 gate
after each phase. P1 is done:

| Change | Where | Evidence |
| --- | --- | --- |
| `BuildFunnelAuditAsync(horizon)` → `SignalFunnelAuditDto` | `Application/Services/SignalOutcomeService.cs`, `Application/Models/FunnelAuditDtos.cs` | reuses the runs already loaded with `.Include(r => r.Funnel)`; three cohorts + per-disposition table + bands + highlights |
| `GET /api/signals/funnel?horizon=` | `WebApi/Controllers/SignalsController.cs` | mirrors `scorecard`: default `WEEK`, `NormalizeHorizon` |
| `FunnelAuditPanel` as the scorecard's second tab | `frontend/src/components/FunnelAuditPanel.tsx`, `ScorecardDialog.tsx` | "Screening funnel" / Simple "What it passed on"; `signalsApi.funnel`, `queryKeys.funnel`, stale 30 s |
| Disposition copy | `plainAdvice.ts`, `types/signals.ts` | `ScreenDisposition` union + `describeScreenDisposition` / `explainScreenDisposition` |

- **Grading rules, pinned by tests.** `IsGraded`/`IsProfitable` decide every cohort and band, so an
  `UNFILLED` reference limit is counted in `UnfilledCount` and never scored. Bands use
  `min(AvgTurnover20dPhp, MedianTurnover20dPhp)` because the floor demands both clear PHP 5,000,000 (and
  ≥ 16 of 20 sessions traded), so the weaker figure is what the rule tested. Empty bands are still
  published, so an empty universe reads as zeros rather than silence.
- **Highlight lists are refused-only.** `PICKED` rows are excluded from both `BiggestAvoidedLosses` and
  `BiggestMissedWinners`: a booked loss is not an avoided one.
- **No-leak invariant.** A four-row funnel leaves `TotalPicks` / `ResolvedCount` / `WinRate` /
  `ActionableRecord` untouched; the same held live, where the scorecard on the probe DB still reported
  17 picks / 2 resolved with unchanged verdict counts.
- **Live check.** `SignalFunnelEntries` is still empty in the real DB (no screening run since the
  migration, and a `run-all` costs a paid call), so the endpoint was exercised on a **copy** of the dev DB
  (`/tmp/pse_funnel_probe.db`, API on `:5241`) seeded with seven funnel rows for the stored WEEK run:
  7 evaluated / 6 with plan / 5 graded / 1 open; picked 1 (+1.63R), ranked-not-picked 2 (1 unfilled),
  excluded 4 (2/3 wins, −0.2167R); bands 1/1/0/5; avoided TRAP −2.5R, MER −1.0R; missed THIN +1.5R,
  CAP +0.35R. Probe DB deleted; real DB untouched (`0` funnel rows, `integrity_check` `ok`); ports released.
- **Verified:** `dotnet build` 0 warnings / 0 errors; `dotnet test` **798 + 1 skipped = 799**;
  `npm test` **105/105**; `npm run build` clean; no migration, no golden moved.

(2026-12-02; newest pass is **recommendations-plan Phase P0** — the ranking call runs with
`think: false` by default, an unauthorised `/api/embed` latches embeddings off for the process after
one warning, the terminal exposes **Run All 4 Horizons** (`POST /api/signals/run-all`) with a
newly-priced/reused notice, and a live `train-all` re-fit left **every** `TrainedHorizonModels` row
`IsActive = 0` (no horizon active on a negative-expectancy fit). Backend was 789+1 before it; no
golden moved, no migration. Before it, the **funnel-audit slice** — every name the screen evaluates is now persisted
with the disposition that decided its fate, and the refused cohort is graded in R on the same ladder as a
pick, so the PHP 5M floor, the trap screen, the 25-name cap and the model's own ranking stop being
unfalsifiable. Backend was 773+1 before it. Builds on the 2026-12-01 calibration-semantics + outcome-cause
pass: `WinProbability` is graded only against the event it actually names, "profitable after fees", through
one `SignalOutcomeSemantics` seam, and every resolution records a deterministic `SignalOutcomeCause`.
**No golden snapshot moved.**)

## Recommendations plan — Phase P0: operational hygiene (2026-12-02)

Executing `docs/plans/recommendations_plan.md` phase by phase (P0 → P1 → P2 → P3 → P4), running the Section 6
gate after each phase. P0 is done:

| Change | Where | Evidence |
| --- | --- | --- |
| `ReasoningEffort` default `""` → `"off"` | `WebApi/appsettings.json` | `ResolveThinkingMode` already maps `off` → `think: false`; the retry that every stored run paid (`ModelRetryCount = 1`) becomes the first path |
| Process-wide embed auth latch (`baseUrl\|apiKey\|model`) | `Infrastructure/Knowledge/OllamaEmbeddingClient.cs` | one `FeedSource.Embeddings` failure + one warning, then `null` with **no** further HTTP call; 5xx/timeout stay per-call |
| `signalsApi.runAll` + **Run All 4 Horizons** action | `frontend/src/api/signalsApi.ts`, `components/TerminalHeader.tsx`, `App.tsx` | rides `busy: 'run'`, invalidates the four `signalsLatest`/`signalsByDate` keys, reloads the view, notice names priced vs reused and `promptBatchSize > 1` |
| Live `train-all` re-fit | `POST /api/signals/train-all` on `:5239` (Development) | DAY 1,865/1,017 · WEEK 2,003/1,112 · MONTH 2,303/1,298 · YEAR 2,378/1,427 train/val trades; **all four `IsActive = 0`**; `GET /api/signals/model` → `isActive: false` ×4 |

- **Why the latch is static.** The typed client is transient and `SqliteKnowledgeService` is scoped,
  so an instance field would be re-created per request and the `401` would repeat on start-up, on
  every upload and on every knowledge query. The latch is keyed by the credential so a different key
  (or a test double) is judged on its own answer. `OllamaEmbeddingClientTests` (4 cases) pins the
  behaviour: one `401` stops the next call, the latch survives a new client of the same credential, a
  `5xx` is **not** latched, and an unconfigured client makes no call at all.
- **Trained models are now honestly inactive.** The stale YEAR row (`ValidationExpectancyR -0.0271`,
  `IsActive = 1`, no policy expectancy) was the only active book; the re-fit rejected all four on
  held-out Brier (DAY 0.225028 vs 0.226060, WEEK 0.241251 vs 0.238973, MONTH 0.243294 vs 0.241759,
  YEAR 0.243626 vs 0.240055), so the neutral prior prices every horizon. YEAR's `PolicyExpectancyR`
  is positive (0.9914) but that alone does not promote: Brier, LogLoss **and** expectancy must all clear.
- **Verified:** `dotnet build` 0 warnings / 0 errors; `dotnet test` **793 + 1 skipped = 794**;
  `npm test` **104/104**; `npm run build` clean; `PRAGMA integrity_check` → `ok`;
  backup `/tmp/pse_signals.db.bak-20261202083849` taken before the training writes.

## Screening-funnel audit (2026-12-02 — the refused half of every screen is now a gradable control group)

**Why.** The 2026-12-01 live audit (`audit-2026-12-01-signal-reliability.md`) read the real book: 7 runs,
67 picks, **0 `TRADE` ever**, 7 resolutions all `LOSS_STOP` −1.0R at `BarsHeld=1`, 3 distinct bets behind
those 7 losses, 57 open, 0 `OutcomeCause` rows. The desk could not tell a bad *screen* from a bad *model*:
only the picks were stored, so every filter could only ever be judged against what it let through.

**What landed**

| Piece | Where |
| --- | --- |
| `SignalFunnelEntry` entity + `SignalRun.Funnel` | `Domain/Entities/SignalFunnelEntry.cs`, `SignalRun.cs` |
| `ScreenDisposition` (9 values) | `Domain/Enums/EdgeTypes.cs` |
| `ScreenDecision` / `ScreenResult` records | `Application/Models/ScreenDecision.cs` |
| `ReferenceAtrPlanBuilder.Build` (one ladder, two callers) | `Application/Services/ReferenceAtrPlanBuilder.cs` |
| `QuantitativeFilterService.Screen` (`SelectCandidates` now a thin wrapper) | `Application/Services/QuantitativeFilterService.cs` |
| `PreparedBook.ScreenDecisions`; funnel build + disposition rewriting in `BuildRun` | `Application/Services/SignalPipelineService.cs` |
| `ResolveFunnelEntry`; funnel grading inside `ResolveOpenSignalsAsync` | `Application/Services/SignalOutcomeService.cs` |
| `UpdateResolvedFunnelAsync`; `Funnel` id-reset on re-save; `Include(r => r.Funnel)` | `Infrastructure/Persistence/SignalRepository.cs` |
| DbSet + entity config (unique `SignalRunId + Ticker`, cascade) | `Infrastructure/Persistence/PseSignalDbContext.cs` |
| `20261201235755_AddSignalFunnelAudit` | `Infrastructure/Migrations/` |

**Verified**
- `dotnet build PseSignalDesk.slnx` → **0 warnings, 0 errors**.
- `dotnet test` → **789 passed / 1 skipped / 790 total** (was 773 + 1; **+16 new tests**).
- `npm test` → **104/104** (frontend untouched).
- `QuantitativeFilterGoldenTests` unchanged and green — the candidate list the model sees did not move.
- `dotnet ef database update` applied `AddSignalFunnelAudit` to `src/PseSignalDesk.WebApi/pse_signals.db`:
  `SignalFunnelEntries` created (0 rows), 7 `SignalRuns` / 67 `SignalItems` untouched. A timestamped backup
  was taken at `/tmp/pse_signals.db.bak-*` first.

**New tests (16)** — 8 in `QuantitativeFilterServiceTests` (all-horizon `SelectCandidates` parity, liquidity
refusal plus the figures it tested, median-vs-mean attribution, hard-trap flag, rank cap, 1-based candidate
numbering, prompt-plan parity for `ReferenceAtrPlanBuilder`, null plan on unusable ATR), 3 in
`SignalPipelineServiceTests` (one row per screened name, picked/not-picked dispositions, refused-and-invented
names never become bets), 3 in `SignalOutcomeServiceTests` (same-ladder grading, plan-less row stays `OPEN`,
funnel graded without being counted as picks), 2 in `SqliteSignalOutcomePersistenceTests` (same-day re-run does
not collide on the unique index; six-field outcome copy).

**Next on this thread (the first item is now done — see Phase P1 above)** — publish the funnel
(`GET /api/signals/funnel`, shipped in the fifteenth pass). Two neighbouring slices are unchanged: train
on the desk's own ledger instead of a 5-year simulation, and persist provider-level skips (a name dropped
for `< 200` bars or a stale Edge close never reaches `Screen`, so it has no row today).

## Calibration semantics & the loss/gain taxonomy (2026-12-01, twelfth pass)



**The defect that mattered most.** The desk publishes `WinProbability` as the probability that a filled
pick ends *profitable after fees under the desk's own exit ladder* — `ProbabilisticEdgeService`'s base
rate is `targetHits + profitTrailExits + profitExpiries` over filled trials. Every grading path, however,
tested `OutcomeStatus is WIN_TARGET or EXPIRED_WIN`, which is the same predicate but read as if it meant
"target touched" — so the Brier score, the calibration buckets and the live calibration offset were
grading a number against a *smaller* event than the one it describes. A book that wins on trailed stops
was punished for being right, and the target-hit rate was never measured at all.

- **One seam** — `Domain/Services/SignalOutcomeSemantics.cs`: `IsProfitable` (the graded event),
  `IsTargetHit` (the narrow diagnostic), `IsBarrierResolved` (target or stop only; a managed exit is
  *censored* w.r.t. the target) and `IsGraded` (settled **and** carries a realized R, so `UNFILLED` can
  never enter a statistic). `SignalOutcomeService`'s scorecard, per-verdict rows, endorsement record,
  live-drift check, calibration offset, desk memory and sector memory, plus `PromptEvalService`'s cohort
  summariser, all read the same helper. No `WIN_TARGET or EXPIRED_WIN` literal remains in Application.
- **New read-outs:** `ForecastReliabilityDto` (`ProfitBrierScore`, `TargetBrierScore` on barrier-resolved
  picks only, `ExpectedCalibrationErrorPct`, realized rate + **95% Wilson band**, `ManagedExitSharePct`),
  Wilson bounds on every `CalibrationBucketDto`, and `OutcomeCauseBreakdownDto[]` (count, graded count,
  average and total realized R per cause, worst first).
- **`SignalOutcomeCause`** — 11 values from `TARGET_HIT` to `UNFILLED`, classified by the pure
  `SignalOutcomeDiagnosis.Classify` in the order gap → trap → too-tight → sector → plain breach. The
  resolver supplies the facts a plan cannot carry (ATR as of the run date, the horizon's ATR stop
  multiple, hard-trap filings after the run, a sector-return lookup from an equal-weight average of the
  stored closes), and passes `GappedThroughStop` **explicitly** because only it knows whether the session
  opened through the resting stop. The two-sided sector rule (`|ticker − sector| ≤ 2pp`) exists so a name
  that fell much harder than its sector cannot be excused as a cluster bet.
- **Persistence:** `SignalItems.OutcomeCause` (`TEXT(32)`, string-converted, migration
  `20261201090032_AddSignalOutcomeCause`; the generated `defaultValue: ""` was hand-edited to `"NONE"`
  because an empty string does not deserialize into the enum). Pre-existing rows stay `NONE` and are
  omitted from the cause table — the evidence to re-derive them was never stored. **Gotcha:**
  `SignalRepository.UpdateResolvedOutcomesAsync` copies the grade field by field, so a new outcome column
  is dropped unless it is added there; `SqliteSignalOutcomePersistenceTests` now pins that path against
  real SQLite.
- **Surfaces:** `SignalItemDto`/`ResolvedSignalDto` carry the cause; the prompt's `RECENT_STOP_OUTS`
  prints `| cause STOP_TOO_TIGHT`; the terminal's scorecard gained a *"What actually ends these picks?"*
  panel, a 95%-band column, a reliability strip, and a plain-language per-pick cause.
- **Verification:** `dotnet build` 0 warnings, `dotnet test` **773 passed / 1 skipped**, `tsc --noEmit`
  clean, `npm test` **104/104**, `npm run build` clean, goldens unchanged.

(2026-12-01; newest pass is the **strict-universe pass** — after the universe was discovered live, an
audit of the whole selection path still found five preselection leaks and closed them: the DQR parser's
compiled 64-name vocabulary, the catalog fallback on a directory failure, the curated-only names appended
to the discovered universe, filing attribution restricted to the catalog, and a `/api/research/catalog`
search list that still served the 64. Verified live: catalog **283 rows** including `APX`, and a real
`run-now` logging `Universe for this session: 283 listed symbol(s), discovered live from the exchange
directory.` → **177 tickers** stored. Before it, the **universe pass** — the traded universe is now
discovered live from the
exchange's own company directory (`companyDirectory/search.ax`: 283 equities on 2026-12-01) instead of
the compiled 64-name `PseTickerCatalog`, which survives only as naming/metadata. Before it, the
**probability-engine remediation** in `ProbabilisticEdgeService` — the
empirical hit rate is shrunk against the effective, non-overlapping sample (`Trials / ForwardWindowBars`),
and a profitable trailed-stop exit is bucketed as `TrailingExits` rather than an expiry. Before it,
**token-cost slice 2 — one Ollama call prices all four horizons**: the session prompt prints the tape once,
the pipeline batches the missing books and records `PromptBatchId`/`PromptBatchSize` provenance, and the
scheduler moved onto `run-all`; fifteen new tests, the single-book prompts verified byte-identical, no golden
moved. Before it, token-cost slice 1 — idempotent `RunAsync(force)` and `POST /api/signals/run-all`. The
newest *feature* source pass is **Milestone 2 — Phase C slice 1, the
63-session correlation haircut**, following Milestone 1 (Phase A + Phase B institutional risk governance &
horizon decision engines), the 2026-11-29 LLM Decision-Quality Upgrade, Phases 1–3 of the 5-tier
institutional research stack, and the forecast accuracy & parity overhaul). Everything past the LLM step is
still unverified live here because the LLM stage was never reached in this shell (the key lives in
user-secrets, which load only in `Development` — see the eleventh-pass note), so the real token saving of the
batch is **not yet measured**. The audit backlog is empty; what remains for a licensed deployment is
per-user identity, audit logging and an external spend cap, none of which this repository can supply.
One reviewed golden moved in Milestone 1: the `YEAR` barrier block in `quantitative_filter_metrics.json`;
all four `backtest_*.json` files are byte-identical, and every pass since has moved no golden.

## LLM utilization verified live (2026-12-01)

The owner asked whether the desk actually *uses* an LLM. Verified from the store and from a live call, not
from the wiring alone. **Yes — the ranking is model-produced, and there is no offline substitute.**

- **Where it is called** (`IOllamaSignalEngine` → `OllamaSignalEngine`, `POST https://ollama.com/api/chat`,
  `Authorization: Bearer`): `GenerateSignalAsync` ranks one book (`run-now`, the scheduler);
  `GenerateSessionAsync` ranks all four horizons in one call (`run-all`, the 15:35 scheduler);
  `EnrichWithFastExtractionAsync` is the optional cheap screening pass (`glm-5.3-flash`);
  `PromptEvalService` backs `POST /api/signals/eval-llm`; `OllamaEmbeddingClient` (`/api/embed`) feeds
  knowledge vectors. **Research is deliberately not LLM-driven** — `TickerResearchService` has no engine
  dependency, so a ticker page's numbers, plan and odds are deterministic.
- **Stored proof.** `SignalRuns` rows 25/31/32 (2026-11-27, YEAR/WEEK/MONTH) carry
  `ModelName = deepseek-v4.1-flash`, **18,373 / 23,660 / 24,806 prompt tokens**, 2,356 / 2,260 / 2,289
  completion tokens, 29.8–33.2 s latency, `ModelRetryCount 1`, `FastExtractionApplied 1`,
  `SchemaConstrained 1`, `Temperature 0.1`, `Seed 42`, four distinct `PromptHash` values. Rows 15/17/18/20
  from 2026-11-25 predate provenance capture (empty model, zero tokens).
- **Live proof (this machine).** With `ASPNETCORE_ENVIRONMENT=Development` the user-secrets key loads
  (`/api/health/feeds` → `embeddingsConfigured: true`) and `POST /api/signals/run-now?horizon=DAY` made
  **three `POST /api/chat` round-trips, all HTTP 200**: the ranking call came back with an empty assistant
  message (`done_reason: length`, 4,096 completion tokens, 10,830 thinking characters), the engine retried
  once with thinking disabled, parsed a real Top 10 — and the desk's own `DAY` net-R:R gate then discarded
  all ten (1.28–1.88 < 2.0) → `502 "The model response did not contain any tradeable ticker… No quant-only
  picks are added."` That is the designed path: the buy list is **model-ranked or the run fails**.
- **Two findings.** (1) The earlier `400 Ollama Cloud is not configured` was **not** a missing key — the key
  sits in user-secrets (`OllamaCloud:ApiKey`, 57 chars) and .NET loads user-secrets only in `Development`,
  which `dotnet run --no-launch-profile` skips. (2) The same key gets **`HTTP 401` from `POST /api/embed`**
  while `/api/chat` answers `200`, so knowledge retrieval is currently on the **lexical fallback**; the
  embeddings call fails soft (one warning per attempt), it never fails a run.
- **Not changed:** no source file. `dotnet build` clean, backend **746 passed + 1 skipped = 747**,
  frontend 104/104.



## Universe pass (2026-12-01 — the Top 10 comes from the whole exchange, not a compiled list)

The requirement: *"we pick top 10 stocks with buy signals — no hardcoded/preselected."* Tracing the
selection path showed the ranking was already dynamic and only the **universe** was not.

- **What was already dynamic (verified, not asserted).** Every pick in the live store carries
  `QuantRank` 1–23, i.e. every one came out of the same session's liquid 25-name candidate list
  (`SelectCandidates` → PHP 5M average **and** median floor with ≥16 traded sessions → hard-trap
  exclusion → horizon-adjusted `ComputeRankScore` → top 25). `BuildRun` iterates only
  `output.Top10`, in the model's order, and discards a ticker outside the candidate set, a pick with
  no thesis, a resolved prior plan, and a `DAY` plan under a net R:R of 2.0 — it never fills a gap
  from a list, and there is no quant top-up at all (zero valid picks fails the run).
- **What was hardcoded: the universe.** `FetchStocksAsync` iterated `PseTickerCatalog.All` — 64 names
  compiled into the binary. No matter how liquid or how strong, a listed name outside those 64 could
  never appear in a Top 10.
- **The fix — discovery, not a longer literal.** New `PseEdgeCompanyDirectory` reads the exchange's own
  company directory (`GET companyDirectory/search.ax?pageNo=N`; five printed columns; fifty rows a
  page; `[Total 284]` in the shell), paged until a page adds no new symbol, ETF rows excluded, cached
  twelve hours, reported through the new `FeedSource.PseEdgeDirectory`. `PseMarketDataProvider`
  resolved the universe as **directory ∪ catalog**, where the catalog is metadata only (aliases,
  disclosure-attribution phrases, curated sector); a discovered name it does not know is built from the
  exchange's row and its sector is mapped into the desk's vocabulary by
  `PseEdgeCompanyDirectory.NormalizeSector`. *(The union and the failure fallback below were removed by
  the strict-universe pass: the universe is now the directory and only the directory.)* A discovered name
  is read **Edge-first** (no doomed Yahoo
  probe). Rollback: `MarketData:EnablePseEdgeUniverse=false` → catalog-only, zero directory traffic.
- **Live verification (this machine, real feed, 2026-12-01).** `POST /api/signals/run-now?horizon=DAY`
  against port 5237:

  ```
  PSE Edge company directory: 283 listed equity symbol(s) discovered live.
  Universe for this session: 283 listed symbol(s) from the exchange directory plus 0 curated name(s) it did not list, 283 in total.
  Market data for 11/27/2026 stored from yahoo-finance+pse-edge (177 tickers, 177 metrics).
  ```

  284 listings − 1 ETF = **283 equities**, and **0** catalog names the directory did not list — so the
  64-name list was a strict subset all along. Of the 177 names that cleared the 200-bar history gate,
  **116 are outside the old catalog** (`AB, ABA, ABG, ABS, ACR, ALTER, APX, AUB, …`), and the model's
  own live pick list named **APX (Apex Mining)** — a name the catalog never carried — which then
  reached the desk's `DAY` net-R:R gate. The run itself ended `502` ("did not contain any tradeable
  ticker… No quant-only picks are added"): all ten model picks were discarded by the pre-existing
  `DAY` ≥ 2.0 net-R:R gate (1.39–1.88, on a BEARISH tape) after the model burned its 4096-token budget
  on thinking (`done_reason: length`, 10,648 thinking chars) and had to be retried with thinking off.
  That is the designed behaviour — an honest failure — and `SignalRuns` stayed at **7**, so no book was
  written. The 2026-11-27 `StockDailyMetrics` rows did widen from 60 to **177** (same session, wider
  universe).
- **Tests: 742 passed + 1 skipped = 743** (was 721+1), `dotnet build` clean. New
  `PseEdgeCompanyDirectoryTests` (five-column page parse with entity decoding and header/ETF drops, the
  full sector mapping as a 14-case theory, page-walk-until-a-page-adds-nothing plus cache reuse, and an
  unreadable directory → no listing + `Failed` feed status) and three
  `PseMarketDataProviderTests` cases (a directory-only name `ZZZ` is fetched and ranked; `EnablePseEdgeUniverse=false`
  keeps the catalog universe). *(That pass also added a "a `500` directory falls back to the catalog
  without failing the run" case; the strict-universe pass inverted it into
  `FetchAsync_refuses_to_rank_when_the_exchange_directory_cannot_be_read`.)*

## Strict-universe pass (2026-12-01 — "no preselected stocks, everything dynamic")

The follow-up requirement was stricter than "the universe is discovered": *"no preselected stocks,
everything is dynamic, we choose top 10 of live stock data."* A grep-level audit of the entire selection
path (candidates, prompt, attribution, import, API) found five remaining places where a compiled list
still decided an outcome, and all five are now closed:

1. **`PseDailyQuotationParser` rejected any symbol outside the 64.** Its default constructor built the
   recognised-symbol set from `PseTickerCatalog.All`, and a row whose ticker was not in that set was
   dropped — so an operator-uploaded official DQR silently contributed foreign flow for 64 of 283 names.
   The parser is now **stateless** and `IDailyQuotationParser.Parse(fileName, content, listedSymbols)`
   takes the vocabulary as an argument. Both callers pass live data: the provider passes the session's
   resolved universe, `DailyQuotationImportService` passes **the stored session's own tickers** (the names
   the exchange listed that day), so the import can never be narrower than the session it enriches. The
   whitespace layout now prefers the **longest** listed token (`SMPH` over `SM`, `ACEN` over `AC`), which
   matters more with 283 symbols than with 64.
2. **A directory failure fell back to the catalog.** `ResolveUniverseAsync` now throws
   `MarketDataUnavailableException` ("The desk does not substitute a curated list: a Top 10 must be drawn
   from the market itself") → `503`. The only catalog path left is the explicit, logged
   `MarketData:EnablePseEdgeUniverse=false` rollback.
3. **Curated-only names were appended to the discovered universe.** Removed: a delisted name can no longer
   keep appearing in a Top 10 forever. The universe is `MapListings(directory)` and nothing else.
4. **Filing attribution only scored the 64.** `AttributeFilings` now takes the session's universe, so a
   disclosure about a name outside the old catalog reaches that name's trap screen and thesis. The one
   universe task is resolved once in `FetchAsync` and shared by the stock fan-out, the Edge pages and the
   DQR import, so those three views of "the market" are identical within a session.
5. **The terminal's search list was still the 64.** `IMarketDataProvider.GetCatalogAsync` is new,
   directory-backed, and `GET /api/research/catalog` is now async and returns the **283 listed rows**;
   `IsTracked` answers from the same universe, and single-name research takes its company name and sector
   from the exchange's row instead of falling back to the raw ticker + `"PSE"`. Because the typed
   `HttpClient` makes the provider **transient**, the discovered list is read back through
   `MarketDataCache.TryPeek` (the cache is the singleton), which is what makes it survive across requests.
   `TickerResearchService.ResolveTicker` became `ResolveTickerAsync` for the same reason: name resolution
   must not read a cold compiled snapshot. (The HTTP route still rejects a non-ticker *shape* with `400` by
   design, so the UI resolves names client-side from the same 283-row list and then asks for the ticker.)

**Live verification (this machine, real feed, 2026-12-01).**

```
GET /api/research/catalog            -> 200, 283 rows, APX present
GET /api/health/feeds                -> PseEdgeDirectory: Ok
GET /api/research/APX?horizon=DAY     -> Apex Mining Co., Inc. | Mining | inCatalog: true | live
POST /api/signals/run-now?horizon=DAY ->
  PSE Edge company directory: 283 listed equity symbol(s) discovered live.
  Universe for this session: 283 listed symbol(s), discovered live from the exchange directory.
  Live market data for the 11/27/2026 PSE session: PSEi 0, BEARISH, USD/PHP 63.6000, 177 tickers …
  Market data for 11/27/2026 stored from yahoo-finance+pse-edge (177 tickers, 177 metrics).
```

The run then stopped at `400 Ollama Cloud is not configured` because `OLLAMA_API_KEY` is unset in this
shell — the LLM stage is unrelated to universe selection, and the market-data stage (the part under test)
completed. Before that stop it proves the strict path end to end: **283 discovered, 0 appended, 177
scored**.

**Tests: 746 passed + 1 skipped = 747** (was 742+1), `dotnet build` clean. New cases: the DQR parser
reads a name the compiled catalog never carried and prefers the longest listed symbol (both with an
explicit `Assert.Null(PseTickerCatalog.Find("APX"))` premise), the provider **never appends a curated name
the exchange does not list** (`TEL` absent from a 12-row directory page), `GetCatalogAsync` serves the
listed universe, and the directory-failure case now asserts the refusal. The default test fixtures answer
the directory URL with the curated rows (which the live directory did list), so every older expectation
still holds — now discovered rather than compiled. `MarketDataCacheTests` unchanged; the new
`TryPeek` sits behind `GetCatalog`/`IsTracked`.

**Known, deliberate limits.** A cold session costs roughly 283 symbol-search + company-page + chart
calls instead of ~64, absorbed by the ten-minute per-URL cache across the four horizons of one session; a
cold run is slower in exchange requests, not in LLM tokens (the candidate table is still capped at 25).
`MarketData:IndexProxyConstituents` (twelve heavyweights) still builds the equal-weight PSEi **proxy** when
the index feed carries no history — it feeds the regime, relative strength and beta, never the universe or
the score of a candidate, so it is benchmark reconstruction rather than a pick list. The PSEi feed itself
reports level `0` (unreported) on this tape, which is why the proxy path is what logs `PSEi 0`.

## Accuracy pass (2026-12-01 — ATR stop floor + endorsed-record split)

Two changes, both from evidence in the live store rather than from opinion. Backend **718 passed + 1
skipped = 719**, frontend **104/104**, `npm run build` clean (`tsc --noEmit` + vite).

- **Corrected diagnosis first.** The five one-bar `LOSS_STOP` picks (0.50–1.05 ATR stops against a designed
  1.5/2.0/2.5) all come from the **2026-11-25 pre-provenance run**. The 27 picks that carry `QuantRank`
  from 2026-11-27 already sit at **1.98–2.52 ATR**. So the graded record is stale and the rest of the
  ledger is unmeasured, not bad. A pre-ship simulation over those 27 picks showed the floor would repair
  **2** (MONTH `PGOLD` 1.06 → 2.0 ATR, MONTH `CNPF` 1.01 → 2.0 ATR), leave **25** untouched and lose **0**
  to the min net R:R gate.
- **`PseBoardLotService.ApplyAtrStopFloor`** — a floor, never a target: `BuildRun` widens any stop closer
  than `AtrStopMultiplier × ATR14`, re-normalizes it (DAY through the static band) and logs the widening;
  a structure stop further away is returned untouched and a non-positive ATR is inert. This closes the
  gap where `ComputeBarrierStatistics` priced the profile ATR barrier while the ticket sat half an ATR
  away, so the printed odds now belong to the plan the reader would place.
- **`SignalScorecardDto.ActionableRecord`** (`TRADE` + `SMALL_SIZE` only, null until one resolves) plus
  per-verdict `BrierScore`, rendered above the all-picks KPIs in `ScorecardDialog` as *"If you only took
  the desk's own buys"*. The headline still counts every pick, because it always has; the split is what
  answers "does acting on the desk make money". Live today: WEEK n=1 −1.0R, YEAR n=1 −1.0R, MONTH null,
  of 18 endorsed picks overall.

New coverage: 3 `PseBoardLotServiceTests` cases (widen / keep a wider structure stop / inert inputs),
2 `SignalPipelineServiceTests` cases (a one-tick WEEK stop is widened to the 1.5-ATR floor on the tick
grid; a 12-ATR structure stop is left alone) and 2 `SignalOutcomeServiceTests` cases (the endorsed split
excludes the `WATCH_ONLY` loss; no record is reported when only `WATCH_ONLY` names have resolved).

Still open: the 16 open `SMALL_SIZE` picks from 2026-11-27 are what the new record will be built from —
nothing to conclude until they resolve.

## Legal hardening (2026-12-01 — the clause a reader actually accepts)

- **`DISCLAIMER.md` §8** now disclaims merchantability, fitness, title, accuracy, completeness, timeliness
  and non-infringement by name, states that **no output is warranted correct** (enumerating prices, levels,
  board lots, ticks, indicators, probabilities, expected values, verdicts, theses, pre-mortems, backtests,
  scorecard statistics and disclosure summaries), and says the desk can be wrong *because its inputs are
  wrong* — delayed/partial/unreported feeds, unadjusted corporate actions, missed filings, a misreading
  model, a defect in the code. Liability language now covers contract, tort (including negligence) and
  strict liability, and whether or not the loss was foreseeable. Last-reviewed date moved to 2026-12-01.
- **`DISCLAIMER.md` §10 (new) — "Assumption of risk and indemnity"**: the reader accepts the whole risk,
  including losing a position outright, and indemnifies the authors against claims arising from their use,
  their orders, decisions taken on any figure or verdict, and any third party they let use the software in
  breach of `LICENSE`. Carved out for wilful misconduct / gross negligence and for liability Philippine law
  will not allow to be limited. (The earlier sections 1–9 keep their numbers, so every existing cross-
  reference — README §7, `THIRD_PARTY_NOTICES.md` §6, `PRIVACY.md` §3 — still points at the right place.)
- **`legalConsent.ts`** gained the matching *"You carry the risk"* card and `CURRENT_LEGAL_VERSION` moved
  `2026-11-v2 → 2026-12-v1`, so every browser is re-prompted through `LegalDisclaimerGate`.
  `LegalDisclaimerGate`'s hard-coded *"Five things worth knowing"* had already drifted from the six live
  sections and now reads `LEGAL_SECTIONS.length`; `legalConsent.test.ts` asserts the new card exists and
  that its body carries both the no-warranty and hold-harmless sentences.

Not a substitute for counsel: `LICENSE` (non-commercial, no redistribution, "as is", liability cap
naming trading losses) plus these two sections cover the third-party path, but only a Philippine lawyer
can confirm the SEC/Consumer Act/Data Privacy Act posture. **Nothing here was reviewed by one.**

## Two dark feeds closed with probe evidence (2026-12-01)

- **PSEi: unfixable from the source, and the proxy is correct.** `PSEI.PS` on Yahoo returns a live quote
  (5,611.97) with **one bar** at `range=1mo/3mo/5y`, `interval=1d` and `1wk`, and **zero bars** with
  explicit `period1/period2`. The single-bar answer is what the vendor serves, not the `dropZeroVolume`
  filter, so `ResolveIndexAsync`'s equal-weight heavyweight proxy is the intended design; the level and the
  index moving averages legitimately stay `unreported`/`0` when the quote is not session-dated. No code
  changed — inventing a level or a 50/200 DMA would be the opposite of honest.
- **DQR: manual import only.** `documents.pse.com.ph/DailyQuotationReport/DQR-*.pdf` and
  `edge.pse.com.ph/marketReport/` both answer `404`; PSE addresses the report by internal document id, so
  `PseDailyQuotationUrlTemplates` stays `[]` until a stable date-addressed URL exists. The supported path
  is already wired in three places in `App.tsx`: `QuotationReportImportButton` →
  `POST /api/signals/quotation-report` applies an uploaded DQR to a stored session and fills
  `NetForeignTodayPhp`, which restores the 15-point pillar for that session.

## Signal reliability audit (2026-12-01 — "can I put real money on this?")

Full document: **`memory-bank/audit-2026-12-01-signal-reliability.md`**. Answer: **not yet**, and the reason
is measurable rather than vague. Docs-only, so the suite did not move (backend 718+1, frontend 104).

- **Effective n, not `trials`.** `ComputeBarrierStatistics` strides every bar (stride 1) over a fixed
  forward window, so `trials` are 90-99% overlapping. Honest sample size is `bars / window` → DAY ~70,
  WEEK ~21, MONTH **~5**, YEAR **~2**, for every name. Consequence: `PNB MONTH` prints `P(win)=0.488`
  (CI [0.05, 0.93]) and the best number in the record, `ICT YEAR` `EV=+0.443R`, prints `P(win)=0.524`
  (CI [0.00, 1.00]). Because `EV`'s sign is the `SMALL_SIZE`/`WATCH_ONLY` switch, most verdicts are
  decided inside noise.
- **The geometry is fee-negative.** 61 names × 3 years, 43,933 entries, stop-before-target convention,
  friction on both legs at 0.690%: gross E[R] −0.06…+0.08, **net E[R] −0.05…−0.25R**, realized wins
  32-37% against a 38-40% breakeven. Friction is 0.125R at a 2-ATR stop and 0.26R at 1-ATR: **stop width
  is fee efficiency**, which is the durable lesson of the pre-floor book.
- **Selection does earn something.** Top-3 by trailing 168-bar target-hit rate: **+0.110R vs −0.232R** for
  the pool; over 40 random 30-name universes the edge averaged +0.226R (sd 0.129) and helped 95% of the
  time. Momentum, thin, measured with free close fills — but real, and it is the one result that supports
  the design rather than indicting it.
- **The record itself proves nothing yet.** 67 picks = 31 ticker-sessions; 18 endorsed = 9 ticker-sessions
  = **5 + 4 distinct names**; 5 graded losses = **3 distinct bets** (AEV ×3, AP ×2, JFC ×1). Forward
  windows are 3/10/42/126 sessions, so the endorsed YEAR pick grades ~June 2027.
- **Self-contradiction to fix if trading ever starts:** both sessions are `BEARISH` with
  `RecommendedCashPct = 100` while the cards print buy bands, and `TRADE` requires a non-`BEARISH` regime,
  so 0 of 67 picks could reach the top tier.
- **Gate gained a calibration clause:** the realized win rate on ≥30 endorsed picks must land **inside the
  CI** of the `P(win)` printed at the time, not merely positive.




## Token-cost pass, slice 2 (2026-11-30 — one call prices the whole session)

Slice 1 stopped paying twice for the same book. Slice 2 stops paying four times for the same tape: the four
books of a session are ranked by **one** model call whose prompt prints the shared market block once.

| Command | Result |
| --- | --- |
| `dotnet build` (backend, `PseSignalDesk.slnx`) | **Build succeeded. 0 Warning(s) 0 Error(s)** |
| `dotnet test` (backend) | **Failed: 0, Passed: 711, Skipped: 1, Total: 712** (9 s) — +15 tests, **no golden moved** |
| `cd frontend && npm test` | **104/104 pass, 0 fail** (unchanged — no frontend code in this slice) |
| prompt identity harness (temporary test, removed after) | `BuildSystemPrompt` for all four horizons and `BuildUserPrompt` for all four: **byte-identical** before vs after the prompt-builder refactor |

What works now:

- **`IOllamaSignalSessionEngine`** (`GenerateSessionAsync(OllamaSessionRequest) → OllamaSessionResult`) is
  implemented by the same `OllamaSignalEngine`; `SignalPipelineService` picks it up with a cast on the
  injected `IOllamaSignalEngine`, so a test double (or any engine that only knows the single-book contract)
  degrades to one call per book instead of failing.
- **The prompt.** `BuildSessionSystemPrompt` composes the system prompt from **one copy** of every rule
  (missions become a list; rules 4/7/8/14 speak per book), and `BuildSessionUserPrompt` prints the market
  block once followed by one `### BOOK: <HORIZON>` section per book (playbooks, candidates, yesterday's
  list, book state). `SessionResponseSchemaJson` is built from a single book template — **no `$ref`**,
  because structured-output backends compile the schema into a grammar — and a book's `top_10` may be empty
  so one hopeless book cannot poison the other three.
- **The parser.** `SignalJsonParser.ParseSession` validates each book independently and returns the valid
  ones plus horizon-prefixed errors; a book that fails is re-asked on its own.
- **The pipeline.** `RunAsync` is now `LoadTapeAsync` → `PrepareBookAsync` → engine → `FinalizeBookAsync`.
  `RunAllAsync` loads the tape once (`LoadTapeAsync` with `AllHorizons[0]` as the disclosure fan-out
  horizon, exactly what the old first-book loop did), prepares every missing book, and sends them as one
  `OllamaSessionRequest`. `GenerateBooksAsync` falls back to per-book when the session call throws and
  re-asks only the books the session left out.
- **Isolation.** A horizon that cannot be prepared, a book the model fails to price, and a book whose
  deterministic tail rejects its answer are each logged and skipped; the others are still stored and the
  first error is rethrown afterwards, so the endpoint's 400/502 and the retry semantics are unchanged.
- **Provenance.** `SignalRun.PromptBatchId` (nullable, 64) + `PromptBatchSize` (default 1), migration
  `20261130113524_AddSignalPromptBatchProvenance`, surfaced as `ModelProvenanceDto.PromptBatchId/Size`.
  Four runs of one call share the id and the call's token counts.
- **Budgets.** `OllamaCloud:SessionNumCtx` 32768, `SessionNumPredict` 8192,
  `SessionRequestTimeoutSeconds` 300 (pinned in `appsettings.json`). Each call now enforces its own budget
  with a linked `CancellationTokenSource`, and the typed client's `Timeout` is only the outer ceiling
  (max of both + 30 s), so the single-book 180 s bound is unchanged.
- **Scheduler.** One DI scope for the session (the fast-extraction latch now covers all four books) and
  `RunAllAsync(runDate, force: true)`; per-book isolation keeps the old "one bad horizon cannot block the
  other three" property.
- **Fast extraction.** One cheap pass per session, built from the book with the widest candidate table and
  attached to every book — four calls would have given back what the batch saved.

Still open:

- **Real token counts.** `OLLAMA_API_KEY` is unset here, so the estimated ~13–17k session prompt vs ~36k
  for four calls is still an estimate. Measure on the next live run before tuning `SessionNumCtx`.
- **No UI surface for the batch.** The batch id is in the API only; the terminal does not show it.
- `PromptEvalService` (the `eval-llm` benchmark) still prices one book per call on purpose: it compares
  prompts, so a mixed session would compare two things at once.

## Token-cost pass, slice 1 (2026-11-30 — idempotent runs + `run-all`)

The goal was to stop paying twice for the same four-horizon ranking. This slice changes **no prompt and
no model setting**; the batching itself (one Ollama session call for four books) shipped as slice 2, above.

| Command | Result |
| --- | --- |
| `dotnet build` (backend, `PseSignalDesk.slnx`) | **Build succeeded. 0 Warning(s) 0 Error(s)** |
| `dotnet test` (backend) | **Failed: 0, Passed: 696, Skipped: 1, Total: 697** (9 s) — +6 tests, **no golden moved** |
| `cd frontend && npm test` | **104/104 pass, 0 fail** |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 224ms` |

What works now:

- **`RunAsync(runDate, horizon, force)`** returns the stored book for `(runDate, horizon)` with
  `Reused = true` and never calls the model. The check runs before the fetch and again after a
  weekend/holiday re-date; `force = true` regenerates. The 3-argument overload keeps its signature
  and means `force = false`; the 15:35 scheduler passes `force: true` so a pre-close manual run
  cannot suppress the post-close re-rank.
- **`POST /api/signals/run-all?date=…&force=false`** → `RunAllAsync` loops
  `ProbabilisticEdgeService.AllHorizons` (DAY, WEEK, MONTH, YEAR) under one `DeskWorkGate` lease and one
  `MarketDataProvider.InvalidateCache()`, reusing stored horizons. A failure answers the same
  400/502/503 as `run-now` through one `RunFailure` helper; completed books stay stored, so a retry only
  pays for the missing horizons.
- **`DeskRateLimitPolicies.Session`** + `Compliance:SessionRequestsPerHour` (default `6`, clamped
  1–1000, pinned in `appsettings.json`). One `run-all` can spend four rankings while the limiter counts
  requests, so the whole-session endpoint gets a quarter of the expensive budget; the `429` detail now
  names it. `run-now` stays on `Expensive`.
- **Reused DTOs are enriched like the list endpoints.** `EnrichReusedRunAsync` re-reads the stored run
  and attaches fundamentals, insider flow, foreign streaks, research notes and a freshly sized order
  ticket (best-effort: a failure returns the plain book). `BuildEnvelopeAsync` and the reuse path now
  share `LoadStoredInstitutionalContextAsync`, so the two cannot drift.
- **Terminal.** `signalsApi.runNow(horizon, date, force)`; the header action passes
  `force = viewingHistory`, so "Re-run This Day" regenerates a past session while the latest session is
  never bought twice. The notice reads "Already screened…" / "N names already ranked…" when `reused`.
  `SignalRun.Reused` is optional on the TS type; no other shape changed.

Known limitations / next candidates:

- **The actual batching is still open (slice 2).** One session call returning four books was estimated
  at ~13–17k prompt tokens versus ~36k today; it needs a `SessionSignalOutput`/`ISessionSignalEngine`,
  book-scoped prompts and schema, a parser split, larger `NumCtx`/`NumPredict` and a per-book fallback.
  Two decisions block it: (a) an EF migration for `PromptBatchId`/`PromptBatchSize` versus four rows
  sharing one `PromptHash`, and (b) whether the scheduler moves to `run-all` or keeps its per-horizon
  loop (moving it would also let the fast-extraction latch cover all four horizons via one DI scope).
- **The scheduler still runs four scopes**, one per horizon, so it repeats the optional fast-extraction
  call four times — the latch is per engine instance, not per session. `run-all` shares one scope for
  all four, so the latch does hold there.
- **No UI surface for `run-all` yet**: it is an operator/`curl` endpoint (and the future slice-2 seam).
- Live token counts are still unmeasured; `OLLAMA_API_KEY` is unset in the shell.

## Audit remediation verification (2026-11-30 — A-02 … A-14, the rest of `docs/audits/audit_report.md` §3)

Every remaining finding from the consolidated audit is fixed. The per-finding evidence is in `docs/audits/audit_report.md` §3
and the status table in §4; this is what was run.

| Command | Result |
| --- | --- |
| `dotnet build PseSignalDesk.slnx` | **Build succeeded. 0 Warning(s) 0 Error(s)** |
| `dotnet test PseSignalDesk.slnx` | **Failed: 0, Passed: 690, Skipped: 1, Total: 691** (8 s) — +21 tests, **no golden moved** |
| `dotnet restore PseSignalDesk.slnx --locked-mode` | restores all 5 projects against the committed `packages.lock.json` files |
| `cd frontend && npm test` | **104/104 pass, 0 fail** (+3 `operatorKey` cases) |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 373ms`, `index-DkNinVwZ.js` 97.33 kB → 27.25 kB gzip |
| live `:5299` Production (`/tmp/psedesk-audit2.db`, deleted; port confirmed free) | five security headers on `200`/`400`/`403`//health; **no `Server:` header**; book `-rw-------`; `GET /api/research/NOTAREALTICKER` → **400** naming `/api/research/catalog`; licensed mode → catalogue read **401** without `X-PseDesk-Key` and **200** with it, `/health` **200**, `OPTIONS` **204**; `RequireOperatorKeyOnReads=false` → read **200** while an unkeyed write stayed **401** |

New tests: `SecurityHeadersMiddlewareTests` (header set, survives `Response.Clear()`, no overwrite — driven by a
response feature that runs `OnStarting` the way Kestrel does), eight `ComplianceGuardMiddlewareTests` cases for keyed
reads (default on in licensed mode, opt-out, personal default, personal opt-in, preflight exemption, `503` without a
key), four `PseTradingSessionRulesTests` (next-year coverage, fixed-date fallback, weekend/holiday, table shape), two
`PseBoardLotServiceTests` band-edge cases, seven `ResearchControllerTests` (five impossible shapes refused with zero
fetches, `FOO`/`ict.ps` still fanning out) and three `operatorKey` cases.

## A-01 fix verification (2026-11-30 — bounded portfolio inputs)

`docs/audits/audit_report.md` §3/A-01 reproduced a `500` from `GET /api/portfolio/order-ticket?entry=<decimal.MaxValue>` and a
sticky account break from `PUT /api/portfolio/settings {"startingCapitalPhp": <decimal.MaxValue>}` (`200` persisted,
then every ordinary ticket `500`s). Both are fixed at the **application service**, so the blotter and the signal
paths obey one rule. Full before/after evidence and file:line references are in `docs/audits/audit_report.md` §3/A-01.

| Command | Result |
| --- | --- |
| `dotnet build PseSignalDesk.slnx --disable-build-servers -m:1` | **Build succeeded. 0 Warning(s) 0 Error(s)** |
| `dotnet test tests/PseSignalDesk.Tests/PseSignalDesk.Tests.csproj --no-build` | **Failed: 0, Passed: 669, Skipped: 1, Total: 670** (9 s) — 663 + 6 new regression tests; **no golden moved** |
| live probes on `:5299` (`/tmp/psedesk-fix.db`, deleted; zero `OverflowException` in the log) | ticket with `entry=<max>` → **400**; `PUT settings` with capital `<max>` → **400** and the account untouched; capital `1e9` → **200**, `1e9+1` → **400**; ordinary ticket at `1e9` → **200** (PHP 10m risk budget); `POST /trades`, `PATCH /trades/1/stop`, `POST /trades/1/close`, `POST /trades/1/trim` with `<max>` → **400** each; a real close at 190 → **200** |

What changed: `PortfolioService.NormalizeOrderPlan` + `MaximumStartingCapitalPhp` (PHP 1bn) bound every portfolio
level and the capital/cash, all as `PortfolioRuleViolationException` → `400` (this also turned `POST /trades` with a
zero entry from an unhandled `500` into a `400`); `AboveTradableCeiling` covers the stop/exit/trim legs, which used to
settle a position at PHP 0; `PseBoardLotService.NormalizeTradePlan` checks `normalizedEntry > MaximumTradablePrice -
entryTick` **before** adding (the overflow site) and asserts `target > entry` after the nudge loop; `OrderTicketCalculator`
divides the percentage before multiplying equity and routes every `equity × fraction` through `ScaleOrZero` and every
`pesos ÷ cost` through `SharesAffordable` (floored, saturated at `int.MaxValue`). Six tests pin it:
`NormalizeTradePlan_rejects_a_price_with_no_orderable_tick_above_it`,
`UpdateSettingsAsync_rejects_starting_capital_above_the_desk_ceiling`,
`GetOrderTicketAsync_rejects_an_entry_above_the_tradable_ceiling`,
`OpenTradeAsync_rejects_an_entry_above_the_tradable_ceiling`,
`CloseTradeAsync_rejects_an_exit_price_above_the_tradable_ceiling`, `Build_never_overflows_when_equity_is_absurd`.
The same pass corrected the README drift A-05 logged (`670`/`669` test counts, `MaxSnippets` 10, the nine macro dials)
and added the `eval-llm` row (A-04); A-09 fell out of the `NormalizeTradePlan` hardening.

## Audit verification (2026-11-30 — consolidated `docs/audits/audit_report.md`, read-only)

A full audit of every controller, middleware, service, infrastructure adapter and domain rule, plus a live smoke test
of the API on a throwaway DB (`/tmp/psedesk-audit.db`, `:5299`; DB and listener removed afterwards, operator's
`pse_signals.db` untouched). No source file was modified. Deliverable: **`docs/audits/audit_report.md`**;
`docs/audits/security_audit_report.md` now carries a "superseded 2026-11-30" banner.

| Command | Result |
| --- | --- |
| `cd backend && dotnet test PseSignalDesk.slnx` | **Failed: 0, Passed: 663, Skipped: 1, Total: 664** (12 s) — the skip is the manual replay benchmark |
| `cd frontend && npm test` | **101/101 pass, 0 fail** |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 272ms`, 139 modules, `index-*.js` 97.33 kB → 27.26 kB gzip |
| `npm audit` / `npm audit --omit=dev` | `found 0 vulnerabilities` (both) |
| `dotnet list package --vulnerable --include-transitive` | no vulnerable packages in all 5 projects |
| live probes on `:5299` | loopback OK; cross-site `POST` with a foreign `Origin` → **403**; `reindex` ×10 → `200`, then **429 + `Retry-After: 3600`**; `lookbackDays=0` → **400**; `eval-llm?sessions=99` → **400**; `date=not-a-date` → **400**; `horizon=FORTNIGHT` → **400**; `/api/research/NOTAREALTICKER` → **503** |
| `git status --porcelain` + `git check-ignore -v` | clean tree; `*.db`, `*.db.bak*` and `frontend/dist` all ignored |

**One open defect at audit time (A-01, reproduced).** `order-ticket?entry=<decimal.MaxValue>` → `500` (`OverflowException`
at `PseBoardLotService.cs:1096`), and `PUT /api/portfolio/settings {"startingCapitalPhp": <decimal.MaxValue>}` → `200`
persisted, after which every ordinary ticket answers `500` (`OrderTicketCalculator.cs:261`) until the capital is reset.
**Fixed later the same day** (see *A-01 fix verification* above), and so was everything else in §3 of that report —
documentation drift (A-04/A-05), the nudge loop (A-09), headers/HSTS (A-02), keyed licensed reads (A-03), regexes
(A-06), the upstream ceiling (A-07), the proxy caveat (A-08), the band edges (A-10), the calendar tripwire (A-11), lock
files (A-12), the `0600` book (A-13) and the ticker shape gate (A-14). See *Audit remediation verification* above and
`docs/audits/audit_report.md` §4.


## Phase C slice 1 verification (2026-11-30 — 63-session correlation haircut)

A new long that duplicates a holding already in the book is funded at `0.50x` (worst pairwise ρ ≥ 0.85) or `0.75x`
(0.70 ≤ ρ < 0.85) of its risk unit, or not at all if the pair cannot be measured.

| Command | Result |
| --- | --- |
| `dotnet build PseSignalDesk.slnx --no-restore --disable-build-servers -m:1` | **Build succeeded. 0 Warning(s) 0 Error(s)** |
| `dotnet test tests/PseSignalDesk.Tests/PseSignalDesk.Tests.csproj --no-build` | **Passed: 663, Skipped: 1, Failed: 0** (9 s) — 649 + 14 new tests |
| `./node_modules/.bin/tsc --noEmit && npm test` | `tsc` clean, **101/101 pass, 0 fail** |
| `git status --short …/Application/Golden` | only `quantitative_filter_metrics.json` modified (the Milestone 1 `YEAR` block); `git diff … \| grep -c '^[+-][^+-]'` → **80** lines, unchanged by C1 |

**How it works.** `PortfolioCorrelationService` (Application, pure, no I/O) computes Pearson ρ over the trailing 63
daily returns from `GetMetricsRangeAsync`; `BuildCloseSeries(metrics, asOfDate)` drops rows dated after the book's own
session and non-positive closes, so a re-run of an old session cannot see a future price. `ComputeHaircut` takes the
worst **positive** ρ against the open book — a negative ρ is a hedge, not a duplicate — skips same-ticker orders (a
pyramid add is one position growing) and returns `1.00x` with no warning whenever fewer than 20 returns overlap or a
series is flat. `PortfolioService.GetBookSizingSnapshotAsync` makes the single range read (session − 126 calendar
days, only when the book is non-empty) and `BookSizingSnapshot.For` computes the haircut per candidate, so every
ticket on a run and every manual ticket carries `CorrelationRiskMultiplier` / `CorrelationRiskWarning`;
`OrderTicketCalculator` multiplies it into `riskFraction` inside the governor clamp, which means shares fall while
entry, stop, target, board lot, verdict and every fee stay exactly where they were. `CURRENT_BOOK:` also prints
`book correlation: SM/SMPH 0.93` (worst open pair ≥ 0.70) through a new default-null `PromptBookContextDto` field, and
the system prompt has one added rule about not answering concentration with a duplicate.

**Tests (14 new).** `PortfolioCorrelationServiceTests`: identical returns → ρ 1.0; a mirrored series → ρ −1.0 and no
haircut; the band theory built from two orthogonal signals, so 0.95 / 0.80 / 0.40 are the *design* correlations and
map to `0.50x` / `0.75x` / `1.00x`; worst-pair selection; thin overlap; flat series; unknown ticker / empty book /
pyramid; point-in-time `BuildCloseSeries`. `OrderTicketCalculatorTests`: a `0.50x` context halves the risk budget to
PHP 5,000 and prints the warning. `PortfolioServiceTests`: end-to-end, two names compounding by the same daily return
→ the candidate's ticket is funded at ~PHP 5,000 instead of PHP 10,000. `OllamaPromptBuilderTests`: the new
`book correlation:` line renders in `CURRENT_BOOK:`.


## Milestone 1 verification (2026-11-30 — Phase A risk/execution honesty + Phase B horizon decision engines)

The institutional decision-quality gaps were closed **without a database migration**, and the walkthrough's claims
were re-verified against the source and by a full local run (not just carried forward):

| Command | Result |
| --- | --- |
| `dotnet build PseSignalDesk.slnx --no-restore --disable-build-servers -m:1` | **Build succeeded. 0 Warning(s) 0 Error(s)** (3.59 s) |
| `dotnet test tests/PseSignalDesk.Tests/PseSignalDesk.Tests.csproj --no-build` | **Passed: 649, Skipped: 1, Failed: 0** (8 s) — 645 before the ranking fix plus 4 new tests; the skip is `BacktestGoldenTests.Benchmark_reports_elapsed_time_and_allocations` |
| `./node_modules/.bin/tsc --noEmit && npm test` | `tsc` clean, **101/101 pass, 0 fail** (364 ms) |
| `git status --short …/Application/Golden` | only `quantitative_filter_metrics.json` modified; `backtest_DAY/WEEK/MONTH/YEAR.json` clean |

**Phase A** — `PseCorporateGroupCatalog` (11 groups, 2 names / 35% defaults) enforced in `OrderTicketCalculator`,
`BookSizingSnapshot`, `PortfolioService` (open **and** pyramid paths, plus a summary alert) and the prompt's
`CURRENT_BOOK:`; `BookSizingSnapshot.ResolveEventRiskThrottle` (`0.50x` DAY/WEEK, `0.80x` MONTH, YEAR exempt, a
`HIGH`-impact event `0..2` days out) multiplied into the risk fraction and loaded from
`PortfolioService.GetBookSizingSnapshotAsync`; `PortfolioService.OpenTradeAsync` now hard-rejects a hard-drawdown
halt, a `LiveDriftStatus.HALTED` horizon, a sector or conglomerate breach, and a clip above `2%` of 20-day turnover;
`HorizonProfile.MaxEntryWaitBars` (1/3/5/10) makes a never-printed limit entry resolve `UNFILLED` instead of filling
on a crash-back months later.

**Phase B** — `FundamentalEdgeContext` feeds `QuantitativeFilterService.ComputeInstitutionalSleeve` (bounded
`[-12, +14]`) at pre-screen and `ProbabilisticEdgeService.ComputeInstitutionalTilt` at pricing (the only path that
widens the structural tilt bound to `[-0.16, +0.12]`), wired through `SignalPipelineService` and
`TickerResearchService`; `HorizonProfile.UsesSma50Trail` makes the `+1.5R` trail follow `SMA50` on MONTH/YEAR
(`PositionActionSignal.TRAIL_STOP_SMA50`, backtest `TRAIL_SMA50`) while DAY/WEEK keep `EMA20`, across the ledger,
blotter, replay, trainer and the React terminal.

**Golden movement (reviewed, not regenerated).** `quantitative_filter_metrics.json` changed on 40 lines —
exactly 40 `BarrierStatsJson` values and 40 `EmpiricalWinRateYear` values; every `DAY`/`WEEK` block is
byte-identical and nothing else moved.
The `YEAR` barrier block shows `averageWinR` `1.5899 → 1.6510` and `1.6311 → 1.7101` with the matching win-rate and
target-hit shift — exactly the intended effect of trailing `SMA50` instead of `EMA20` on a multi-year book.

**Documentation reconciliation (this pass).** The code shipped first; `systemPatterns.md` (new section + three
stale tilt/trail lines corrected), `techContext.md` (649), `progress.md` (this section, snapshot and counts),
`projectbrief.md` (649 / 101) and `productContext.md` (`TRAIL_STOP_SMA50`) were brought back in sync afterwards —
the gap this pass exists to close.

**The ranking seam is now one function.** Candidate rank was sleeve-aware while the prompt's printed
`horizon_score` was context-free, and the two disclosure fan-outs re-sorted without the sleeve.
`QuantitativeFilterService.ComputeRankScore(metric, profile, ctx)` is now the single composite behind
`SelectCandidates`, `SelectDisclosureFanout` (which takes the same optional context, so a sleeve promotion cannot
slip past the per-company trap screen), the filing-body top-10 and `MarketDataMapper.ToCandidate`; the pipeline
builds one context per candidate and reuses it for `SetupEdgeRequest`. The filing-body ranking moved after the
insider and foreign-flow lookups the sleeve reads, so its top-10 is ranked on complete evidence. `ctx == null`
reproduces the old score exactly, which the goldens confirm: **not one byte moved**. Four tests pin it
(`ComputeRankScore` null-equivalence, sleeve addition + clamp, fan-out/candidate agreement, prompt score parity).

**Next.** Milestone 2 — Phase C, slice 2 (**C2 beta-adjusted net exposure**): `StockDailyMetric.Beta252d` is already
computed, so `NetBetaVsPsei = Σ (buyCost / equity × β)` with unreported names counted and reported is arithmetic, not
ingestion — new `PortfolioSummaryDto` fields plus a `CURRENT_BOOK:` line, advisory only (never a gate, never a price).
Then C3 weakest-holding swap analyzer, C4a per-horizon capital sleeves (migration) and C4b cash-dividend ledger
(migration). C2–C3 need no migration and must leave every golden byte-identical; C4a/C4b are additive migrations whose
defaults preserve today's books. The slice detail lives in `activeContext.md`. Phase D (Pillar 1B split/stock-dividend
quarantine + live `PromptEvalService` benchmark) stays deferred.
Phase C/D break the "zero migrations" property of Milestone 1 — that is expected and must be stated in the commit.

## Frontend change (2026-11-28 — the palette is automatic by the local clock)

The header's `Light | Dark` segmented switch, its `L` shortcut, the persisted `psedesk.theme` key and the
`prefers-color-scheme` fallback are gone. `lib/theme.ts` now owns one policy: **light on the reader's local
`[06:00, 18:00)`, dark otherwise**. `themeForTime(now)` is the pure decision, `millisecondsUntilThemeChange(now)`
returns the distance to the next boundary, and `useAutomaticTheme()` repaints `data-theme` on that boundary
(plus 1 s of slack) and re-syncs on `visibilitychange` because a background tab throttles timers. The dependency-free
pre-paint script in `index.html` duplicates the two boundaries (06 / 18) so the first frame is already correct,
and deletes the retired `psedesk.theme` key. `TerminalHeader` is one control lighter on both the desktop row and
the phone sheet; `lib/shortcuts.ts` no longer binds `L`, and the legal notice now says the browser keeps only the
acceptance flag and the view mode. **6 TypeScript files (one of them the new test) + `index.html`**, no API, DTO
or dependency change.

| Command / probe | Result |
| --- | --- |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 135 modules transformed`, `✓ built in 208ms` |
| `cd frontend && npm test` | `ℹ tests 93 · ℹ pass 93 · ℹ fail 0` (90 → 93: 2 palette tests + 1 unbound-`L` test) |
| bundle grep (`dist/assets/*.js`) | `Light / dark`, `toggle-theme` and `Colour theme` all absent |
| headless Chrome, real 21:00 clock, seeded gate | `data-theme="dark"`, `theme-color #05080d`, no `[aria-label="Colour theme"]`, no ☀/☾, `psedesk.theme` → `null` |
| same page, `Emulation.setTimezoneOverride: America/New_York` (08:00) | `data-theme="light"`, `theme-color #f3f6fb`, still no switch, stale key still gone |

## Frontend fix (2026-11-28 — scrollbars appear on hover, not permanently)

The horizontal rails (Pro tables, ledger, replay, scorecard, tab rail) and every dialog sheet drew their bar
all the time: `.scroll-x` painted a 6px `--color-line` thumb whether or not the reader was near it, so a dense
table sat in a permanent gutter. `.scroll-x` and the new `.scroll-y` now reserve the same 6px
(`scrollbar-width: thin`) but keep the thumb `transparent` until `:hover` / `:focus-visible` on a hover-capable
pointer, when it flips to `var(--color-line)`; touch devices keep the always-thin bar because they cannot
hover, and `.no-scrollbar` rails stay hidden. `DialogContent` swapped `overflow-y-auto overscroll-contain` for
`.scroll-y`. **2 edited source files**, no API, DTO, test or dependency change.

| Command / probe | Result |
| --- | --- |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 201ms` |
| `cd frontend && npm test` | `ℹ tests 90 · ℹ pass 90 · ℹ fail 0` |
| headless Chrome 900×700, CDP `Input.dispatchMouseEvent` | thumb `rgba(0, 0, 0, 0)` at rest → `rgb(30, 45, 61)` while hovered, on both `.scroll-x` and `.scroll-y` |
| built CSS | `@media (hover:hover)` sets `scrollbar-color: transparent transparent`; the thumb flips on `:hover`/`:focus-visible`; `.scroll-y` emitted |

## Frontend fix (2026-11-28 — the Risk sizer card regains its padding)

`RiskSizerBar`'s card carried `p-3.5.5`, which is not a step on Tailwind's spacing scale, so no padding rule was
generated and the odds bar and tiles sat flush against the border inside `TickerDetailDialog`. Both section
wrappers (the legacy-odds notice and the live card) now use `p-3`, the padding every sibling
`rounded-xl border border-line/70 bg-ink-850/60` card uses; the `Risk-sized` tile also stops passing a duplicate
`text-fg` tone. **1 edited source file**, no API, DTO, test or dependency change.

| Command | Result |
| --- | --- |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 225ms`; CSS hash unchanged (`index-C24awTrx.css`) because `p-3` was already in the sheet |
| `cd frontend && npm test` | `ℹ tests 90 · ℹ pass 90 · ℹ fail 0` |
| `grep -rn 'p-3\.5\.5' frontend/src frontend/dist` | no match — the malformed token is gone from source and bundle |

Known gap (unchanged): the class list is not validated anywhere, so an unknown utility still degrades to a
missing style instead of a build failure.

## Latest verification (2026-11-28 — the `train-all` refit, and a dividend column that cannot learn yet)

Next step of the Pillar 1A/2A note: refit the four stored books so they learn the two new columns, then decide
the ±12pp tilt widening **from the numbers**. The refit ran on the real `pse_signals.db` (no other instance was
listening on `:5236`/`:5299`), and measuring it turned up something that had to be fixed before the numbers
could be believed: the trailing-dividend column came back **inert** on all four books.

**1 edited source file, 1 extended test file**, plus `README.md` and this memory bank. No new dependency, no
migration, no DTO change, no golden snapshot moved, no frontend file.

| Command / probe | Result |
| --- | --- |
| `dotnet build PseSignalDesk.slnx --nologo -v q` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `dotnet test tests/PseSignalDesk.Tests/PseSignalDesk.Tests.csproj --nologo -v q` | `Passed! - Failed: 0, Passed: 578, Skipped: 1, Total: 579` (9 s) — 577 → 578, **+1** |
| `POST /api/signals/train-all` on `:5299` (real DB, stopped after) | **200** in **39–41 s**, four report cards, every book at **14 weights** |
| same, after the guard | identical numbers — the guarded column already carried weight `0`, so the rule locks in the honest state instead of changing it |
| `GET /api/health/feeds` during the refit | `Ok 2026-11-27` — `PseEdgeHistory Ok 76/0/0`, `PseEdgeDividends Ok 50/14/0`, `YahooCharts Ok 5/76/0` |
| regression bite check | with the floor temporarily forced back to the old `< 2` rule, the new test **fails** (`Failed: 1, Passed: 0`), so it is a real guard rather than a restatement |
| live depth probe of the dividends table (`/tmp/probe_dividend_depth.py`) | JFC `Dec 16 2025 → Nov 23 2026`, TEL `Apr 16 → Aug 27 2026`, GLO `Dec 5 2025 → Nov 20 2026`, SM `May 2026`, BDO `Dec 29 2025 → Dec 4 2026`, MEG `Aug–Sep 2026` — **no ex-date older than December 2025** |
| `lsof -ti :5299` | empty — the operator's instance and DB were left alone |

**Before → after (stored `TrainedHorizonModels`, 2026-11-26 12-key fits → 2026-11-28 14-key fits)**

| Horizon | Brier (vs baseline) before → after | Log-loss before → after | Status before → after |
| --- | --- | --- | --- |
| DAY | `0.22911` (0.23113) → **`0.22346` (0.22984)** | `0.65180` → `0.63868` | `PRIOR_FALLBACK` → `PRIOR_FALLBACK` |
| WEEK | `0.24912` (0.24310) → **`0.23518` (0.23863)** | `0.69303` → `0.66301` | `PRIOR_FALLBACK` → `PRIOR_FALLBACK` |
| MONTH | `0.25016` (0.25838) → **`0.24155` (0.24254)** | `0.69435` → `0.67630` | `LEARNED` → **`PRIOR_FALLBACK`** |
| YEAR | `0.23733` (0.24295) → **`0.23138` (0.23569)** | `0.66832` → `0.65538` | `LEARNED` → `LEARNED` |

Every book improved its held-out Brier and log-loss with the two new columns. The stale pre-gate `MONTH` row
(`0.25016`, fitted 2026-11-26) is gone, and it was replaced by a **rejected** fit rather than a promoted one:
the funded-policy expectancy gate (`policyExpectancyR > 0`, the expectancy of the held-out trades the model
would actually have *funded*) fails on DAY/WEEK/MONTH, so `MONTH` rejoins `DAY`/`WEEK` as `PRIOR_FALLBACK` and
cannot price. Only `YEAR` remains `LEARNED` (raw held-out expectancy `−0.0271R`, but its funded subset is
positive).

**What changed**

1. **`MoneyManagerTrainingService.MinimumFeatureObservations = 25`** — `FitFeatureStats` now also returns the
   per-column observation count; a column under the floor keeps a neutral mean (`0`) and unit scale, its design
   column is zeroed in both slices, and its stored weight is written as `0`. So a factor the fit never faced
   cannot price a live pick, instead of a handful of rows being standardised into a distribution that does not
   exist. `Standardize(features, means, scales, usable)` carries the mask.
2. **`Fit_gives_no_weight_to_a_factor_the_training_slice_barely_observed`** (new). Four in-slice declarations
   of `±100` in a 200-trade tape produce weight `0` and stats `(0, 1)` for that column, while a fully reported
   column keeps its fitted mean — and the test fails under the old `< 2` rule.

**Decision — the ±12pp widening does not ship.** The one learned book (`YEAR`) still has negative raw held-out
expectancy, and three of four books cannot price at all; widening a tilt bound that only one book can use, on
this evidence, would be manufacturing confidence. `README.md`, `systemPatterns.md` and this file now say the
bound was re-tested and stays.

**Why the dividend column is inert (the finding).** The trailing yield is real at the metric level — a probe
counted **371 of 7,038** evaluated sessions with a non-null yield, first `ICT 2026-06-15 1.88%` — but the
exchange's dividends table only lists about **one year** of ex-dates (oldest seen `Dec 5 2025`), while the
trainer's 70% slice on a five-year tape ends `2025-03-03`. The train slice therefore observes the column
**zero** times, `dist_from_ema20_atr` observes it in every trade (mean `1.12–1.40` ATR, real scale), and only
the held-out slice ever sees a yield. The column starts pricing when the training slice itself reaches
December 2025; until then the dividend influence on live odds is the **structural** tilt in
`ProbabilisticEdgeService`, not a learned weight.

**Not run:** a `run-now` (needs `OLLAMA_API_KEY`), a full-market `FetchAsync` outside training (the refit did
exercise the dividend fan-out across all 61 catalog names), and the golden diff — the goldens are JSON replays
that never read `pse_signals.db`, so the refit cannot move them (all four still match).

## Latest verification (2026-11-28 — dividend truth (Pillar 1A) + entry geometry and 14 features (Pillar 2A))

Triggered by the four-pillar plan ("shift the desk from capital preservation to long-horizon PSE wealth
compounding"). This pass ships the two slices that were independent of the blocked decisions: **the
dividend feed the desk never had** and **the two PSE-native features plus the entry-geometry sleeve**.
Split adjustment, the ±12pp tilt widening, Pillar 3 (uncapped runners / total-return ledger) and the
retrain comparison are **not** in this pass (see *Remaining*).

**1 new source file, 1 new test file, 3 edited test files, 9 edited source files**, plus `README.md`,
`appsettings.json` and this memory bank. No new dependency, no EF migration, no DTO shape change, no
golden snapshot moved (the feature vector grew 12 → 14, and every golden still matches).

| Command | Result |
| --- | --- |
| `cd backend && dotnet build PseSignalDesk.slnx --nologo -v q` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `dotnet test tests/PseSignalDesk.Tests/PseSignalDesk.Tests.csproj --nologo -v q` | `Passed! - Failed: 0, Passed: 577, Skipped: 1, Total: 578` (8 s) — 561 → 577, **+16** (`PseEdgeDividendsTests` 9 new, `LearnedEdgeModelTests` +3, `QuantitativeFilterServiceTests` +4), all Golden tests green |
| `cd frontend && npx tsc --noEmit && npm test` | `tsc` clean, `ℹ tests 90 · ℹ pass 90 · ℹ fail 0` — untouched, no frontend file changed |
| live instance on `:5299` (`--no-launch-profile`, **copy** of `pse_signals.db` at `/tmp/pc-live.db`, stopped after) | `GET /api/research/{JFC,GLO,SCC,MAC,TEL}` → **200 ×5**; `metrics.trailingDividendPerShare/YieldPct/lastExDividendDate` = **JFC 5.55 / 3.78% / 2026-11-23**, **GLO 100.00 / 7.78% / 2026-11-20**, **TEL 92.00 / 9.78% / 2026-08-27**, **MAC 0.11 / 3.37% / 2026-09-09**, **SCC `null`** |
| same instance, `GET /api/health/feeds` | **7 feeds in enum order**, `PseEdgeDividends Ok — successes 4, skips 1, failures 0`, `lastDetail: "TEL: 2 cash ex-date(s) from its own Edge page."` |
| live Edge cross-check (`/tmp/probe*.py`, outside the repo) | JFC COMMON rows `2.11 (Nov 23 2026) + 1.33 (May 04 2026) + 2.11 (Nov 27 2025)` = **5.55** ✓; GLO `4 × Php25` = **100** with the `GLOBA`/`GLOBB` coupon sentences excluded ✓; TEL `2 × P46.00` = **92** ✓; SCC `no data.` ✓; **every row across 12 checked names is `Type of Dividend = Cash`** — MAC's 21% stock dividend is not published on this table at all |
| `lsof -ti :5299` | empty — the verification instance was stopped; the operator's `:5236` instance and DB were not touched |

**What it built**

1. **`PseEdgeDividendSource`** (Infrastructure, `internal`) — the route, filters and parser described in
   `techContext.md` (*PSE Edge dividends*): `POST dividends_and_rights_list.ax?DividendsOrRights=Dividends`
   with `cmpy_id`; `COMMON` + `Cash` only; defensive peso parser (`Php2.11` / `Php 0.11` / `P0.133/Share` /
   `Php0.11733697` / bare `0.63`, rejecting `N/A`, `%` coupons and prose); `Nov 23, 2026` / `May 04, 2026` /
   `Jul 2, 2026` ex-dates; one circular = one declaration; same-ex-date declarations summed; future ex-dates
   dropped; `no data.` = skip. Cached `PseEdgeDividendsCacheMinutes` (360) under `edge-dividends:{cmpy_id}`.
2. **`PseMarketDataProvider.WithEdgeDividendsAsync`** — called after `WithEdgeHistoryAsync` in the single-stock
   and daily-batch paths; merges only when the chart carries **no** dividends, so a live Yahoo answer always
   wins. Failure is soft and ledgered under the new `FeedSource.PseEdgeDividends`; the read rides with
   `EnablePseEdgeHistory` (Edge off = zero Edge traffic, preserving `EnablePseEdgeHistory_false_keeps_the_strict_yahoo_only_contract`)
   and `EnablePseEdgeDividends` is the narrower rollback.
3. **`QuantitativeFilterService.ScoreEntryGeometrySleeve`** — `(Close − Ema20) / Atr14`: `≥ 2.5` ATRs costs 6
   points on DAY/WEEK/MONTH (YEAR exempt), `−0.5 … 1.0` ATRs above a rising `Sma200` earns 5 on
   WEEK/MONTH/YEAR (DAY exempt). Reads persisted columns only — no fetch, no migration.
4. **`TrainedModelFeatures` 12 → 14** — `dist_from_ema20_atr` and `trailing_dividend_yield_pct` appended;
   `FromMetric` computes both (null when `Atr14`/`Ema20` is zero, null when the yield is unreported). The
   trainer, the walk-forward fit and the live residual tilt pick them up unchanged; a 12-key stored fit still
   prices identically because `ResidualLogOdds` resolves weights by key.

**Superseded by the refit above.** `POST /api/signals/train-all` has since run (that section carries the
before/after numbers and the observable-coverage floor it exposed). Still not run: any `run-now` (needs
`OLLAMA_API_KEY`).



## Latest verification (2026-11-28 — an empty Ollama answer no longer fails the run)

Reported as `Signal generation failed — Ollama Cloud returned an empty assistant message` with
`message.content: ""` and a `message.thinking` trace cut off mid-sentence. `num_predict` caps the
reasoning trace **and** the answer together, and `deepseek-v4.1-flash` thinks by default when
`think` is omitted, so a horizon's whole budget went into the trace. `OllamaSignalEngine` read only
`content`, ignored `done_reason`, and threw `SignalGenerationException` (`502`) — identically for
every horizon.

Backend only: `Infrastructure/AI/OllamaSignalEngine.cs`, `Configuration/OllamaCloudOptions.cs`
(doc comments), **3 new tests** in `Infrastructure/OllamaSignalEngineTests.cs`, `README.md` and this
memory bank. No DTO, schema, fee, indicator, golden snapshot or dependency change.

| Command | Result |
| --- | --- |
| `cd backend && NUGET_PACKAGES=$PWD/.nuget/packages dotnet build PseSignalDesk.slnx --nologo -v q` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `dotnet test … --filter 'FullyQualifiedName~OllamaSignalEngineTests'` | `Passed! - Failed: 0, Passed: 11` — 8 → 11, **+3** |
| `cd backend && dotnet test PseSignalDesk.slnx --no-build --nologo -v q` | `Passed! - Failed: 0, Passed: 561, Skipped: 1, Total: 562` (8 s) — 558 → 561, all Golden tests green |

**What changed**

- **The envelope explains the empty answer.** `OllamaChatEnvelope.DoneReason` (`stop`, `length`, …)
  and `OllamaChatMessage.Thinking` are deserialized, so `content: ""` is diagnosable.
- **One recovery call, then a latch.** On an empty `content` the engine logs the stop reason,
  completion tokens, reasoning length and body (the upstream body is no longer echoed in the `502`
  detail), retries **once** with `think: false`, and sets `_reasoningOverrunModel` so every later
  call on that engine instance sends `think: false` from the start — a corrective retry or an
  evaluation loop does not repeat the overrun. The typed client is resolved per run, so the latch is
  per run, not per process.
- **Provenance and the error stay honest.** The recovery is added to `ModelRetryCount` (on top of a
  corrective parse retry, if any). A second empty answer throws a `SignalGenerationException` naming
  `done_reason`, the token count and the two settings that prevent it; when thinking was already off,
  there is no retry because the identical request would only cost another call.
- **Docs.** `README.md` documents the `ReasoningEffort`/`num_predict` interaction and the recovery;
  `systemPatterns.md` and `techContext.md` carry the rule and the live observation.

**Not run:** a live `run-now` (still needs `OLLAMA_API_KEY`, unset in this shell), so the recovery is
proven against a stub response that reproduces the exact live envelope, not against the provider.


## Latest verification (2026-11-26 — LLM measurement + structured-output pass)

Triggered by "make the signal LLM more intelligent". The model's rank order is the product, yet its skill
was unmeasured and the request was a plain `format: "json"` chat with a hardcoded temperature, no seed and
no context window. Two slices landed: **A (measure)** and **B.1–B.3 (contract + controls)**. No new
dependency, no new layer, and every server-owned invariant is intact.

| Command | Result |
| --- | --- |
| `cd backend && dotnet build PseSignalDesk.slnx --nologo -v q` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo -v q` | `Passed! - Failed: 0, Passed: 548, Skipped: 1, Total: 549` (8 s) — 538 → 548, **+10** (`OllamaSignalEngineTests` 4 → 8, `OllamaPromptBuilderTests` 16 → 18, `SignalJsonParserTests` 9 → 10, `SignalOutcomeServiceTests` 19 → 22) |
| `dotnet ef migrations add AddSignalRankingProvenance --project src/PseSignalDesk.Infrastructure --startup-project src/PseSignalDesk.WebApi` | `20261126124346_AddSignalRankingProvenance` — 12 `SignalRuns` columns, 2 `SignalItems` columns, all defaulted |
| `cd frontend && npx tsc --noEmit` | clean (exit 0) |
| `cd frontend && npm test` | `ℹ tests 87 · ℹ pass 87 · ℹ fail 0` — unchanged |

**What it built:** `OllamaSignalResult` + `OllamaGenerationMetadata` on the engine seam →
`SignalPipelineService.ApplyModelProvenance` → 12 stored provenance columns (`EngineName`, `ModelName`,
`PromptHash`, `ModelTemperature`, `ModelSeed`, `ModelRetryCount`, `ModelLatencyMs`, `PromptTokens`,
`CompletionTokens`, `PromptCharacters`, `SchemaConstrained`, `FastExtractionApplied`) and
`SignalRunDto.ModelProvenance`; `SignalItem.QuantPreScore`/`QuantRank` (the ordinal in the candidate table
the prompt prints) → `SignalItemDto`; `RankingQualityDto` on the scorecard (mean Spearman rho between the
model order and the quant order re-ranked within the picks, plus each side's top-three win rate and mean R);
`format` now carries a JSON schema (`OllamaPromptBuilder.ResponseSchemaJson`, `drop_category` as `enum`);
`OllamaCloudOptions.Temperature/Seed/NumCtx/NumPredict/TopP/ReasoningEffort/UseStructuredOutput` with only
configured knobs serialised; and the model-facing `rank`/`drift_status`/`previous_rank` fields deleted from
the contract, the parser validation and the correction prompt. A `400` on schema-constrained output retries
once in plain JSON mode and latches the schema off for the process.

**Not run:** any live `run-now` (`OLLAMA_API_KEY` unset), so schema/seed/num_ctx/think support on Ollama
Cloud is unverified; and the prompt archive + `eval-prompt-replay` endpoint were deliberately deferred.

## Latest verification (2026-11-26 — `More ▾` stacking fix)

Reported as "it is hiding under". The cause was the shell's layering, not the menu's positioning:
`.panel` (`index.css`) applies `backdrop-blur`, so `<header>` is itself a stacking context; the menu's
`absolute right-0 z-40` therefore ranked only *inside* it, and the header — `position: static;
z-index: auto` — painted before the `.panel` cards beneath it (`HowToReadStrip`, `WelcomeSetupBanner`,
`#market-call`, `AdviceCardList`), which covered the open menu. Fixed in
`components/TerminalHeader.tsx` only: `<header>` is `panel relative z-30` (above in-flow panels, below
the `z-50` portals) and `MoreMenu` gained one `document` listener pair (outside `pointerdown` in the
capture phase, and `Escape` with focus returned to the summary). **No new dependency, no API or data
change, no new component.**

| Command / probe | Result |
| --- | --- |
| `cd frontend && npm test` | `ℹ tests 87 · ℹ pass 87 · ℹ fail 0` (≈0.36 s, exit 0) |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 135 modules transformed`, `✓ built in 239ms`, exit 0 (`index-*.js` 93.14 kB / 26.24 kB gzip, CSS 61.85 kB / 11.55 kB gzip) |
| built-bundle audit | `grep -c "panel relative z-30" dist/assets/index-*.js` → `1` |
| real built app — `dist/` on `127.0.0.1:5399`, legal flag + theme seeded, 1280×940 iframe, headless Chrome `elementsFromPoint` at `header.bottom+40` | natural state `menuOnTop=true`; with a `.panel` card inserted as `main`'s first child `CARD+FIX => P.type-eyebrow > DIV.absolute z-40 > SECTION.panel, menuOnTop=true`; forcing the pre-fix `header{position:static;z-index:auto}` back gives `CARD+BEFORE => SECTION.panel > menu, menuOnTop=false` — the reported defect, reproduced and then removed |
| same page — dismissal | `pressInsideStaysOpen=true · pressOutsideClosed=true · escapeClosed=true · focusBackOnSummary=true · reopens=true` |

Not run: `dotnet test` (no backend file changed) and a Safari/Firefox pass. No unit test was added —
`npm test` is DOM-free `node:test` over `lib/`, so the layering contract is recorded in
`systemPatterns.md` (*Conventions*) and pinned by the built-app probe above instead.

## Latest verification (2026-11-26 — frontend wayfinding pass)

Frontend only: **6 new files** (`lib/shortcuts.ts`, `lib/howToRead.ts`,
`components/KeyboardShortcutsDialog.tsx`, `components/HowToReadStrip.tsx`,
`lib/__tests__/shortcuts.test.ts`, `lib/__tests__/howToRead.test.ts`), **13 edited** (`App.tsx`,
`index.css`, `components/{TerminalHeader,AdviceCardList,RegimeStrip,MarketDirectionHero,BeginnerGuideDialog,PortfolioDialog}.tsx`,
`components/ui/{Dialog,Tabs}.tsx`, `lib/{plainAdvice,preloaders,horizons}.ts`, `lib/__tests__/plainAdvice.test.ts`),
plus `README.md` and the memory bank. **No backend file, no API contract, no new dependency, no new
architectural layer**, and no server-owned number, verdict or label moved.

| Command | Result |
| --- | --- |
| `cd frontend && npm test` | `ℹ tests 87 · ℹ pass 87 · ℹ fail 0` (≈0.30 s, exit 0) — 71 → 87, **+16** (9 shortcuts, 5 how-to-read, 2 `describeNextStep`) |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 135 modules transformed`, `✓ built in 232ms`, exit 0 (`index-*.js` 92.5 kB / 26.0 kB gzip, CSS 61.8 kB / 11.6 kB gzip) |
| build output audit | `KeyboardShortcutsDialog-*.js` **1.65 kB / 0.76 kB gzip** — the new sheet is its own chunk, lazily imported and warmed by `preloadKeyboardShortcutsDialog()` |
| built-CSS audit | `.kbd{…min-width:1.5rem;font-family:var(--font-mono);font-size:var(--text-2xs)…}` emitted once in `index.css`'s component layer; every `aria-keyshortcuts` value comes from `keysForAction()` |

Not run: a real-browser capture (headless Chrome still hangs on the seeded `dist/` page here — see
`techContext.md`) and `dotnet test` (no backend file changed), so the shortcut behaviour is pinned by
the pure resolver's `node:test` cases rather than by pressing keys in a browser.

**What changed**

- **`lib/shortcuts.ts` is the single map.** `SHORTCUT_GROUPS` (Move / Act / Change what you see / Help)
  feeds the shortcut sheet, the guide's one-line summary and every control's `aria-keyshortcuts`
  (`keysForAction('run')` → `['R']`), so a key cannot be bound but undocumented. `resolveShortcut` is
  pure: modifiers → `null`, a typing target → `null`, a sheet open → only `?`, non-printing keys →
  `null`. `isTypingTarget` reads `tagName`/`isContentEditable` structurally so the whole mapping is
  testable without a DOM. `Esc` is documented **without** an action because Radix owns it.
- **The keys.** `1`–`4` horizons, `R` run, `K` research, `T` trades, `D` scorecard, `S`/`P` view mode,
  `G` guide, `?` the sheet (the retired `L` theme key is gone) — wired once in `App.tsx` behind a computed `anyDialogOpen`
  (every sheet **plus** the legal gate), each branch calling the same setter its visible button calls.
- **Onboarding in place.** `HowToReadStrip` sits above the Simple list with three steps whose buttons
  *are* the actions; `psedesk.howToReadDismissed` remembers the dismissal through the `legalConsent`
  storage contract (silent on blocked quota / Safari private mode), and the footer's "How to read this
  screen" clears it and scrolls back to the strip.
- **Honest copy.** A stored session is titled `Trade signals · Wed, Nov 25` instead of "Today's"; `DAY`'s
  eyebrow lost its "Today's"; `Record` → **Practise** in the guide, the blotter button and the blotter's
  `take` tab in Simple mode; rows end in `View plan ▸` at every width with an `sr-only` "Opens the full
  plan in a detail sheet"; and `describeNextStep()` prints one sentence naming the next control — it says
  "nothing cleared the screen today", never "buy something".
- **Wayfinding chrome.** A skip link (`sr-only` until focused) lands on `<main id="main-content">`, the
  market call is focusable at `#market-call` for step 1, `#how-to-read` is the strip's anchor, and the
  footer now carries `How it works G` · `Keyboard shortcuts ?` · `How to read this screen`.


## Verification (2026-11-26 — Vite dev server port recovery)

Tooling only. `vite.config.ts` pins `strictPort: true`, so a leftover dev server makes `npm run dev` die with
`Error: Port 5173 is already in use` instead of moving to 5174. An orphaned `npm run dev` — PPID 1, 45 minutes
old, still answering `200` — held `[::1]:5173`. Freed, and made repeatable:

| Command | Result |
| --- | --- |
| `lsof -nP -iTCP:5173 -sTCP:LISTEN` + `ps -o pid,ppid,lstart,command -p <pid>` | `node 85742` on `[::1]:5173`, its parent `npm run dev` 85727 sitting at **PPID 1** (orphaned) |
| `kill -TERM 85742 85727` | both gone; a real `bind()` on `127.0.0.1:5173` **and** `[::1]:5173` → OK; `curl` → `000` |
| `frontend: free port 5173` — occupied / already free / SIGTERM-ignoring | `freeing :5173 — SIGTERM to 95119` → `:5173 is free now` · `:5173 is already free` · `after 6s — SIGKILL` → `:5173 is free now`; exit 0 in all three |
| `cd frontend && npm run dev` afterwards | `VITE v8.3.8  ready in 274 ms`, `Local: http://localhost:5173/`, `GET /` → **200** (server then stopped) |

New: the `frontend: free port 5173` task and a `Frontend: Vite dev server (frees :5173 first)` `pwa-node` launch
config (`preLaunchTask` + `serverReadyAction` → debuggable Chrome). No backend or frontend source touched, so the
test counts are unchanged (496 + 1 skipped / 71).

## Latest verification (2026-11-26 — per-company disclosures, data-truth slice 2)

Backend only. **1 new source file** (`Infrastructure/MarketData/PseEdgeDisclosureSource.cs`), **7 edited**
(`IMarketDataProvider` — one *defaulted* interface method, so no existing fake broke; `QuantitativeFilterService`
(`SelectDisclosureFanout`); `SignalPipelineService` (`EnrichCompanyDisclosuresAsync`, before
`MergeRollingDisclosuresAsync`); `MarketDataOptions` (`DisclosureCompanyFanoutLimit = 25`); `PseEdgeHistorySource`
(its `ReadCompanyId` now delegates to the shared `EdgeSymbolSearch`); `PseMarketDataProvider` (the fan-out plus
both Edge date formats and the identifier cells); `appsettings.json`), **1 new test file + 3 extended**. No
dependency, no DTO, no fee and no golden snapshot touched.

| Command | Result |
| --- | --- |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo -v q` | `Passed! - Failed: 0, Passed: 496, Skipped: 1, Total: 497` (9 s) — 485 → 497, **+12** |
| `dotnet test --list-tests` | `PseEdgeCompanyDisclosuresTests` 8 (new), `QuantitativeFilterServiceTests` 38 → 40, `SignalPipelineServiceTests` 12 → 13, `PseMarketDataProviderTests` 33 → 34 |
| live harness (`/tmp/livecheck`, real exchange, outside the repo) | JFC/SM/BDO/TEL resolved to an id; `ZZZZ` has no page → **skip, not failure**; **JFC 47 / BDO 41 / TEL 40 / SM 22 filings** with real dates (`2026-11-25 10:16 Change in Shareholdings of Directors and Principal Officers`). Ledger line: `Ok — 4 of 5 screened name(s) filed through their own Edge page` |
| same harness, full market-wide tape (`FetchAsync`) | `session 2026-11-25, 60 names, **3** with attributable filings` (BDO, SM, BPI) — the fallback's true ceiling |
| live instance on `:5299` (real `pse_signals.db`, stopped after) | `GET /api/research/SM` → **200** (2 588 B) with `disclosures: []` — correct point-in-time: the only SM row on that page is dated `2026-11-26`, *after* the stored session (`2026-11-25`). `GET /api/health/feeds` → **200**, six feeds, `storedSessionCount: 1` |
| `lsof -ti :5299` | empty — instance stopped, the operator's `:5236` process untouched |

**The route was a guess and the guess was wrong.** The plan specified
`companyPage/companyDisclosures.do?cmpy_id=<id>` with an *empty* template as the safe default, so the fan-out
would have shipped inert. Probing first showed that route answers **HTTP 404**. The working call is
`GET companyDisclosures/search.ax?keyword={cmpy_id}` — `keyword` is the hidden field the page's own search form
posts — and it returns the company's newest-first 50-row table (`Total 424` for JFC), subject in the first cell,
`Nov 26, 2026 11:53 AM` in the second. Because the route is confirmed, the fan-out ships **on**
(`DisclosureCompanyFanoutLimit = 25`); setting `0` is the documented rollback (zero per-company requests).

**Why this was the whole pillar.** Attribution used to be a headline-to-company-name match over a market-wide
table that names the issuer only sometimes: the live run above attributed **3 of 60** names, so a rights offering
titled just "Rights Offering" reached no ticker and `SRO_DILUTION` could never fire. Keying the fetch on the
exchange's own `cmpy_id` makes attribution correct by construction — no name matching anywhere — and the
fan-out returns 22–47 filings per screened name. One page per company per run is enough because the pipeline
keeps a rolling 120-day merge of `RecentDisclosuresJson`.

**A deliberate, visible behaviour change.** A screened name that only its own company page reveals as
rights-offering / tender-offer / halted is now **dropped before the model sees it**
(`RunAsync_disqualifies_a_name_whose_rights_offering_only_the_company_page_names`). Failures stay soft: a
company the search does not know is a skip, a transport/JSON failure keeps the market-wide attribution, and the
ledger receives **one aggregated observation** per fan-out instead of 25.

**Two parser bugs surfaced by the same probe**, fixed in the market-wide fallback: the disclosure table prints
`Nov 26, 2026 05:20 PM`, which the numeric-only date regex missed — so the *timestamp* was kept as a subject and
every row was back-dated to the session — and the following PSE form/report numbers (`13-1`, `C08413-2026`)
became subjects too, turning one filing into three. `AnnounceDateRegex` + `BuildDate` read both formats;
`FilingIdentifierRegex` drops the identifier cells. Pinned by
`FetchAsync_reads_the_live_disclosure_table_date_and_ignores_its_identifier_columns`, which replays the captured
markup and asserts one filing dated `2026-11-21` whose headline carries no `10:05`, `LD-3` or `LN00207`.

**Not verified:** a full `run-now` (needs `OLLAMA_API_KEY`, and it would overwrite the stored WEEK run), so the
ledger has not been seen carrying a real fan-out line inside a production run — only from the harness.

## Latest verification (2026-11-26 — feed health ledger, data-truth slice 1)

Backend only. **4 new source files** (`Application/Models/FeedHealthModels.cs`,
`Application/Interfaces/IFeedHealthRegistry.cs`, `Infrastructure/Diagnostics/FeedHealthRegistry.cs`,
`WebApi/Controllers/FeedHealthController.cs`), **4 edited** (`PseMarketDataProvider`, `PseEdgeHistorySource`,
`OllamaEmbeddingClient` — each only gaining an optional registry parameter and the recordings — and
`Program.cs` for the singleton), **2 new test files + 1 extended**. No dependency, no DTO or status code
removed, no indicator/plan/fee/prompt/golden touched.

| Command | Result |
| --- | --- |
| `cd backend && dotnet build PseSignalDesk.slnx -c Debug --nologo -v q` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo -v q` | `Passed! - Failed: 0, Passed: 484, Skipped: 1, Total: 485` (8 s) — 464 → 484, +20, **no existing test edited** |
| live instance on `:5299` (`--no-launch-profile`, real `pse_signals.db`, stopped after) | `GET /api/health/feeds` → **200**: `overallStatus: Unknown`, `storedFactsAvailable: true`, `latestStoredSessionDate: 2026-11-25`, `storedSessionCount: 1`, `quotationReportTemplates: 0`, `embeddingsConfigured: false`, six feeds in enum order |
| `lsof -ti :5299` | empty — instance stopped, the operator's `:5236` process untouched |

Not run: a live `run-now` (needs `OLLAMA_API_KEY` and would overwrite the stored WEEK run), so the ledger has
not yet been observed carrying real PSE Edge counts. The disclosure degradation is pinned by a stubbed test
that replays the exact `200`/"no records found" page the live site serves.

**Why it exists.** `announcements/search.ax` answers `200` with a ~2.4 KB "no records found" page, so
`FetchDisclosuresAsync` returned an empty map, logged nothing, and the run looked healthy while the trap
pillar (`SRO_DILUTION`, `TENDER_OFFER_PIN`, `TRADING_HALT_RISK`) was inert. A transport failure raised; a
silent emptiness did not. This slice makes that state a reported fact instead of a missing log line.

**What it built** — a thread-safe, in-memory, singleton ledger with four recording verbs (`Success`,
`Degraded`, `Failure`, `Skipped`), run-scoped counters (`BeginRun()` at the top of `FetchAsync`) and
process-lifetime timestamps; status **derived from counters** rather than from the last write, because 58
names finish concurrently (`failures && !successes` → `Failed`, any failure/degraded → `Degraded`,
`successes` → `Ok`, only skips → `Degraded`, nothing → `Unknown`); recordings placed at the parse seam so a
cache hit still counts; hooks in Edge history, disclosures (one terminal verdict per scrape), Yahoo charts,
macro dials, the DQR and the embeddings client; and `GET /api/health/feeds` reporting the six feeds,
`overallStatus` over the **load-bearing three only**, the stored-session facts and the configuration that
explains an `Unknown` — `NoStore`, no credential reflected, and an unreadable store answering
`storedFactsAvailable: false` instead of `500` (with a test that serialises the report and asserts the key
string never appears).

**Next** — slice 2 shipped (per-company PSE Edge disclosures, section above), and the measurement half of slice 4
now ships too (`20261126124346_AddSignalRankingProvenance`, run provenance, model-vs-quant `rankingQuality`).
Remaining: slice 3 (surface "trap flags are unenforced this session" through `SignalDtos.Warnings`) and the rest
of slice 4 (opt-in prompt archive + `eval-prompt-replay`). Details in `activeContext.md`.


## Latest verification (2026-11-26 — hand cursor on every control)

Frontend only: `src/index.css` plus this memory bank. **No backend file, no API contract, no new dependency, no
new architectural layer**, and no server-owned number, label or verdict moved.

| Command | Result |
| --- | --- |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 240ms`, exit 0 — `dist/assets/index-*.css` `59,339` bytes |
| `cd frontend && npm test` | `ℹ tests 71 · ℹ pass 71 · ℹ fail 0` (503 ms, exit 0) |
| built CSS audit | `button:not(:disabled),[role=button]:not([aria-disabled=true]),[role=tab]:not(…),[role=option]:not(…),[role=menuitem]:not(…),a[href],summary{cursor:pointer}` emitted once inside `@layer base` (layer starts at offset 3,708; `@layer utilities` at 10,009, so utilities win) |
| layer probe — headless Chrome `--dump-dom` over the built stylesheet | `button=pointer`, `button[disabled]=default`, utilities `cursor: default` opt-out → `default`, utilities `cursor: not-allowed` → `not-allowed`, `summary=pointer`, `[role=tab]=pointer`, `[role=tab][aria-disabled=true]=auto` |
| real built app — `dist/` copy served on `127.0.0.1:5311` with the legal gate + welcome seeded, 1280×940 | **19** rendered controls: `Open desk controls`, `Run Latest Screen`, `My Trades`, `More▾`, `How it works`, `Check a Stock`, `Past Results`, the four horizon tabs, `☀Light`, `☾Dark`, `Simple`, `Pro`, `Technical details`, `Review the notice` → all `cursor=pointer`; the **disabled** trading-day picker → `cursor=not-allowed` |

Not run: `dotnet test` (no backend file changed) and a VoiceOver/NVDA pass. The probe page and the served
`dist/` copy were throwaway files under `/tmp`; the server on `:5311` was stopped afterwards.

**What changed**

- **One base rule, not 100+ classes.** Tailwind v4's preflight no longer sets `cursor: pointer` on buttons (v3
  did), so every control showed an arrow. `index.css` now sets the hand for `button:not(:disabled)`,
  `[role="button"|"tab"|"option"|"menuitem"]:not([aria-disabled="true"])`, `a[href]` and `summary`, beside the
  existing `touch-action` block.
- **Dead controls keep the arrow.** `:not(:disabled)` / `:not([aria-disabled="true"])` exclude them, and their
  own `disabled:cursor-not-allowed` still applies inside the utilities layer.
- **Rows and cards were already right.** `SignalTable`'s clickable `<tr>` and `ProSignalCard`'s `<li>` carry
  `cursor-pointer` themselves; a tooltip-only `<span tabIndex={0}>` is deliberately left at `auto` because it
  explains a figure instead of acting on it.

## Latest verification (2026-11-26 — clicking a row opens the modal)

Frontend only: `AdviceCardList.tsx`, `TickerDetailDialog.tsx`, `SignalTable.tsx`, `App.tsx`, plus `README.md`
and the memory bank. **No backend file, no API contract, no new dependency, no new architectural layer**,
and no server-owned number, label or verdict moved.

| Command | Result |
| --- | --- |
| `cd frontend && ./node_modules/.bin/tsc --noEmit` | clean, exit 0 |
| `cd frontend && npm test` | `ℹ tests 71 · ℹ pass 71 · ℹ fail 0` (219 ms, exit 0) |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 249ms`, exit 0; `TickerDetailDialog` still ships as its own 19.92 kB chunk |
| `grep -rn 'aria-haspopup' src` | one site — the Simple row button (`AdviceCardList.tsx:385`); `grep -c aria-haspopup dist/assets/index-*.js` → 1 |
| `grep -rn 'onTakeTrade' src` | `AdviceCardList` no longer takes it; `SignalTable`, `TickerDetailDialog`, `ResearchDialog` still do |
| headless Chrome over CDP against the running dev server (`localhost:5173`) + the running API (`:5236`, stored run 17 — WEEK, 10 items) | before the click **0** `[role="dialog"]`; **3** rows carry `aria-haspopup="dialog"`; clicking row 1 (Philippine National Bank) opened a dialog titled **“Philippine National Bank”** whose text carries the four-step plan, `Ticket: 50 shares (5 board lots of 10)`, `Chance it reaches the target 42%`, `Show the math behind this pick` and `Sizing & odds` (2,162 characters); screenshot `/tmp/psedesk-row-modal.png` |
| same session — close + reopen | the sheet's `Close` → **0** dialogs and the list intact; the next row opened immediately (“Aboitiz Equity”); a synthetic `keydown: Escape` (Radix `DismissableLayer`) → **0** dialogs |
| Pro at 500×757 (`psedesk.viewMode=pro`) | **10** phone cards; clicking a card opened the same ticker sheet; the card's `Take` opened **only** the portfolio blotter, so the stop-propagation keeps the two actions apart |
| same session — the drawer contents (re-run after the `MathRows` change) | *Show the math behind this pick* opened (`aria-expanded="true"`) showing the **“The pick”** and **“The ticket”** columns including `Quarter-Kelly` and `Risk governor`, with **no** `RSI14` / `Raw indicators` / `Volume vs 20D` / `Filings on file` / `Why it moved`; the deep drawer still holds `RSI 14`, `Weinstein stage`, `Rank trajectory` and `Recent disclosures`, so the indicators, history and filings are shown once each; screenshot `/tmp/psedesk-math-drawer.png` (130,713 bytes) |

Not run: `dotnet test` (no backend file changed) and a VoiceOver/NVDA pass. The Escape check is a synthetic
`KeyboardEvent` on the dialog because Chrome's CDP `Input.dispatchKeyEvent` does not reach Radix's document
listener in this headless setup — the same keydown a reader presses is what was exercised.

**What changed**

- **A Simple row is a button that opens the modal.** `SignalRow` is one `<button aria-haspopup="dialog">`
  calling `onSelect(ticker)`; the inline accordion, its `openTicker` state, `aria-expanded`/`aria-controls`,
  `useId`, the row-level `onTakeTrade` prop and the panel's own `Practise This Trade` / `Full Details`
  buttons are gone. The list header now reads “tap a row to open its details”.
- **The modal absorbed the panel, nothing was dropped.** `TickerDetailDialog`'s Simple branch renders
  `WavePlanSteps` (four-step roadmap; a payload without `wavePlan` still falls back to `PlanSteps`), the
  hold line, the `OrderBox`, the full-width win-chance `Meter` (now exported), the “Desk confidence
  N / 100 · …” sentence and a *Show the math behind this pick* drawer around `MathRows` (the pick's
  scores and the ticket's sizing maths), ahead of its existing *Sizing & odds* drawer, thesis, pre-mortem,
  the full indicator table (rank trajectory, disclosures) and the citations. `MathRows` replaces the old
  `TechnicalRows`, which also re-printed the raw indicators, the deviation reason and the filings the
  sheet already showed — one dialog, one copy of each figure.
- **Pro phone cards are clickable.** `ProSignalCard` opens the same modal from anywhere on the card; `Take`
  and the trap-flag badge call `stopPropagation` so they keep their own behaviour. The desktop `<tr>` was
  already clickable and is unchanged.
- **One detail sheet, not two.** The row and the Pro table now converge on `TickerDetailDialog` — one lazy
  chunk, one payload, no second endpoint.
- **Copy follows the behaviour.** The list header reads “tap a row to open its details”, the header's
  Simple/Pro hint now says the same (“tap a row to open its detail sheet”, was “for the why”), and the row
  keeps its `▸ Why?` affordance because the sheet is the why.

## Earlier verification (2026-11-26 — typography, colour and whitespace)

Frontend only: `src/index.css` plus every `.tsx` under `src/` (class lists; no logic, no props, no copy
meaning changed). **No backend file, no API contract, no new dependency, no new architectural layer**, and no
server-owned number, label or verdict moved.

| Command | Result |
| --- | --- |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 131 modules transformed`, `✓ built in 264ms`, exit 0, `dist/assets/index-*.css` 59.30 kB (11.0 kB gzip) |
| `cd frontend && npm test` | `ℹ tests 71 · ℹ pass 71 · ℹ fail 0` (411 ms, exit 0) |
| built-CSS audit | `.type-eyebrow` / `.type-badge` / `.type-caption` / `.type-body` / `.type-lead` / `.type-title` / `.type-figure` / `.measure` / `.measure-tight` / `.measure-wide` all emitted with their `62ch` / `46ch` / `78ch` caps; `--text-2xs:.6875rem`, `--tracking-label:.08em` present; `[data-view-mode=simple] .type-badge{letter-spacing:0;font-size:.75rem}` present; `text-slate-*` utility count **0** |
| `grep -rn -E 'text-\[(8|9|10|11|12)px\]\|text-slate-\|text-white' src` | 3 hits, all comments/`@apply` inside `index.css` — **0** in `.tsx` |
| `grep -rn 'uppercase' src` | only `.type-eyebrow` call sites plus the `text-transform` in its own rule; the surviving `uppercase` in `.tsx` is a code comment |
| `grep -rln 'type-badge' src` | 15 files: `index.css`, `VerdictBadge`, `DriftBadge`, `RegimeStrip`, `SignalTable`, `DropPanel`, `TerminalHeader`, `AdviceCardList`, `MarketDirectionHero`, `PortfolioDialog`, `TickerDetailDialog`, `ResearchDialog`, `ModelTrainerPanel`, `KnowledgeBaseDialog`, `WelcomeSetupBanner` |

Not run: a real-browser capture (headless Chrome hangs on the seeded app in this environment) and `dotnet test`
(no backend file changed).

**What changed**

- **A five-step ramp with an 11px floor** (`--text-2xs: 0.6875rem`) and role classes: `.type-eyebrow`,
  `.type-badge` (new), `.type-caption`, `.type-body` (13px/1.65, `text-wrap: pretty`), `.type-lead`,
  `.type-title`, `.type-figure`. Colour stays composable at the call site.
- **Measure in `ch`, not `rem`**: `.measure` 62ch / `.measure-tight` 46ch / `.measure-wide` 78ch, applied to
  every prose paragraph (thesis, pre-mortem, order guidance, warnings, empty states, dialog copy). The
  `max-w-3xl` cap it replaced let an 11px paragraph run ~130 characters.
- **A measured colour ramp.** `text-slate-*` → `text-fg-muted/subtle/faint`, `text-white` → `text-fg`; the light
  theme's `fg` ramp is re-measured rather than inverted, and light-theme `mint-400` moved from 4.02:1 to
  4.95:1 (`#0b8a5f` → `#087a53`) — the only accent that failed AA.
- **One whitespace rhythm**: inner cards `px-3.5 py-3`, panels `p-4 sm:p-5`, list rows `px-4 py-3.5`, warning
  stacks `space-y-1`, step grids `gap-2.5`, sections `gap-4`/`gap-5`.
- **Sentence-case controls.** `Button`, `TabsTrigger`, the segmented switches, `More`'s summary and menu rows
  dropped `uppercase tracking-label`; `.ui-button`/`.ui-tab` still lift them to 13px in Simple mode. Checked
  the flip side of that change too: no call site relied on CSS to capitalise its label — every `Button` /
  `TabsTrigger` / menu string in `src/` is already typed in sentence case (`Run`, `Check a Stock`,
  `Show the math …`), and no label starts lowercase.

Still open (deliberately): the two dense data tables (Pro `SignalTable`, the portfolio ledger) keep 12px cells
and tighter vertical padding — they are scanned column-wise, not read — and the light/dark visual check plus a
screen-reader pass remain under *Remaining*. The rhythm sweep was re-audited after the fact: the only surviving
`px-2.5 py-2` insets are the three entry/stop/target tiles inside `SignalTable`, the 13 `p-4`/`gap-4` hits are
section gaps and drawer bodies (not card insets), and the three `space-y-2`/`space-y-4` stacks are lists inside
`.type-body` prose — all three cases match the documented rhythm rather than escaping it.


## Earlier verification (2026-11-26 — Simple becomes a signal list)

Prompted by "as a common person I just expect a list of trade signals; expanding it tells me the why —
and Pro is for people who understand trades". Frontend only: `AdviceCardList.tsx`,
`MarketDirectionHero.tsx`, `App.tsx`, `TerminalHeader.tsx`, `lib/plainAdvice.ts`, its `node:test` suite,
`RidingNowStrip.tsx` (**deleted**), plus the docs and memory bank. **No backend file, no API contract, no
new dependency, no new architectural layer**; Pro, the ticker/research dialogs and every server-owned
number are untouched.

| Command | Result |
| --- | --- |
| `cd frontend && npm test` | `ℹ tests 71 · ℹ pass 71 · ℹ fail 0` (≈0.38 s, exit 0) — 66 → 71 with five `describeSignalRow` cases |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 131 modules transformed`, `✓ built in 211ms`, exit 0 |

Not run: a real-browser capture (headless Chrome still hangs on the seeded app in this environment) and
`dotnet test` (no backend file changed).

**What it built** *(the accordion below was later replaced by the row-opens-modal pass at the top of this file; the row content and `describeSignalRow` did not change)*

- **One row per signal.** `AdviceCardList` no longer slices `buyable.slice(0, 3)` and no longer prints
  three fully expanded plan cards; it renders **every** buyable pick in rank order as one
  `<button aria-expanded>` row (rank, company name, ticker, verdict, entry chip, drift, the three
  tick-valid prices and the entry-timing line) and a single-open accordion panel with the thesis, the
  four-step plan, the hold line, the `OrderBox`, the win-chance meter, the desk-confidence line, the
  pre-mortem, `Practise This Trade` / `Full Details` and the *Show the math* drawer. The empty state, the
  collapsed `WATCH_ONLY` list and the legacy no-`wavePlan` fallback are unchanged.
- **`describeSignalRow` in `lib/plainAdvice.ts`.** A pure composer (`verdictLabel`, `headline`, `subline`,
  `entryChip`) over copy that already existed; it derives no probability, size or verdict. Five
  `node:test` cases pin it: price order, the `READY_NOW`-only chip, a wait status, `WATCH_ONLY`, the
  legacy fallback to the odds line, and `—` for an unreported price.
- **The hero became a call bar.** `MarketDirectionHero` keeps the traffic light, the instruction and one
  sentence; the 10–90 gauge, the reasons, the sector money flows, the trust line, the three summary cards
  and the institutional tiles moved into one *Why this call* drawer whose collapsed pills preview the
  PSEi, the recommended cash and the horizon.
- **`RidingNowStrip` deleted.** "Inside the band" is now an entry chip on the row it belongs to, sourced
  from the server's `EntryStatus` through `describeEntryTiming`.
- **The switch explains itself.** `Simple | Pro` keeps its labels and persisted value and gained a hint
  (`title` + `aria-description`): Simple lists the calls — tap a row for the why; Pro is the full quant
  table for readers who already think in odds, R:R and Kelly sizing.

## Latest verification (2026-11-26 — typeface: Outfit)

Frontend only: `src/index.css`, `index.html`, `scripts/fetch-fonts.mjs`, `public/fonts/` (the woff2 +
`OFL.txt`; the previous face's binary was deleted), plus `README.md`, `PRIVACY.md`,
`THIRD_PARTY_NOTICES.md` and the memory bank. **No backend file, no API contract, no new dependency,
no golden moved** — `package.json` only kept its existing `npm run fonts`.

| Command | Result |
| --- | --- |
| `node scripts/fetch-fonts.mjs` | `outfit-latin.woff2 32228 bytes` · `OFL.txt 4389 bytes` (Copyright 2021 The Outfit Project Authors), exit 0 |
| `node scripts/fetch-fonts.mjs --check` | prints the upstream `fonts.gstatic.com/s/outfit/v15/…` URL without writing |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 285ms`; `grep -c @font-face dist/assets/index-*.css` → **1**; `dist/fonts/` = woff2 + `OFL.txt` only; built CSS carries `--font-sans:"Outfit", "Inter", …` |
| `cd frontend && npm test` | `ℹ tests 87 · ℹ pass 87 · ℹ fail 0` (≈0.37 s, exit 0) |
| `python3 -m http.server` over a copy of `dist/` + `curl` | `/` `200 text/html`; `/fonts/outfit-latin.woff2` `200 font/woff2` (32,228 bytes) |
| headless Chrome over `http://127.0.0.1:8732` (copy of `dist/`, legal gate seeded, dark Pro) | 1280px and 430px both render in the new face with no wrap/clip regression; screenshots `/tmp/outfit-desktop2.png`, `/tmp/outfit-mobile2.png` |
| `document.fonts` + advance-width probe | exactly one face, `Outfit loaded`; `document.fonts.check("40px 'Outfit'")` → `true`; `A` = **27.84 px** at 40 px vs **25.78** for `ui-sans-serif, system-ui`; computed `body` font-family starts with `Outfit` |
| upstream cmap parsed (`Outfit[wght].ttf`) | 360 glyphs; **no** U+20B1 `₱`, **no** U+25B2/U+25BC `▲ ▼`; U+2192 `→` present in the font but outside the served `latin` `unicode-range` |

Not run: `dotnet test` (no backend file changed) and a real-device Safari/Firefox pass.

**What changed**

- **Vendored, not linked.** `public/fonts/outfit-latin.woff2` (variable `100 900`, 32,228 bytes) is
  served by the app; `index.html` preloads it (`as="font"`, `crossorigin`) and `index.css` declares a
  single `@font-face` (`font-display: swap`, the API's own `unicode-range`) with
  `--font-sans: 'Outfit', 'Inter', ui-sans-serif, …`. No `fonts.googleapis.com` request exists, so
  `PRIVACY.md` §5 stays literally true and the terminal still renders with nothing but the API on
  loopback. `--font-mono` is untouched (tickers stay monospace).
- **One subset, on evidence.** Outfit's `latin-ext` sheet lists U+20B1 inside its `unicode-range`, but
  the upstream cmap carries no `₱`, `▲`/`▼` or (inside the served range) `→`; the subset is 14,760
  bytes for zero usable glyphs, so only `latin` ships (14.8 kB smaller than Google Sans Flex's 49,988).
  The system font supplies those few characters, exactly as it does behind the official CDN link.
- **`scripts/fetch-fonts.mjs`.** Same zero-dependency fetcher (desktop UA, `wOF2` signature check before
  overwriting, writes `OFL.txt`, supports `--check`), re-pointed at `family=Outfit` and `ofl/outfit`, and
  writing `outfit-<subset>.woff2`.
- **Licence + notices.** OFL 1.1 ships beside the font; `THIRD_PARTY_NOTICES.md` §4, `PRIVACY.md` §5 and
  `README.md` now name Outfit and the measured coverage. No reader-facing legal copy changed, so
  `CURRENT_LEGAL_VERSION` was not bumped.

## Latest verification (2026-11-26 — abuse-protection hardening)

Follow-up to the audit's F-02/F-03/F-13 gaps. **4 new source files**
(`Infrastructure/Configuration/FrontendCorsOptions.cs`, `WebApi/Services/OperatorKeyThrottle.cs`,
`WebApi/Services/DeskRequestLimits.cs`, `WebApi/Services/KnowledgeUploadPolicy.cs`), **3 new test
files** (`OperatorKeyThrottleTests`, `DeskRequestLimitsTests`, `KnowledgeUploadPolicyTests`), **8
edited source files** (`ComplianceOptions.cs`, `DeskRateLimitPolicies.cs`,
`ComplianceGuardMiddleware.cs`, `Program.cs`, `ResearchController.cs`, `KnowledgeController.cs`,
`SignalsController.cs`, `appsettings.json`), **2 edited test files**
(`ComplianceGuardMiddlewareTests.cs`, `SignalsControllerRateLimitTests.cs`) and **3 edited docs**
(`README.md`, `THIRD_PARTY_NOTICES.md`, this memory bank). No dependency, no architectural layer and
no existing status code moved; the new answers are `403` for a cross-site write, `400` for an
out-of-range lookback or an unsupported upload, and `429` for the two new budgets and the
operator-key lockout.

| Command | Result |
| --- | --- |
| `cd backend && dotnet build PseSignalDesk.slnx --nologo -v minimal` | `Build succeeded. 0 Warning(s) 0 Error(s)` (9.3 s) |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo --no-build -v minimal` | `Passed! - Failed: 0, Passed: 538, Skipped: 1, Total: 539` (9 s) — 497 → 539, **+42** |
| `cd frontend && npm test` | `ℹ tests 71 · ℹ pass 71 · ℹ fail 0` (≈0.25 s) — unchanged |
| live smoke `:5421`, throwaway DB, `ResearchRequestsPerHour=1`, `KnowledgeRequestsPerHour=1`, every upstream → `127.0.0.1:9` | cross-site and `Sec-Fetch-Site: cross-site` reindex → **403**; first allowed reindex → **200**; second → **429** + `Retry-After: 3600`; first research → **503**; second → **429** + `Retry-After: 3600`; `backtest?lookbackDays=36500` → **400** `{"title":"Lookback out of range", …}` |
| live smoke `:5422`, `LicensedCommercial`, `PSEDESK_OPERATOR_API_KEY=secret` | six wrong-key `POST /api/knowledge/reindex` → **401, 401, 401, 401, 429, 429** (the fifth carries `Retry-After: 300`); a correct key while locked → **429** |

Both smoke instances used throwaway SQLite files in `/tmp`, bound to `127.0.0.1`, and were stopped
before the command returned; no process was left on `:5421` / `:5422`.

### What the pass changed

1. **Three rate-limit policies, not one.** `desk-upstream` (`Compliance:ResearchRequestsPerHour`,
   default 120) covers `GET /api/research/{symbol}`, which fetches Yahoo + PSE Edge per call and was
   previously uncapped; `desk-model` (`Compliance:KnowledgeRequestsPerHour`, default 10) covers
   `knowledge/upload` and `knowledge/reindex`, which spend Ollama embedding credit. The existing
   `desk-expensive` policy is unchanged. Each is a fixed one-hour window, `QueueLimit = 0`, `429` +
   `Retry-After` + ProblemDetails; all three share the global desk budget on purpose.
2. **One request cannot ask for a century.** `DeskRequestLimits` caps `lookbackDays` at 1,825
   calendar days on `backtest`, `train` and `train-all` and answers `400` outside `1..1825`;
   previously the lower bound was lifted silently and the upper bound did not exist.
3. **Uploads are typed.** `KnowledgeUploadPolicy` allows `.md`, `.markdown`, `.txt` and `.pdf`; any
   other extension is a `400` instead of being decoded as UTF-8 text and indexed.
4. **Cross-site writes are refused.** `ComplianceGuardMiddleware` now checks the browser `Origin`
   against `Cors:AllowedOrigins` plus the API's own host (and falls back to
   `Sec-Fetch-Site: cross-site`) for `POST`/`PUT`/`PATCH`/`DELETE`; a mismatch is `403` before any
   work. `FrontendCorsOptions` is the single list the CORS policy and the middleware share, so they
   cannot drift.
5. **The operator key has a lockout.** `OperatorKeyThrottle` remembers wrong keys per source address:
   four failures answer `401`, the fifth answers `429` + `Retry-After`, and the window is five
   minutes. A correct key clears the record. The limiter still runs after the compliance guard, so a
   refused `403` never consumes an hourly budget.
6. **Proxy caveat documented.** There is no `ForwardedHeaders` trust: behind a same-machine reverse
   proxy every request would look loopback. The documented posture is loopback-only personal use or a
   real `LicensedCommercial` deployment with OIDC/TLS/security headers, not a personal desk behind
   nginx.

## Latest verification (2026-11-26 — compliance hardening)

Cross-stack but small: **4 new files** (`LICENSE`, `lib/operatorKey.ts`, `WebApi/Services/DeskWorkGate.cs`,
`WebApi/Services/DeskRateLimitPolicies.cs`) plus **12 edited** (`DISCLAIMER.md`, `PRIVACY.md`,
`THIRD_PARTY_NOTICES.md`, `README.md`, `legalConsent.ts`, `signalsApi.ts`, `vite-env.d.ts`, `.env.example`,
`ComplianceOptions.cs`, `Program.cs`, `SignalsController.cs`, `appsettings.json`), **1 edited test**
(`legalConsent.test.ts`) and **3 new test files**. No indicator, plan level, fee, prompt, golden snapshot or
existing API status code moved; the four expensive endpoints gained `409` and `429`.

| Command | Result |
| --- | --- |
| `cd backend && NUGET_PACKAGES=$HOME/.nuget/packages dotnet build PseSignalDesk.slnx --nologo` | `Build succeeded. 0 Warning(s) 0 Error(s)` (12.6 s) |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo` | `Passed! - Failed: 0, Passed: 464, Skipped: 1, Total: 465` (8 s) — 452 → 465, +13 |
| `cd frontend && npm test` | `ℹ tests 66 · ℹ pass 66 · ℹ fail 0` (≈0.42 s) — 60 → 66, +6 |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 129 modules, ✓ built in 189ms` |
| `dotnet PseSignalDesk.WebApi.dll` on `:5411`, throwaway DB, every upstream → `127.0.0.1:9`, `Compliance__ExpensiveRequestsPerHour=2` | `GET /api/signals/dates` → **200**; `POST /api/signals/run-now` three times → **503, 503, 429**; the `429` carries `Content-Type: application/problem+json` and `Retry-After: 3600` |
| `dotnet PseSignalDesk.WebApi.dll` on `:5412`, Python listener that accepts and never answers, `RequestTimeoutSeconds=30` | first `run-now` blocked inside the fetch; a **concurrent** second `run-now` → **409** `application/problem+json` `{"title":"The desk is already running a job", …}` while the first later answered `503` |

Both smoke instances ran under `nohup`, were stopped with SIGTERM + SIGKILL, and used throwaway SQLite
files in `/tmp` — the real `pse_signals.db` was never opened, and no process was left on `:5411` / `:5412`.

### What the pass changed

1. **`LICENSE` — the repo had no licence at all**, so `DISCLAIMER.md`'s warranty cap and liability limit
   bound nobody who copied the code. The new file is explicitly **not** open source: one personal,
   non-commercial copy on a machine you control; no redistribution, no hosting for others, no selling, no
   derivative distribution; "as is" + liability cap; termination on breach; §3 states that market data is
   not licensed by it (the PSE agreement is not the licensor's to give).
2. **`DISCLAIMER.md` §7 (new) — "Instruction-shaped copy is for one self-user only"**, with §7/§8
   renumbered to §8/§9 (the only inbound cross-reference, `THIRD_PARTY_NOTICES.md` §6, points at §6 and is
   unaffected). This is the gap no code can close: Simple mode says "buy in this band", "cut here", "lock
   break-even at +1R" because that is clarity for one informed reader — and it is precisely the shape of
   personalised advice when a third party is reading it. The section forbids passing the output on as
   advice, forbids running anyone else's money through it (names RA 8799 / the SRC and the SEC rules),
   and says the portfolio-controls layer makes the *simulation* realistic, not the software a
   portfolio-management system.
3. **`legalConsent.ts` — new "Written for one reader" card** in the same voice as the other five, and
   `CURRENT_LEGAL_VERSION` bumped `2026-11-v1` → **`2026-11-v2`**, so `hasAcceptedCurrentLegalVersion`
   rejects the stored flag and the gate re-prompts. `legalConsent.test.ts` now asserts the card exists
   and contains "not a recommendation", "anyone else's money" and "Securities Regulation Code" — a future
   softening of that copy fails the suite.
4. **The `LicensedCommercial` path is operable end to end.** `lib/operatorKey.ts` (pure, React-free,
   `SAFE_METHODS`-aware) decides the header; `signalsApi`'s single `request()` spreads it in, so every
   POST/PUT/PATCH/DELETE from the terminal carries `X-PseDesk-Key` while reads never do — the key is not
   attached to a GET, and a blank `VITE_OPERATOR_API_KEY` (the personal default) adds nothing at all.
   Server-side, `Compliance:AllowedHosts` replaces the loopback-only `AllowedHosts` **only** when
   `DeploymentMode` is `LicensedCommercial`, applied before `builder.Build()`; previously a licensed
   deployment behind a domain answered `400` to every request (host filter) and the SPA answered `401` to
   every write (no key), so the mode was documented but unreachable.
5. **Bounded expensive work.** `DeskWorkGate` is a singleton `SemaphoreSlim(1,1)` with a non-blocking
   `TryEnter()`; `run-now`, `train` and `train-all` return `409` (`WorkAlreadyRunning()`, a ProblemDetails
   that names the cause) when another job holds it, and release it in a `finally` on every path. The
   `DeskRateLimitPolicies.Expensive` policy — one fixed one-hour window per process, `PermitLimit` from
   `Compliance:ExpensiveRequestsPerHour` (default 30, `Math.Clamp(…, 1, 1000)`), `QueueLimit = 0` —
   is attached with `[EnableRateLimiting]` to those three **plus** `backtest`, and `OnRejected` writes
   `429` + `Retry-After` + ProblemDetails. `app.UseRateLimiter()` sits **after**
   `ComplianceGuardMiddleware`, so a `403` never burns budget. Stored-session reads stay uncapped.

Two tripwires keep the wiring from rotting: `DeskWorkGateTests` (idle→enter, refusal while held, release
makes it reusable, exactly one of eight concurrent racers wins, an unmatched `Exit()` throws) and
`SignalsControllerRateLimitTests`, which reflects over the controller and fails if any of the four
expensive actions loses its attribute — or if a stored read grows one.

## Latest verification (2026-11-26 — responsive pass, 320px → 2560px)

A frontend-only pass: `index.css` plus 19 components (`App.tsx`, `ui/Button`, `ui/Dialog`, `ui/Tabs`,
`ui/TechnicalDisclosure`, `TerminalHeader`, `SignalTable`, `AdviceCardList`, `DropPanel`, `RegimeStrip`,
`MarketDirectionHero`, `BacktestPanel`, `ModelTrainerPanel`, `RiskSizerBar`, `PortfolioDialog`,
`ResearchDialog`, `TickerDetailDialog`, `ScorecardDialog`, `BeginnerGuideDialog`). **No backend file, no
API contract, no new dependency, no new architectural layer.**

| Command | Result |
| --- | --- |
| `cd frontend && npm test` | `ℹ tests 60 · ℹ pass 60 · ℹ fail 0` (≈0.15–0.19 s, exit 0) — unchanged, run before and after the pass |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ 131 modules transformed`, `✓ built in ~190ms`, exit 0 (run after the `App.tsx` JSX restructure, after the dialog/sheet edits and again after the final `xs:` sweep) |
| built-CSS breakpoint audit | `@media (width>=30rem)`, `(width>=40rem)`, `(width>=48rem)`, `(width>=64rem)`, `(width>=80rem)`, `(width>=96rem)`, `(width>=120rem)`, `(width>=160rem)` all emitted — `xs`, `3xl` and `4xl` are real |
| built-CSS utility audit | `.tap{` (inside `@media (pointer: coarse)`), `.scroll-x{`, `.shell{`, `.text-fluid-hero`, `pb-safe`, `2.75rem`, `container-type` all present |
| container-variant audit | `@container` root plus `(width>=24rem / 28rem / 32rem / 36rem / 42rem / 56rem / 64rem / 80rem)` rules emitted for `@sm/@md/@lg/@xl/@2xl/@4xl/@5xl/@7xl` |
| `git status --porcelain` | the intended 20 modified paths only; nothing deleted, no new file |

Not run: a real-browser capture at 320px and 2560px. Headless Chrome still hangs on the seeded `dist/`
page in this environment (see `techContext.md`), so the 320px/2560px behaviour is derived from the emitted
CSS (column counts, clamp ranges, media conditions) rather than observed pixels. `dotnet test` was not
re-run because no backend file changed.

What changed, in the order it matters:

1. **Three new breakpoints and one gutter/type ladder.** `@theme` gains `--breakpoint-xs` (30rem),
   `--breakpoint-3xl` (120rem) and `--breakpoint-4xl` (160rem). `.shell` replaces the
   `px-3 py-4 sm:px-5 sm:py-6` ladder with `clamp()` gutters; `App` widens to `128rem` at `3xl` and turns
   the Pro book into `minmax(0,1fr) 22rem` (a 26rem sidebar at `4xl`) instead of stacking the dropped
   names under the table forever.
2. **Container queries where the component, not the window, decides.** `DialogContent`, the advice card
   and `DropPanel` are `@container` roots; the card grids, the four-step `WavePlanGrid`, the
   entry/stop/target `PlanSteps`, the technical rows, the watch list and the drop list all switched from
   `sm:`/`lg:`/`xl:` viewport prefixes to `@sm:`/`@md:`/`@lg:`/`@xl:`/`@4xl:`/`@5xl:`/`@7xl:` — a card in
   the 3-column layout now reflows to its own width, and the same `DropPanel` is a full-width section in
   Simple mode and a 22rem sidebar in Pro without a second code path.
3. **Phone band (`xs`) on every tile ladder.** `grid-cols-2 xs:grid-cols-3 …` on `IndicatorTiles`,
   the portfolio KPIs and guardrails, the risk sizer, the detail/research/backtest/scorecard/model tiles:
   a 480–639px phone gets three metric tiles per row instead of two, which is most of a screen of height
   saved in every sheet.
4. **Sheets.** `dvh` instead of `vh` for both sheet heights (`92dvh` phone, `88dvh` desktop),
   `overscroll-contain`, the `3xl` width steps, a readable prose measure for `BeginnerGuideDialog`,
   `TickerDetailDialog`'s conviction + action block now wraps (a `Record in blotter · 1,240 sh` label
   could push `Close` off a 320px sheet), the scorecard calibration table got a `.scroll-x` wrapper, and
   the calibration/verdict sections stack from one column.
5. **Touch and scrolling.** `.tap` (44px floor, `pointer: coarse` only) on `Button`'s base, the technical
   drawer, the signal-card `Details`/`Take`, the table's info/Take cells, the guide's `See the full
   record`, the advice card's `Show N more` and the portfolio refresh. `.scroll-x` replaces every bare
   `overflow-x-auto` (SignalTable, ledger, replay, scorecard, the tab rail), with the `.no-scrollbar`
   interaction handled by `:not()` so the two utilities cannot fight over `scrollbar-width`.
6. **Header on a tablet.** Between `md` and `lg` the phone command row now carries the trading-day picker
   inline (`auto 1fr auto` grid), the run label ellipsizes instead of overflowing at 320px while the
   `Book`/`My Trades` control keeps its place, and the picker's visibility lives on a wrapper (`hidden
   md:block`) because `cn()` cannot arbitrate `hidden` against the trigger's own `sm:inline-flex`.
7. **Fluid type where fixed sizes were wrong at both ends.** `.text-fluid-hero` on the market-call
   headline (replacing `text-lg sm:text-xl`), `.text-fluid-metric` on the Simple summary figures
   (replacing `text-lg`), a `clamp()` loading skeleton instead of `h-40`, and a `xs:grid-cols-3` /
   `3xl:grid-cols-9` tape that is one row of dials on a 2560px monitor.

## Latest verification (2026-11-26 — `:5236` port recovery)

| Command | Result |
| --- | --- |
| `lsof -nP -iTCP:5236 -sTCP:LISTEN` | PID `59738` on `127.0.0.1:5236` **and** `[::1]:5236` |
| `ps -o pid,ppid,stat,lstart,command -p 59738` | `PPID 1`, `STAT S`, 3h55m old, `bin/Debug/net10.0/PseSignalDesk.WebApi` (orphaned debuggee apphost, no `dotnet run` parent) |
| `curl -sv --max-time 3 http://127.0.0.1:5236/health` | TCP connected, request sent, **0 bytes received**, timed out — hung host |
| `kill -TERM 59738` | still alive after 3 s, still holding both sockets (graceful shutdown could not complete) |
| `kill -9 59738` | process gone; `lsof` empty; `curl` exit `7`; real `bind(('127.0.0.1', 5236))` OK |
| `ASPNETCORE_URLS=http://localhost:5236 dotnet run --no-launch-profile --no-build` | `Now listening on: http://localhost:5236`; `GET /health` → `200`; instance stopped, port left free |
| hardened `backend: free port 5236`, free port | `:5236 is already free` · `:5236 refuses connections — ready for F5`, exit 0 |
| hardened `backend: free port 5236`, SIGTERM-ignoring listener | SIGTERM → 6 s poll → `SIGKILL` → `:5236 is free now`, exit 0 |

Not run: `dotnet test` / `npm test` — no application or test file changed. Tooling only; the app is
left **stopped** with `:5236` bindable so the next F5 succeeds.

## Latest verification (2026-11-26 — brand mark + icon set)

| Command | Result |
| --- | --- |
| `cd frontend && npm run icons` | `favicon.svg 704 bytes` · `favicon.ico 1466 bytes (16/32/48 px)` · `apple-touch-icon.png 1319 bytes (180 px)`; exit 0, no dependency installed |
| `node scripts/generate-icons.mjs --preview /tmp/desk-mark-512.png` | 512px PNG written (6.3 kB) — the only way the mark was judged at large size |
| `file public/favicon.ico` + entry extraction | `3 icons, 16x16 / 32x32 / 48x48 … PNG image data, 32 bits/pixel`; each entry a valid PNG blob (272 / 417 / 630 bytes) |
| `sips -g pixelWidth -g pixelHeight` | `apple-touch-icon.png` `180 x 180`, `hasAlpha: yes` |
| `cd frontend && npm test` | `ℹ tests 60 · ℹ pass 60 · ℹ fail 0` (≈0.2 s, exit 0) — 55 → 60 |
| `cd frontend && npm run build` | `tsc --noEmit` clean, `✓ built in 304ms`, exit 0; `dist/` carries the three icon files and `index.html` references them |
| `vite preview --port 5199` + `curl` | `index 200 text/html`, `favicon.svg 200 image/svg+xml`, `favicon.ico 200 image/x-icon`, `apple-touch-icon.png 200 image/png` |
| headless Chrome, static `/tmp` preview | 36px and 44px badges on both palettes beside the wordmark, plus the real 16/32px bitmaps in a light and a dark tab strip |

Not run: a screenshot of the running app (headless Chrome hangs on the seeded `dist/` page here and only
produced files for static `file://` pages), and `dotnet test` (no backend file changed).

## Latest verification (2026-11-26 — header visual organization)

| Command | Result |
| --- | --- |
| `cd frontend && npm test` | `ℹ tests 55 · ℹ pass 55 · ℹ fail 0` (≈0.34 s, exit 0) |
| `cd frontend && npm run build` | `tsc --noEmit` clean; `✓ 129 modules transformed`, `✓ built in 231ms`, exit 0 |
| `npm run preview` + headless Chrome (static copy of `dist/` in `/tmp`, seeded `psedesk.legalAcceptedVersion`) | screenshots at **390** (390px iframe), **768**, **1024**, **1280** and **1440 Pro**: every header control measures 40px, row 1 never wraps, all four horizon tabs are visible at 768+, and the light-theme CTA samples `#0a6f4d` on `#f3f6fb` |
| built CSS inspection | `sm:h-10`, `sm:h-full`, `bg-mint-500`, `text-ink-950` emitted; the switch groups no longer depend on `sm:min-h-0` for their height |
| `git status --porcelain` | `M TerminalHeader.tsx`, `M ui/Button.tsx`, `M ui/Tabs.tsx` on top of the still-uncommitted legibility pass; no backend file, API contract or server number touched |

Not run: a screen-reader pass (VoiceOver/NVDA) and a 2560px wide-monitor check. Headless Chrome on macOS
clamps `--window-size` to **500px** wide, so the 390px phone layout was captured inside a 390px iframe
(`frame-390.html`) and the 320px case was reasoned from the same classes.

## What the header pass changed

Three frontend files. No new dependency, no new layer, no server change.

- **One control height.** `SegmentedControl` (new, shared by `ThemeSwitch` and `ViewModeSwitch`) uses a `sm:h-10` frame with `sm:h-full` inner pills; `More` moved `h-9` → `h-10`; `TabsList`/`TabsTrigger` use the same pair. The desktop bar previously mixed 25px (both switch groups, which collapsed under `sm:min-h-0`), 36px (`More`) and 40px (buttons, select) in one row.
- **Two rows with one job each.** Row 1: identity + trading day + `My Trades` + `Run` + `More`. Row 2: horizon tabs + `ThemeSwitch`/`ViewModeSwitch` + a quiet `N days saved`. The tagline is a single `truncate` line (`title` keeps the full sentence) and the 10px uppercase sessions/RAG sentence is gone — the footer already states fees and Manila time.
- **A real primary action.** `Button` gains `variant="cta"`: filled `bg-mint-500` on `text-ink-950` (≈11:1 dark, ≈6.5:1 light). Used only by the header Run on phone and desktop; `primary` keeps its previous outline look everywhere else.
- **Grouped overflow.** `More` lists *Learn* (How it works / Guide, Knowledge base in Pro) and *Tools* (Check a Stock, Past Results) instead of four flat rows.
- **One horizon strip below `lg`.** The tablet-only `Check a Stock` / `Past Results` pills squeezed the rail until `Long-Term (1+ Yr)` was clipped and wrapped their own labels onto two lines. Both actions stay in the ☰ *Desk controls* sheet, so the rail keeps the full row at 768px.
- **Simple-mode type floor reaches the switches.** Both segmented controls and the `More` summary carry `.ui-button`, so Simple renders them at 13px normal-case rather than 10px uppercase.

## Latest verification (2026-11-26 — UI/UX legibility pass)

| Command | Result |
| --- | --- |
| `cd frontend && npm test` | `ℹ tests 55 · ℹ pass 55 · ℹ fail 0` (≈0.3 s, exit 0) |
| `cd frontend && npm run build` | `tsc --noEmit` clean; `✓ 129 modules transformed`, `✓ built in 235ms`, exit 0 |
| `npm run dev -- --port 5199 --host 127.0.0.1` | `index:200`; `src/App.tsx` and `src/components/AdviceCardList.tsx` both transform (`simple-note` present 16×), then the server was stopped |
| built CSS inspection | `[data-view-mode=simple] .simple-label` → `0.75rem` (the old `0.6875rem` is gone), `.simple-note` emitted, `.run-progress` keyframes emitted, reduced-motion override present, `sr-only` emitted |
| `git status --porcelain` | 7 modified files + 1 new test file, all under `frontend/src`; no backend file touched |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo` | `Passed! - Failed: 0, Passed: 451, Skipped: 1, Total: 452` (8 s, exit 0) — regression check only, no backend file changed |

Not run in this pass: a real browser/DOM pass (the project has no jsdom or component-test harness, and adding one would be a new dependency).

## What the UI/UX legibility pass changed

Six frontend files plus one new suite. No API contract, no server number, no backend file changed.

- **Legibility floor for Simple mode.** `[data-view-mode='simple'] .simple-label` moved 11px → 12px with a line height, and a new `.simple-note` (13px / 1.55) now carries every explanatory second line that used to be 9–10px: plan-step notes, order-box disclaimers, warnings, watch-list copy, the thesis and the pre-mortem. Pro mode is untouched because the rule is scoped to the attribute.
- **A shell-wide live region.** `App.tsx` mounts one `aria-live="polite" aria-atomic` node from the first render and feeds it the error, the run notice and the "running" state; `Button` now sets `aria-busy`, the Pro "Refreshing…" line is a `role="status"`, and the header run button reads `Running…` while it works.
- **`run-now` is narrated, not frozen.** A new strip under the header counts elapsed seconds (`formatElapsedSeconds`) beside an indeterminate bar (`.run-progress`, reduced-motion aware) and says the previous session stays on screen. It reports elapsed time only — never a stage or percentage the server did not confirm.
- **One fewer bordered block per card.** The promised win-chance meter is now full width; the confidence score became a single line ("Desk confidence 82 / 100 · …") with its plain sentence, and the raw value still lives in the technical drawer.
- **Direction is not colour-only.** `directionGlyph` / `formatDeltaPercent` / `formatDeltaBasisPoints` prefix every toned 20D delta (USD/PHP, US 10Y bps, Brent, EPHE, rotation RS) with `▲`/`▼`, so a reader whose broker app uses the opposite palette (or who is colour-blind) is not misled.
- **`formatters.test.ts` (6 cases)** pins the two invariants: a value always carries its unit, and an unreported value renders `—` rather than `0`.

## Verification (2026-11-26 — fast-model fix)

| Command | Result |
| --- | --- |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo` | `Passed! - Failed: 0, Passed: 451, Skipped: 1, Total: 452` (8 s, exit 0) |
| `dotnet build PseSignalDesk.slnx --nologo` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `dotnet test … --filter FullyQualifiedName~OllamaSignalEngineTests` | `Passed! 4/4` (86 ms) |
| `curl -H 'Authorization: Bearer <user-secret>' https://ollama.com/api/tags` | `200`, **25 models** listed; no `qwen3.5:4b` |
| `curl POST /api/chat` per model | `qwen3.5:4b` → `404 {"error": "model 'qwen3.5:4b' not found. Try glm-5.3-flash:cloud."}`; `deepseek-v4.1-flash`, `glm-5.3-flash`, `mimo-v2.6-flash` → `200` |
| `curl POST /api/chat` with the real fast-extraction prompt on `glm-5.3-flash` | `200`, `{"summary": "In a BULLISH regime, ICT shows the cleanest structure …", "trap_flags": [...]}` — parses as a JSON object |
| `curl POST /api/embed` (`nomic-embed-text`, `nomic-embed-text:latest`, `glm-5.3-flash`) | `401 {"error": "unauthorized"}` for all three; legacy `/api/embeddings` → `404 path not found` → retrieval stays lexical |

Not run: a full `run-now` past the LLM step (the fast prompt was exercised directly against the live endpoint) and the frontend suites (no frontend file changed).


| Command | Result |
| --- | --- |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo` | `Passed! - Failed: 0, Passed: 447, Skipped: 1, Total: 448` (8 s, exit 0) |
| `dotnet build PseSignalDesk.slnx --nologo` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `dotnet test … --list-tests` (delta) | `PseMarketDataProviderTests` 22 → 28 (6 new Edge-fallback cases), `MarketDataCacheTests` 8 → 9 (the eviction/`Clear()` race) |
| `curl` probes against the live feed | every `{TICKER}.PS` chart → `404`; `PSEI.PS` → `200` with a live `regularMarketPrice` and a sparse legacy series; Edge search / company page / `DisclosureCht.ax` → `200` |
| fresh-DB smoke run (`/tmp/psedesk-fresh.db`, port 5299), `POST /api/signals/run-now?date=2026-11-25` | **280 Edge chart POSTs / 284 Yahoo `.PS` requests / 0 failures**, 283 daily bars per ticker, proxy note *"reading the 11/25/2026 trend from an equal-weight proxy of 12 PSE heavyweights"*, 4 honest skips (`VLL`, `RRHI`, `VREIT` stale on Edge itself, `RCB` one session behind), then `400 Ollama Cloud is not configured` |
| `GET /api/research/JFC` | `200` — close `147.20`, turnover `₱72,828,984`, `rsi14 49.67`, `sma200 156.84`, `asOfDate 2026-11-25` |
| `GET /api/research/{RCB,VLL,RRHI,VREIT}` | `RCB` `200` after the cache fix (was a `500 NullReferenceException`); the other three `503` "no live chart with 200 sessions" |
| `git status --porcelain` | this pass touched `MarketDataOptions.cs`, `PseMarketDataProvider.cs`, `MarketDataCache.cs`, `appsettings.json`, the new `PseEdgeHistorySource.cs` and the two test files; `README.md`, `Program.cs`, `MarketDataOptionsTests.cs` and the memory bank still carry the earlier uncommitted passes |

Not run: anything past the LLM step, and the frontend suites (no frontend file changed).

## Verification (2026-11-26 — performance pass)

| Command | Result |
| --- | --- |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo` | `Passed! - Failed: 0, Passed: 433, Skipped: 1, Total: 434` (7 s, exit 0) |
| `dotnet test … -c Release --filter FullyQualifiedName~Benchmark_reports --logger "console;verbosity=detailed"` | before: 6,554 / 6,327 / 6,224 ms and **1,708.4 MB** every run; after: 4,741 / 5,649 / 6,247 ms and **1,401–1,404 MB** |
| benchmark trade lines, both sides | DAY 48 trades 89,975.20 (−10.02 %), WEEK 36 · 89,709.45 (−10.29 %), MONTH 30 · 88,919.05 (−11.08 %), YEAR 27 · 89,081.12 (−10.92 %) — identical |
| goldens run against the pre-optimisation source (`git stash push -u -- backend/src`) | `Passed! 5/5`, i.e. byte-identical output |
| `dotnet test … --list-tests` | 434 rows over 31 test files |
| `git status --porcelain` | 9 modified + 7 new paths, no strays; `git stash list` empty afterwards |

Wall clock is noisy here (±30 % between identical runs), so the allocation number is the signal that is actually repeatable. Not run: anything needing network, and `dotnet ef` (no schema change in this pass).

## Verification (2026-11-26 — accuracy pass + live-drift wiring; counts as of that pass)

| Command | Result |
| --- | --- |
| `cd backend && dotnet test PseSignalDesk.slnx --nologo` | `Passed! - Failed: 0, Passed: 416, Skipped: 0, Total: 416` (~1 s, exit 0) |
| `cd frontend && npm test` | `tests 49 · pass 49 · fail 0` (≈0.2 s) |
| `cd frontend && npm run build` | `✓ built in 248ms` (`tsc --noEmit` + Vite, exit 0) |
| `ls backend/src/PseSignalDesk.Infrastructure/Migrations` | eleven migrations; `20261125212733_AddRobustLiquidityColumns` and `20261125214041_AddLiveDriftState` both present with the expected `Up`/`Down` |
| `dotnet ef migrations script 20261125212733_AddRobustLiquidityColumns` | `ALTER TABLE "TrainedHorizonModels" ADD "LiveDrift" TEXT NOT NULL DEFAULT 'STABLE'` + `LiveDriftGradedPicks INTEGER NOT NULL DEFAULT 0` |
| `sqlite3` on a **copy** of `pse_signals.db` | both columns added cleanly; `PRAGMA table_info` ends `LiveDrift TEXT 1 'STABLE'`, `LiveDriftGradedPicks INTEGER 1 0` |
| `dotnet run` against a throwaway `Data Source=/tmp/psedesk-smoke.db` | all eleven migrations applied on a fresh database; `/health`, `/api/portfolio`, `/api/signals/latest?horizon=WEEK` and `/api/portfolio/order-ticket` each answered `200`; the only logged failure is the expected offline bootstrap refit (`HTTP 404` on every `*.PS` chart) |
| `dotnet test … --list-tests` | 416 rows over 27 test files |

Not run: `dotnet ef database update` (startup applies migrations), any network call.

## What works

### Platform and invariants
- [x] Clean Architecture solution (`PseSignalDesk.slnx`) on .NET 10: Domain → Application → Infrastructure → WebApi, plus one xUnit test project with no network access.
- [x] **A pick carries the pricing rule set that issued it.** `Domain/Services/PricingRules` (`CurrentVersion = "2026-12-r1"`, `Unversioned = ""`, `IsCurrent`, `Normalize`) stamps `SignalRun.PricingRuleVersion` once in `SignalPipelineService.BuildRun` and copies it onto every `SignalItem`; the endorsed record grades only current-rule rows and reports `LegacyPricingPickCount` for the rest. Bump `CurrentVersion` whenever a deterministic pricing rule moves — the stamp is a rule-set identifier, never a date.
- [x] Domain model (`DailyMarketSnapshot`, `StockDailyMetric`, `SignalRun`, `SignalItem`, `SignalDrop`, `KnowledgeDocument`, `KnowledgeChunk`, `PortfolioAccount`, `PortfolioTrade`, `TrainedHorizonModel`) and enums serialized as strings.
- [x] `PseBoardLotService`: the official 15-tier PSE board-lot/tick table, bracket-crossing re-rounding, the static `+50%/-30%` band, `target > entry > stop` repair, **dated** per-leg fees (`BuyLegFeeRate` 0.295%, `StockTransactionTaxRate(date)` 0.60% pre-CMEPA / 0.10% from 2025-07-01, `RoundTripFeeRateOn(date)`), the PHP 20 + 12% VAT commission floor through `ComputeLegFeePhp`, settled-peso risk/reward (`ComputeNetRiskPhp`, `ComputeNetRewardPhp`, `ComputeNetRiskRewardPeso`), the expectancy layer (break-even rate, EV, Quarter-Kelly, risk-budget sizing), gap-aware `ResolveStopFillPrice`, tick spread, ADV participation and estimated slippage.
- [x] `PseTradingSessionRules.TradingSessionsBetween` — the exchange calendar (weekends **and** PSE holidays) behind `WeekdaySessionsBetween`, embargo lengths and forward windows.
- [x] `HorizonProfile` holds every per-horizon parameter (mission, `MinHistoryBars`, RSI band, ATR multiples, disclosure lookback, hysteresis, net-R:R requirement, EV minimum, `MinimumVolumeRatio` 1.2/1.2/1.1/1.0, preferred knowledge categories). All four horizons require net R:R ≥ 2.0; EV minima are 0.20 / 0.15 / 0.20 / 0.25.
- [x] EF Core + SQLite with twenty migrations (`InitialCreate` → `AddPricingRuleVersionAndIndexReturn`), unique indexes, cascade deletes, replace-on-rerun semantics and no-tracking reads.
- [x] Point-in-time discipline: `EvaluateStock(..., includeLiveForeignFlow: false)` for every replay/training call, `ScopeToSession` / `IsAvailableBy` / `ScopeDisclosures` honouring the filing date and the 15:00 PHT `MarketClose` cutoff (`StockDisclosure.FiledAtPht`).

### Signal pipeline and pricing
- [x] Live market data: Yahoo v8 charts with a mirror-host retry, index resolution plus an equal-weight heavyweight proxy, USD/PHP staleness guard, 10-ticker minimum, tick-rounded candles, zero-volume echo removal, row-aware PSE Edge disclosure attribution, best-effort macro dials and an optional official DQR.
- [x] **PSE Edge daily history is the live PSE series source.** Yahoo stopped publishing PSE equities (every `{TICKER}.PS` answers `404`), so `PseEdgeHistorySource` resolves each symbol on Edge (search → `cmpy_id`, company page → `security_id`), POSTs `common/DisclosureCht.ax` for three to five years of `chartData`, and `WithEdgeHistoryAsync` substitutes it whenever the Yahoo chart is missing or shorter than the caller needs — for research, the stock fan-out and the proxy constituents alike. Sessions are de-duplicated (last print wins), clamped to the requested window and never carried forward, and Edge's peso `VALUE` becomes volume through `VALUE / ((HIGH+LOW+CLOSE)/3)` so `Close × Volume` still equals the official turnover the PHP 5M floor uses. A short Edge series names its own size and newest session in the diagnostic; `MarketData:EnablePseEdgeHistory = false` restores the Yahoo-only contract.
- [x] **One download per upstream URL.** `MarketDataCache` (singleton, bounded at 200 entries, `TimeProvider`-injectable) caches the *task* of a raw body under the absolute URL — 10 minutes for a Yahoo chart, 5 for an Edge page — so the four horizons of one session, a replay and an ad-hoc research call share a single GET. Concurrent callers share one request, a failure is evicted rather than remembered, and an abandoned caller never cancels the download another request is waiting for (shared fetch on `CancellationToken.None`, per-caller `WaitAsync`, the download keeps its own timeout). `InvalidateCache()` (default no-op on the interface) clears it, and `POST /api/signals/run-now` calls it.
- [x] **One fan-out per session.** With the session date fixed by the index, the FX series, the Edge pages, the DQR, the macro dials and the ticker charts start together; each ticker awaits the disclosure map only after its own chart lands. The typed client runs on a pooled `SocketsHttpHandler` (`AutomaticDecompression = All`, `UseCookies = false`, `PooledConnectionLifetime = 5 min`) and `GET /api/research/catalog` is client-cached for an hour.
- [x] Quantitative filter: Wilder RSI-14, ATR-14, EMA-20, SMA-50/150/200, 52-week high, Weinstein stage, RS63d, ATR%, VCP ratio, up/down volume, Chaikin money flow, Kaufman efficiency, beta, max drawdown, realized volatility, 20-day turnover/volume (mean **and** median + active-session count), support/resistance, weighted pre-score (85-point technical total rescaled when foreign flow is unreported), the PHP 5M floor plus `MinimumActiveTradingDays20d = 16`, and the top-25 cap.
- [x] `PseDisclosureClassifier`: headline → `DisclosureCategory`, trap flags (hard `SRO_DILUTION`, `TENDER_OFFER_PIN`, `TRADING_HALT_RISK`; soft overhang, ex-dividend, static-band chases) and UI copy.
- [x] Defensive `SignalJsonParser`: outermost balanced JSON, fences/prose, braces in strings, numeric strings, contract validation and human-readable retry errors.
- [x] Pipeline: market-data reuse/fetch, horizon-aware candidate selection, knowledge retrieval, previous-run context, one Ollama call with a corrective retry, unknown-ticker/thesis-less/hard-trap discard, resolved-position exclusion, the `DAY` static-band clamp and net-R:R gate, board-lot sizing, citation verification, server-side drift and drop classification, atomic persist, and `502` when nothing tradeable remains.
- [x] `ProbabilisticEdgeService`: shrunk empirical base rate (prior 0.42, 12 pseudo-observations, null under 60 bars) blended with barrier geometry, bounded tilts (stage, RS, VCP, breadth, regime, traps, dividend yield, conviction), clamp `[0.05, 0.95]`, verdict gates (`TRADE` / `SMALL_SIZE` / `WATCH_ONLY`), run-level cash posture and per-horizon hit rates in one pass.
- [x] Mandatory pre-mortem: the model's `bear_case` is kept when usable, otherwise a deterministic stop/resistance/probability fallback is written.
- [x] `MarketDirectionService` (five weighted pillars onto a 50 base, clamped 10–90; bearish regime override; unreported dials omitted) and `WaveTradePlanCalculator` (ideal buy / cut-loss / fee-paid break-even / target, chase ceiling, entry status, holding ladder, legal trim size).
- [x] `OrderTicketCalculator`: one ticket per pick from `BookSizingSnapshot` (risk budget, cash, heat room, position cap, 2% ADV, sector room, governor multipliers, slippage, execution guidance), settled-peso `NetRiskPhp`/`NetRewardPhp` with a whole-lot step-down loop that fits the risk budget (refusing `"cannot carry a {lot}-share lot"` when one lot is already too big), zero shares for `WATCH_ONLY`, and the **seven legal-pyramid rules** (above entry, break-even stop, ≥ +1R, under two adds, below target, 0.50x/0.25x risk, sector-name exemption). The `LiveDriftPolicy` multiplier is applied **after** the `[0.50, 1.50]` governor clamp, fed by the book's own `LiveDrift` snapshot.

### Learning loop
- [x] `LogisticModelTrainer`: L2 IRLS with a Gaussian-elimination solver over a per-trial **offset** (the structural prior), so the weights learn only the residual.
- [x] `MoneyManagerTrainingService`: trials replay the desk's own execution (tick-grid plan, the trade's own dating for fees, the +1R break-even ratchet, the +1.5R causal EMA20 trail, the causal index regime, gap-aware stop fills) on liquid names only, with a chronological 70/30 split that is purged and embargoed in **trading sessions**, train-only standardisation, sample weights `1/√(signals that date) × clamp(0.5 + 0.5·|R|, 0.5, 2)`, a λ scan on a **nested inner 80/20 split** (`SelectLambda`, no peeking at the held-out slice), a Kelly grid `[0.15, 0.35]`, and a promotion gate of ≥25 held-out trades, Brier **and** log-loss better than the prior, plus `policyExpectancyR > 0`. Lookback default is now five years (1820 calendar days).
- [x] `LiveDriftPolicy` (Domain, pure): `Classify(gradedPicks, realizedWinRate, expectedWinRate, rollingExpectancyR, baselineExpectancyR, previous)` → `STABLE` / `WARNING` / `DEGRADED` / `HALTED` with `MinimumGradedPicks = 15`, gaps of `max(20pp, 2·SE)` and `max(0.60R, 2·SE/√n)`, hysteresis on release, `MultiplierFor` 1.00 / 0.65 / 0.35 / 0.00 and a `Describe` warning printed into the ticket.
- [x] **The drift throttle is wired.** `SignalOutcomeService.EvaluateLiveDriftAsync(horizon)` compares the rolling window of the last 30 graded picks against the promoted record (`ValidationWinRate` / `ValidationExpectancyR`), persists `TrainedHorizonModel.LiveDrift` + `LiveDriftGradedPicks` when the verdict changes, and returns a `LiveDriftSnapshot`. `PortfolioService.GetBookSizingSnapshotAsync(ct, horizon)` evaluates it once per book and every `BookSizingSnapshot.For(ticker)` ticket carries it; the daily run, the terminal envelope and the research endpoint pass their horizon. A prior-priced book (no active model) and the horizon-less portfolio ticket stay `STABLE`.
- [x] `LearnedEdgeModel.FromActive` refuses any inactive row, so a `PRIOR_FALLBACK` can never price; a promoted fit adds at most ±6pp and rescales the Kelly stake.
- [x] Live calibration offset (≥20 graded picks, 20 pseudo-samples, ±10pp) and desk memory (realized record, sectors that paid/bled, recent stop-outs, ranked factors) computed from the stored ledger only.
- [x] Prompt feedback: `DESK_TRACK_RECORD_AND_LEARNED_EDGE` + `RECENT_STOP_OUTS`, with a rule that the record never overrides the server's levels, sizes, odds or verdicts.
- [x] Weekly refit in its own DI scope plus a background cold-boot refit; `NeedsBootstrap` is true only while a horizon is `UNTRAINED`, and a failed fetch only logs.
- [x] `GET /api/signals/model`, `POST /api/signals/train`, `POST /api/signals/train-all`, `GET /api/signals/desk-memory`.

### Paper book (blotter)
- [x] `PortfolioService` owns every cash transition: open (board-lot, tick, free-cash, position-cap and heat checks), raise stop, close at a fill, trim and pyramid merge. Each refusal is a `PortfolioRuleViolationException` → `400` naming the rule.
- [x] Mark-to-market from the last stored sessions with an honest `HasSession: false` fallback; barrier verdicts only after an observed session.
- [x] Exit ladder `STOP_BREACHED` → `TARGET_REACHED` → `MOVE_STOP_TO_BREAKEVEN` (+1R) → `TRAIL_STOP_EMA20` (+1.5R) → `TIME_STOP_DUE` → `HOLD`.
- [x] Legal pyramiding: one merged row, fee-paid average entry, summed cost, recomputed risk, `PyramidCount`, 0.50x/0.25x adds and five refusals.
- [x] Partial trims: whole board lots on both legs, proportional cost/risk into their own `CLOSED` slice, net cash credit, break-even ratchet on the remainder, and a server-computed `RecommendedTrimShares` that is always settlable.
- [x] Drawdown state (`PeakEquityPhp`, `RiskPosture`), sector exposure cards, alerts, and expectancy / profit factor / payoff ratio from the closed ledger.

### Research, replay and scorecard
- [x] `TickerResearchService`: live single-symbol chart or stored-session fallback, catalog membership, tick-valid plan (static-band clamped for `DAY`), the same edge assessment and ticket as the run, causal regime from the fetched PSEi bars, the same `WavePlan` and a held-position `PositionAdvice` (`averageCost`, optional `shares`).
- [x] `BacktestService`: prefix-only evaluation with `includeLiveForeignFlow: false` and session-scoped disclosures, the median turnover/active-day liquidity gate, multi-slot book (`MaxOpenPositions` 5, 6% heat, 2 names / 35% equity per sector), equity-based sizing with cash as a funding check, drawdown governor, board-lot slippage, break-even/EMA20 exit ladder, gap-open stop fills, **dated fees per trade**, the PSEi benchmark, alpha, CAGR, Sharpe, Calmar, total slippage and every trade.
- [x] `WalkForwardEdge`: the replay's own residual model, refitted every 60 sessions on already-resolved candidates, used only when it beats the neutral base rate on its own trades; it never writes `TrainedHorizonModels` and its acceptance is deliberately in-sample.
- [x] `SignalOutcomeService`: entry-fill gate, `UNFILLED` terminal rows, conservative same-bar tie to the stop, realized net R after per-leg fees, scorecard aggregation, live calibration offset and desk memory.
- [x] **Replay cost is linear in bars, not quadratic.** One causal EMA-20 series per ticker (`BuildEma20Series`, the same `ComputeEmaSeries` the live filter uses) instead of one EMA per bar, the index regime memoised per date, and the filter's trailing-20-session statistics computed in a single pass — the four-horizon benchmark went from 1,708.4 MB to ~1,402 MB allocated with identical output.
- [x] `GET /api/signals/scorecard`, `GET /api/signals/backtest`, `GET /api/research/catalog`, `GET /api/research/{query}`.

### Market data, DQR and knowledge
- [x] Official PSE Daily Quotation Report: deterministic parser (PDF/CSV/TXT/TSV, header mapping, accounting negatives, suspension flags, missing-marker columns) with two ingestion paths — live templates (`pse-dqr-live`) and operator upload (`pse-dqr-upload`, 25 MB, `400`/`404` on bad input).
- [x] Upload overlays foreign flow plus suspension disclosures only; breadth, macro dials, FX, realized vol and rotation survive, and unmatched tickers keep `null`.
- [x] Cross-asset dials (`^TNX` bps, `BZ=F`, `EPHE`) fetched concurrently, best-effort, `null` when stale — printed into the prompt's `CROSS-ASSET:` line.
- [x] SQLite RAG library: 8 built-in documents / 46 sections (front matter, `slug#section-n` references, content-hash re-indexing), mandatory-guardrail injection, BM25 + cosine RRF with horizon/sector/trap boosts, optional embeddings, Markdown/TXT/PDF upload behind the rights attestation, built-in delete protection (`409`).
- [x] **Feed health ledger.** `IFeedHealthRegistry` / `FeedHealthRegistry` (singleton, in memory) records one observation per answered request across six upstreams — Edge history, Edge disclosures, Yahoo charts, macro dials, the DQR and embeddings — with status **derived from counters** (so 58 concurrent downloads cannot be summarised by whichever finished last), run-scoped counters reset by `BeginRun()`, process-lifetime timestamps, and a 240-char last message. `GET /api/health/feeds` reports them plus the stored-session facts and the configuration that explains an `Unknown`, with `overallStatus` covering only the load-bearing three. It exists because `announcements/search.ax` answers `200` with "no records found": the trap pillar was inert and nothing said so.

- [x] **Per-company disclosure attribution.** Every screened candidate gets its own PSE Edge page (`companyDisclosures/search.ax?keyword={cmpy_id}`, `DisclosureCompanyFanoutLimit = 25`, 8-way, 10-min cached) merged into its rolling disclosure set **before** the trap check, so the hard traps fire on filings the market-wide table never attributed. `0` disables the pass. Live: 22–47 filings per named company vs 3 of 60 names from the market-wide fallback, whose month-name dates and form/report identifier cells are now parsed correctly too.

### API, compliance and operations
- [x] Full REST surface: signals (`latest`, `by-date`, `dates`, `ticker/{symbol}/history`, `scorecard`, `backtest`, `model`, `train`, `train-all`, `desk-memory`, `run-now`, `quotation-report`), research (`catalog`, `{symbol}` with horizon/`averageCost`/`shares`), portfolio (summary, settings, order-ticket, trades, stop, close, trim), knowledge (list, reindex, upload, delete), `/health` and `GET /api/health/feeds` (per-upstream feed ledger).
- [x] **The API serves the built terminal on the same origin.** `Startup/TerminalAssets.Resolve` finds a folder holding `index.html` (`WebRootPath` → `AppContext.BaseDirectory/wwwroot` → `<ContentRoot>/wwwroot`; `null` is the normal dev state), and `WebApplicationExtensions` then registers `UseDefaultFiles`, `UseStaticFiles` over that `PhysicalFileProvider` and a `MapFallback` for the shell. `.webmanifest` is mapped to `application/manifest+json` (the framework's map lacks it, and a `text/plain` manifest is ignored) and `TerminalAssets.CacheControlFor` is the one cache decision both the file pipeline and the fallback use — `/assets/*` `immutable`, everything else `no-cache`. The fallback refuses `/api`, `/health` and `/openapi` (`404` `ProblemDetails`, so a mistyped endpoint stays JSON) and refuses a non-GET (`405`); a dotted last segment matches neither the fallback nor a file and gets a bare `404`, so a missing asset is never a document. `TerminalAssetsTests` pins the resolution order, the reserved paths and the cache split. **Found by the packaged smoke test:** `/` is answered by the fallback, not by the file pipeline — endpoint routing selects `MapFallback` before static files run — so the shell served there needed its own `no-cache`; without it the browser heuristically cached the one document an installed app updates by re-fetching.
- [x] **Two content policies, chosen per response.** `SecurityHeadersMiddleware` picks at `OnStarting` from the response's content type: JSON keeps `default-src 'none'` (`ApiContentSecurityPolicy`), a `text/html` document gets `DocumentContentSecurityPolicy` (same-origin `script`/`style`/`font`/`img`/`connect`/`manifest`/`worker`, `style-src 'unsafe-inline'` only for Radix's inline overlay positioning, `frame-ancestors 'none'`). The install surface therefore costs the API nothing: an installed page is still one same-origin document under one policy.
- [x] RFC 7807 errors: `400` config/input/attestation/rule violation, `404` unknown session/document, `409` protected document, `409` a run or training job already in progress, `429` too many expensive requests (`Retry-After`), `499` client abort, `502` generation, `503` feed.
- [x] `ComplianceGuardMiddleware` (loopback-only in `PersonalLocal`, constant-time operator key on writes in `LicensedCommercial`, `/health` bypass) and `AllowedHosts` narrowed to loopback names.
- [x] **Bounded expensive work** — `DeskWorkGate` makes `run-now`/`run-all`/`train`/`train-all` mutually exclusive (`409`); four fixed one-hour policies answer `429` + `Retry-After`: `Expensive` (`Compliance:ExpensiveRequestsPerHour`, default 30, clamped 1–1000) on `run-now` plus `backtest`/`train`/`train-all`, `Session` (`SessionRequestsPerHour`, default 6, clamped 1–1000) on `run-all` because one call can price four horizons, `Upstream` (`ResearchRequestsPerHour`, default 120, clamped 1–10000) on `research/{symbol}`, and `Model` (`KnowledgeRequestsPerHour`, default 10, clamped 1–1000) on `knowledge/upload|reindex`. `UseRateLimiter()` runs after the compliance guard so a refused caller never burns budget; stored reads are uncapped. Verified live on `:5411` (`503, 503, 429`), `:5412` (concurrent `409`), `:5421` (research `503 → 429`, knowledge `200 → 429`) and `:5422` (`401 ×4 → 429`).
- [x] **`LicensedCommercial` reachable from the UI** — `lib/operatorKey.ts` + `VITE_OPERATOR_API_KEY` put `X-PseDesk-Key` on mutating requests only, and `Compliance:AllowedHosts` widens the host allowlist only when the licensed mode is declared.
- [x] First-run legal gate (`lib/legalConsent.ts` v2, `LegalDisclaimerGate`) plus `LICENSE`, `DISCLAIMER.md` (§7 single-reader rule), `PRIVACY.md`, `THIRD_PARTY_NOTICES.md`; non-solicitation copy across the prompt and the UI.
- [x] `RequestCancellationMiddleware` (499), caller-cancellation rethrow in the provider, and a one-macrotask deferral in the terminal that removes the common StrictMode abort.
- [x] Scheduler: weekdays 15:35 Asia/Manila, four horizons per session, weekly refit, cold-boot refit.

### Frontend
- [x] React 19 + TypeScript 7 + Vite 8 + Tailwind 4 shell with a typed API client (`ApiError`, ProblemDetails, abort signals, FormData uploads) and centralized formatters.
- [x] **Outfit is the UI typeface, vendored rather than CDN-linked** (`public/fonts/outfit-latin.woff2`, variable 100–900, OFL 1.1 + `OFL.txt`, preloaded in `index.html`, `--font-sans` in `index.css`, refreshed by `npm run fonts`; it replaced Google Sans Flex on 2026-11-26 at the operator's request, 32,228 vs 49,988 bytes). A page load still talks to nothing but the API; `₱` and `▲ ▼` come from the system font because the upstream Outfit cmap has no such glyphs (measured), and `→` sits outside the served `latin` range. `--font-mono` stays for tickers.
- [x] `Simple | Pro` view mode (persisted) and an automatic day/night palette (light 06:00–18:00, dark otherwise, no stored choice); Simple is a **list of trade signals** — one compact `MarketDirectionHero` call bar (traffic light, instruction, one sentence; gauge/reasons/sectors/trust line/tiles behind *Why this call*), then one `AdviceCardList` row per buyable pick (rank, verdict, buy/target/cut prices, entry chip) that **opens `TickerDetailDialog`** with the four-step plan, the server ticket, the odds, the desk-confidence line, the pre-mortem and the *Show the math* drawer. Pro's phone card opens the same dialog. The old top-three cards, the “show more” toggle, `RidingNowStrip` and the inline accordion are gone.
- [x] Pro keeps the dense `SignalTable`/`ProSignalCard` views, regime tiles, rotation strip, governor/slippage tiles, `RiskSizerBar`, verdict/drift badges and the Knowledge Base action.
- [x] `TickerDetailDialog` (thesis, plan, odds, factors, technicals, dividends, disclosures with trap badges, server-verified citations, rank history), `ResearchDialog` (buy plan vs "already holding it" with `HoldingVerdictCard`), `ScorecardDialog` (forward scorecard, dual-line benchmarked replay, `ModelTrainerPanel` with learned edge / desk memory and refit buttons).
- [x] `PortfolioDialog` (Book / Record a trade / Ledger / Settings; trim, pyramid badges, expectancy tiles, exposure gauges, guardrails drawer), `KnowledgeBaseDialog`, `QuotationReportImportButton`, `WelcomeSetupBanner`, `BeginnerGuideDialog`, `LegalDisclaimerGate`, `DropPanel`.
- [x] Responsive foundations: Radix `Dialog` as a bottom sheet below `sm` with a sticky header, card fallbacks for every wide table below `md`, pinned identifier column, scrolling tab rail, touch-sized controls, `100dvh` / `viewport-fit=cover` / `.pb-safe`, pre-paint theme colour and 16px mobile inputs.
- [x] **Scrollbars reveal on hover.** `.scroll-x` (horizontal rails) and `.scroll-y` (dialog sheets) reserve a 6px gutter but keep the thumb transparent until `:hover`/`:focus-visible` on a hover-capable pointer, then colour it `var(--color-line)`; `.no-scrollbar` chip rails stay bar-less and touch pointers keep the always-thin bar.
- [x] Zero-dependency SWR cache (`lib/queryCache.ts`, ref-counted abort, in-flight dedupe, prefix invalidation) plus idempotent preloaders; every reader paints cached data, then revalidates, and keeps the last payload behind an amber line when a refresh fails.
- [x] Lazy dialog chunks and pinned vendor chunks through a `manualChunks` **function** (Vite 8 / rolldown rejects the object form).
- [x] **Legibility and announcement layer.** Simple mode has a scoped type floor (`.simple-label` 12px, `.simple-note` 13px/1.55) applied across the advice card, order box, watch list and the plan-step grid; one `aria-live="polite"` region mounted from first render announces runs, results and failures; `Button` sets `aria-busy`; `run-now` renders an elapsed clock (`formatElapsedSeconds`) and a reduced-motion-aware indeterminate bar while it works.
- [x] **One type system, one colour ramp, one rhythm.** `index.css` defines a five-step scale with an **11px floor** (`--text-2xs`), role classes (`.type-eyebrow`, `.type-badge`, `.type-caption`, `.type-body`, `.type-lead`, `.type-title`, `.type-figure`), `ch`-based measure caps (`.measure` 62ch / `.measure-tight` 46ch / `.measure-wide` 78ch), a re-measured four-step `fg` ramp (17 / 8.4 / 5.9 / 4.8:1, AA in both themes) and one card/stack rhythm (`px-3.5 py-3` inner, `p-4 sm:p-5` panel, `gap-4`–`gap-5` sections). Wide tracking survives only on rubric labels; buttons, tabs and menu rows are sentence case.
- [x] **Header organization.** Two desktop rows at one 40px control height (identity + trading day + `My Trades` + the filled `Run` + `More ▾`; then the four horizon tabs + `Simple | Pro`), grouped overflow under *Learn*/*Tools*, a single-line tagline, and Simple-mode type on the segmented switches. The phone keeps its two thumb rows and the "Desk controls" sheet.
- [x] **A real brand mark.** `DeskLogo` draws three ascending PSE candlesticks in `currentColor` on the same tinted badge (36px phone / 44px desktop) in place of the placeholder `PS` monogram, and the identical geometry — `lib/deskMarkGeometry.ts`, five pinned invariants — is rasterised by `npm run icons` into `favicon.svg`, `favicon.ico` (16/32/48) and a full-bleed 180px `apple-touch-icon.png`, all three declared in `index.html`.
- [x] **Dependency-free icon generation.** `frontend/scripts/generate-icons.mjs` imports that geometry straight from the `.ts` module, supersamples the rounded rects, deflates the PNG scanlines with `node:zlib` and writes the ICO container by hand — three committed binaries that are reproducible byte-for-byte from one command, with no image library added. It now also emits the manifest set (`public/icons/icon-192.png`, `icon-512.png`, `icon-512-maskable.png`, the last drawn at `markScale: 0.72` so the trio stays inside the 80% safe circle).
- [x] **The terminal is installable.** `public/manifest.webmanifest` (name, short name, `standalone`, the automatic-palette colours, `theme-color`, the three icons with the maskable one flagged `purpose: "maskable"`) plus `public/sw.js`: the `psedesk-shell-v1` cache precaches `index.html`, `boot-theme.js`, the manifest, the icons and the font; network-first navigations that fall back to the cached shell; stale-while-revalidate for the rest, storing only `ok` `basic` non-JSON responses. `/api`, `/health` and `/openapi` are **never** cached — an offline launch opens the shell and every fetch fails visibly, because a cached quote would be a fabricated price. `SHELL_CACHE` is versioned, `activate` evicts the others, and `skipWaiting` + `clients.claim` hand a new build over on the next launch.
- [x] **An install affordance that cannot lie.** `lib/installApp.ts` keeps the decisions React-free and tested (`isStandaloneDisplay` reads either `display-mode` signal, `isIosDevice` includes the touch-capable `MacIntel` iPadOS agent, `describeInstallOffer` resolves `installed` → `prompt` → `ios-instructions` → `unavailable`, `shouldRegisterServiceWorker` demands a built bundle on a secure context with support). `TerminalHeader.useInstallOffer` parks `beforeinstallprompt` with `preventDefault()`, offers *Install app* from the *More* menu and the phone's *Desk controls* sheet, retires the control on `appinstalled`, and gives iOS Safari's Share → Add to Home Screen sentence instead of a button that cannot work. `main.tsx` registers `/sw.js` only where `shouldRegisterServiceWorker` says so, so a Vite dev server is never cached.
- [x] **The pre-paint palette is a file, not an inline script.** `public/boot-theme.js` (classic, blocking, in `<head>`) still lands the correct palette before the first frame and before the bundle, and because it is same-origin the served shell runs under a literal `script-src 'self'` with no hash pinned in the server.

### Tooling and documentation
- [x] `npm test` harness: `node --test "src/lib/__tests__/*.test.ts"` over the React-free `lib/` layer (no DOM, no dependencies).
- [x] **Golden snapshot harness (backend).** `SyntheticMarketFixture` (seeded synthetic tape, no network, no clock), `GoldenSnapshot` (approval-style compare against `tests/…/Application/Golden/*.json`, `PSEDESK_UPDATE_GOLDEN=1` records) and a `Skip`ped Release-only benchmark that prints elapsed time and allocations. It is the guard that let the performance pass touch every indicator without moving a desk number.
- [x] `.vscode/launch.json` + `tasks.json` (API launch/attach, Chrome, `Frontend: Vite dev server` with port recovery, full-stack compound, build/test tasks, `backend: free port 5236` and `frontend: free port 5173` — each SIGTERM, poll 6 s, SIGKILL escalation, then a real probe) and `frontend/.env.example`.
- [x] `.gitignore` audited (build/test output, NuGet caches, local secrets, SQLite + sidecars + `.bak`, Node/Vite, `.env` overrides, editor/OS noise, and the packaged output under `artifacts/`) with `git ls-files -i -c --exclude-standard` empty.
- [x] **`npm run package` — one command builds the app.** `frontend/scripts/package-app.mjs` runs the Vite build, `dotnet publish -c Release` and then stages `frontend/dist` into `<publish>/wwwroot`; `--self-contained` bundles the runtime and `--output` picks the folder (default `artifacts/psedesk`, gitignored). The result is a single folder holding the binary, the terminal, the knowledge library copy and (on first run) the SQLite book, so the app is started by executing the binary and removed by deleting the folder.
- [x] `README.md`, the three legal notices, `docs/audits/security_audit_report.md`, the six memory-bank files and `.clinerules/memory-bank.md`, with the sync rules recorded in `techContext.md`.

## Test inventory — 863 backend (862 executed + 1 skipped benchmark) + 120 frontend

Totals are the live `dotnet test` / `npm test` figures from the 2026-12-09 pass, over **62 backend test
files** and **14 frontend `.test.ts` files**. The per-suite rows below were written at the 2026-11-28
inventory (39 files); the suites added since then — `PricingRulesTests`,
`PseTradingSessionRulesTests`, `PseCorporateGroupCatalogTests`, `AccuracyReportServiceTests`,
`PromptEvalServiceTests`, `ScreenerServiceTests`, `PortfolioCorrelationServiceTests`,
`FundamentalValuationCalculatorTests`, `SignalOutcomeDiagnosisTests`, the Edge
fundamentals/insider/disclosure-body suites, `DailySignalSchedulerRetrainTests`,
`PseEdgeCompanyDirectoryTests`, `TerminalAssetsTests` and the frontend `installApp.test.ts` — are
counted in the totals and described in the pass sections above rather than re-tabulated here. Where a
row's count moved (parameterised rows added), the live figure is authoritative.

### Backend — `backend/tests/PseSignalDesk.Tests` (62 files)

| Layer | Suite | Cases |
| --- | --- | --- |
| Domain | `PseBoardLotServiceTests` — 15 tier/tick rows, bracket crossing, static band, plan repair, dated per-leg fees + commission floor, net R:R in pesos, break-even, EV, Quarter-Kelly, risk budget, gap fills, ADV, slippage | 78 |
| Domain | `LiveDriftPolicyTests` — standard errors, required gaps, multipliers, classification thresholds, hysteresis, `Describe` copy | 8 |
| Application | `QuantitativeFilterServiceTests` — indicators, stages, weighted score, mean+median liquidity floor, top-N cap, breadth, macro dials, rotation, disclosure trap wiring, the disclosure fan-out (equals the pre-trap candidate list; illiquid names and a zero limit yield none), point-in-time scoping, O(n) `ComputeEmaSeries` parity on every prefix, `IsAscendingByDate`, and the entry-geometry sleeve (chase penalty on DAY/WEEK/MONTH, YEAR exempt, pullback bonus above a rising 200D, no bonus below it) | 44 |
| Application | `BacktestGoldenTests` — the four-horizon replay serialised against checked-in snapshots (plus a `Skip`ped benchmark that only prints time/allocations) | 5 |
| Application | `QuantitativeFilterGoldenTests` — `EvaluateStock`'s metrics against a checked-in snapshot | 1 |
| Application | `OrderTicketCalculatorTests` — sizing, verdicts, governor band, drift multiplier (incl. `HALTED` → 0), lot step-down and the risk-budget refusal, heat/sector/cash caps, slippage, execution guidance, all seven pyramid rules | 31 |
| Application | `PortfolioServiceTests` — open/close/stop rules, pyramiding, trims, drawdown posture, exposure, alert dedupe, drift-throttled tickets | 29 |
| Application | `ProbabilisticEdgeServiceTests` — base rate, barrier geometry, tilts, clamps, verdict gates, hit rates, learned edge, calibration | 22 |
| Application | `PseDisclosureClassifierTests` — categories, hard/soft traps, priority order, copy | 20 |
| Application | `TickerResearchServiceTests` — live/stored paths, plan validity, `DAY` clamp, ticket/edge parity, regime, holding advice | 17 |
| Application | `SignalOutcomeServiceTests` — entry gate, `UNFILLED`, stop tie, net R, scorecard, calibration, live-drift verdict + persistence, desk memory, and the model-vs-quant ranking read (rho = 1 when the model follows the screen, rho = 0 with the model's top three out-earning the screen's, null when no quant rank is stored) | 22 |
| Application | `BacktestServiceTests` — prefix causality, book limits, governor, slippage, exits, benchmark metrics, walk-forward | 13 |
| Application | `WaveTradePlanCalculatorTests` — plan levels, chase ceiling, entry status, ladder, trim size | 12 |
| Application | `SignalPipelineServiceTests` — discards, gates, drift, drops, persistence, `502`, a rights offering that only the candidate's own company page names dropping it before the model; the quant rank and the engine provenance are persisted with the run | 13 |
| Application | `SignalJsonParserTests` — fences, prose, brace-in-string, numeric strings, contract failure, an echoed `rank`/`drift_status` ignored | 10 |
| Application | `LearnedEdgeModelTests` — activation gate, ±6pp tilt, Kelly rescale, probability clamp, the 14-column order (append-only), `dist_from_ema20_atr`/yield null handling, and a stored 12-key fit still pricing identically | 10 |
| Application | `SectorRotationServiceTests` — mapping, leaders/laggards, strength | 7 |
| Application | `MarketDirectionServiceTests` — pillar blend, clamp, bearish override, unreported dials | 6 |
| Application | `DailyQuotationImportServiceTests` — live/upload paths, overlays, unmatched tickers, size guard | 4 |
| Application | `MoneyManagerTrainingServiceTests` — promotion gate, purged split, inactive fallback, and the observable-coverage floor (a column observed in 4 of 140 training trades keeps weight `0` and stats `(0,1)` while a fully reported column keeps its fitted mean) | 4 |
| Infrastructure | `PseMarketDataProviderTests` — symbol normalisation, candle sanitation, zero-volume echoes, proxy fallback, FX staleness, macro dials, chart-cache reuse, `InvalidateCache`, distinct-constituent counting, ordered failure reasons, the seven Edge-fallback cases (delisted Yahoo symbol, peso-`VALUE` volume, duplicate sessions, both-feed diagnostic, a full session from Edge, short-series diagnostic, `EnablePseEdgeHistory = false`), and the four feed-ledger cases (empty disclosure page → degraded, Edge ok + Yahoo ok-with-skips, a 500 Edge chart → failed, one observation per name per run on a cached body), and the captured live disclosure row (a month-name announce date read as a date, the form/report numbers never read as subjects) | 34 |
| Infrastructure | `PseEdgeCompanyDisclosuresTests` — `cmpy_id` resolved through `autoComplete` and the `?keyword=` route (never a bare `search.ax` query), rolling-window filter, an undatable row dropped rather than back-dated, no company page → skip not failure, `500` → failed, limit 0 → zero requests, the cap honoured with distinct ids, ten-minute cache reuse | 8 |
| Infrastructure | `PseEdgeDividendsTests` — the live dividends table read end to end through the provider: the `COMMON` row kept and the `JFCPB` preferred rows ignored, every rate spelling (`Php 0.11`, `P0.133/Share`, `Php0.11733697`, bare `0.63`), `N/A`/property prose/percentage coupons dropped, a future ex-date excluded, one circular counted once with same-ex-date declarations summed, `no data.` → skip with a `null` yield, `500` → reported failure, `EnablePseEdgeDividends = false` making no dividend request, and the six-hour table cache reused across calls | 9 |
| Infrastructure | `MarketDataOptionsTests` — the binder's collection doubling reproduced and undone, order-preserving de-duplication, case-insensitive `DistinctNonBlank` | 4 |
| Infrastructure | `MarketDataCacheTests` — shared task under concurrency, no refetch inside the TTL, a failure is never served, TTL refetch, an abandoned caller cannot cancel, pre-cancelled does nothing, `Clear`, oldest-entry eviction, eviction safe against a concurrent `Clear()` | 9 |
| Infrastructure | `FeedHealthRegistryTests` — every source unknown on a fresh registry, success→ok, lone failure→failed, failure+success→degraded, explicit degraded observation, only-skips→degraded, skips don't degrade a producing feed, `BeginRun` clears run-scoped counters but keeps embeddings, timestamps survive a run, 500 concurrent records counted exactly, 240-char detail truncation | 10 |
| Infrastructure | `OllamaPromptBuilderTests` — horizon block, knowledge, feedback, cross-asset, desk memory, guardrails, the array-order ranking rule (no `rank`/`drift_status` in the contract) and both JSON schemas | 18 |
| Infrastructure | `OllamaSignalEngineTests` — stub `HttpMessageHandler` routed by the request body's `model`: a fast-model `404` keeps the ranking, one `404` per engine across two horizons (latch), a ranking `404` still surfaces as `SignalGenerationException`, a blank fast model makes zero fast calls; plus the schema `format` + sampling options, `think` forwarding, the schema-`400` → JSON-mode fallback (latched), and the prompt fingerprint / token usage | 8 |
| Infrastructure | `SqliteKnowledgeServiceTests` — reindex idempotency, guardrail retrieval, delete protection, search boosts | 8 |
| Infrastructure | `KnowledgeDocumentParserTests` — chunking, section refs, content hash | 6 |
| Infrastructure | `PseDailyQuotationParserTests` — header mapping, negatives, suspension, missing markers | 6 |
| Infrastructure | `DailySignalSchedulerRetrainTests` — weekday/hour trigger, per-horizon retrain, scope isolation | 5 |
| WebApi | `ComplianceGuardMiddlewareTests` — loopback gate, operator key (constant time), `/health` bypass, licensed passthrough | 18 |
| WebApi | `DeskWorkGateTests` — idle gate admits, second caller refused while held, release makes it reusable, exactly one of eight concurrent racers wins, unmatched `Exit()` throws | 4 |
| WebApi | `SignalsControllerRateLimitTests` — the four expensive actions carry `DeskRateLimitPolicies.Expensive` (reflection), five stored reads carry none | 9 |
| WebApi | `RequestCancellationMiddlewareTests` — 499 on abort, no write after cancellation | 4 |
| WebApi | `KnowledgeControllerTests` — upload attestation, protected-delete mapping | 2 |
| WebApi | `FeedHealthControllerTests` — overall status ignores the best-effort feeds, `Failed` on dead Edge history, `Unknown` before the first fetch, an empty store, an unreadable store (200 + no path leaked), configuration reported without the API key | 6 |

### Frontend — `frontend/src/lib/__tests__` (14 files, React-free)

| File | Covers | Cases |
| --- | --- | --- |
| `plainAdvice.test.ts` | `plainAdvice` / `plainStatus` / `describeSignalRow` / formatter copy for every plan, verdict, scorecard and backtest field, plus the "not advice" wording | 48 |
| `shortcuts.test.ts` | every documented action bound exactly once, horizon/letter casing, modifiers and typing suppressed, dialog rule, Escape documented but unwired, structural typing targets, the retired `L` theme key | 11 |
| `operatorKey.test.ts` | the `X-PseDesk-Key` fragment: every mutating verb carries it, no safe verb ever does, method case/padding normalised, blank key adds nothing, the value is trimmed, the header name matches `ComplianceOptions.OperatorKeyHeaderName` | 9 |
| `queryCache.test.ts` | cache read/write, ref-counted abort, in-flight dedupe, prefix invalidation, failed-refresh retention | 8 |
| `accuracyLabels.test.ts` | the readiness book read plainly: every gate named and explained in both view modes, `PENDING` never a pass, `UNPROVEN` vs failing, an ungraded market call never scoring zero, the benchmark sentence agreeing with the gates | 6 |
| `formatters.test.ts` | unit is never dropped (₱ / % / `: 1`), unreported renders `—` and never `0`, direction glyph for toned deltas, elapsed-clock formatting | 6 |
| `legalConsent.test.ts` | first-run gate, versioned acceptance, stale notice, review clears flag, throwing storage, notice content (incl. the single-reader card) | 6 |
| `deskMark.test.ts` | the brand mark as geometry: three candles, strictly ascending bodies and wicks, every shape inside the 32-unit tile with the trio centred, neighbouring bodies never closer than 2 units, exactly one full-strength candle | 5 |
| `howToRead.test.ts` | the first-visit strip's dismissal flag: default shown, stored dismissal, re-show, storage failures tolerated | 5 |
| `installApp.test.ts` | installability without a DOM: `display-mode` (either signal), the four-way offer resolution (`installed` → `prompt` → `ios-instructions` → `unavailable`), iOS from the user agent **and** the touch-capable `MacIntel` iPadOS agent, and registration only from a built bundle on a secure, supporting browser | 4 |
| `institutionalAdvice.test.ts` | the Pro helpers: valuation summary with its period and USD note, insider buying/selling/empty copy, a multi-day foreign-flow streak and the missing-DQR case, macro-event countdown for today/tomorrow/later | 4 |
| `screenerFilters.test.ts` | the screener presets (quality value, insider buying, foreign accumulation, high yield, stage-2 leaders), nulls last under either sort direction, search and notes toggles, signed comparison labels | 3 |
| `signalTableSort.test.ts` | the default filter keeps server rank order without mutating its input, the verdict filter isolates `TRADE` / `SMALL_SIZE` / `WATCH_ONLY`, numeric keys keep null metrics last | 3 |
| `theme.test.ts` | the automatic palette: light on `[06:00, 18:00)`, dark at both edges and overnight, and the timer landing on the next 06:00/18:00 boundary | 2 |

## Remaining

### Desk redesign — Step 1 done, Steps 2–6 open (2026-12-08)

- [x] **Step 1 — measurement & feeds.** Pricing-rule stamps, independent-bet sample gates, and market-direction grading on the stored benchmark return (see the section at the top). Live ledger now reads 0 current-rule endorsed picks and names its 97 legacy rows.
- [ ] **Step 2 — backtest experiment.** Compare uncapped trailing exits against the current 2:1 ATR boxes, pullback vs breakout entries, and a top-K-conditioned `MoneyManagerTrainingService.BuildTrials`, on the stored tape; record the winner by expectancy *and* by independent bets, not by rows.
- [ ] **Step 3 — calibration + LLM quant-rank/veto.** Use the newly trustworthy scorecard as the calibration target and verify any LLM ranking/veto change through `POST /api/signals/eval-llm` (persisted before it answers).
- [ ] **Steps 4–6** — geometry/probability changes, then the terminal surfaces for whatever Step 2 proves.
- [ ] **Backfill note:** `IndexReturn1dPct` only fills from the next live fetch onward; snapshots fetched before 2026-12-08 keep a null return and stay unresolved in market-direction grading (by design — no fabricated flat tape).

### Accuracy pillars — remainder (next up)

- [ ] **Show the drift verdict in the UI.** The throttle changes sizing and prints `LiveDriftPolicy.Describe` into the ticket warnings, but no DTO surfaces `LiveDriftStatus` itself, so the Signals/Portfolio pages cannot show a badge or a "halved until the book recovers" explanation. An additive `liveDrift` field on the ticket/book payloads plus a `types/signals.ts` union is the cheap next step.
- [ ] **Pillar 1 remainder** — `CorporateActionAdjuster` (`events=div,split` + `adjclose`; adjusted history for indicators and barriers, raw prices for levels), listing/delisting dates in `PseTickerInfo` for a point-in-time universe, and retention of the macro series (`^TNX`, `PHP=X`) instead of overwrite.
- [ ] **Pillar 2 remainder** — `TrainedHorizonModel.FeatureKeysJson` (+ loader refusal on schema mismatch) so a book cannot price a feature vector it was not trained on.
- [ ] **Pillar 5 remainder** — `InvalidationFirstPlanBuilder`, pipeline inversion (invalidation before target), `TradeExitLadderPolicy` as the single ladder, `OllamaTopPick` audit-only fields.
- [ ] **Pillar 4 remainder** — real walk-forward folds (disjoint rolling windows + fold report); today the replay refits one rolling model.
- [ ] **Frontend + docs** — mirror new server fields in `types/signals.ts` / `plainAdvice.ts`, extend `PseDisclosureClassifier` categories, and keep the README/memory-bank counts in sync (now **690 executed + 1 skipped = 691 / 104**; the README no longer prints a stale count — see `docs/audits/audit_report.md` A-05). `signalsApi.orderTicket` still has no caller and no `horizon` argument, so the manual sizing endpoint stays unthrottled by design.

### Data truth — the 2026-11-26 assessment, slices 3–4 (next up)

The audit behind slice 1 found seven data sources and one LLM, and the failure mode that mattered was **silence, not loudness**. Slices 1 (the feed ledger) and 2 (per-company disclosure attribution) are done — see their sections at the top; these are the rest, in the order they should ship.

- [x] **Slice 2 — restore the disclosure/trap pillar.** `PseEdgeDisclosureSource` resolves `ticker → cmpy_id` through the existing `PseEdgeSymbolSearchUrl` and fetches **one page per screened candidate** (`companyDisclosures/search.ax?keyword={cmpy_id}`, ≤25/run, 8-way, 10-min cached), so attribution is correct by construction instead of guessed from a market-wide headline table. `DisclosureCompanyFanoutLimit = 25` is the setting; `0` is the rollback. The market-wide scrape stays as the fallback, and the same probe fixed it too (month-name announce dates, form/report identifier cells). Live: 22–47 filings per named company vs **3 of 60** names from the fallback. The planned `companyPage/companyDisclosures.do?cmpy_id=` route was probed and is **404** — it was never shipped.
- [ ] **Slice 3 — surface the degradation in the run itself.** When disclosures answer but attribute nothing, emit the existing `SignalDtos.Warnings` line "trap flags are unenforced this session"; flag an index-proxy fallback the same way. The ledger reports it after the fact; this puts it on the screen the picks are read from.
- [~] **Slice 4 — measure the model.** **Shipped (2026-11-26, LLM pass):** `20261126124346_AddSignalRankingProvenance` (`SignalItems.QuantPreScore`/`QuantRank`, 12 run-provenance columns incl. `PromptHash`), `OllamaGenerationMetadata` on the engine seam, `SignalRunDto.ModelProvenance`, `SignalItemDto.QuantPreScore`/`QuantRank`, and `SignalScorecardDto.RankingQuality` (mean Spearman rho model-vs-screen + each side's top-three win rate / mean R). The ranking call is also no longer a bare JSON-mode chat: schema `format`, `seed`, `num_ctx`, `num_predict`, `top_p`, optional `think`, and the dead `rank`/`drift_status`/`previous_rank` fields are gone. **Still open:** opt-in prompt archive (`Signals:ArchivePrompts`, default false) + `POST /api/signals/eval-prompt-replay` behind the existing `Expensive` policy — deliberately deferred until a graded sample exists to replay against.
- [x] **Refit + observable coverage (2026-11-28 refit).** `POST /api/signals/train-all` ran against the real store: all four books now carry 14 weights, every held-out Brier improved, the stale pre-gate `MONTH` row (`0.25016`) is replaced, and `MONTH` is now honestly `PRIOR_FALLBACK`. `MoneyManagerTrainingService.MinimumFeatureObservations = 25` makes a thinly-observed factor weightless (neutral mean, unit scale, zero weight, zeroed design column), which is why the dividend-yield column is inert until the training slice reaches December 2025 — see the top section and `systemPatterns.md`.
- [ ] **±12pp tilt widening — decided: not shipped (2026-11-28).** Only `YEAR` is `LEARNED` and its raw held-out expectancy is `−0.0271R`; widening a bound that three of four books cannot use would be manufacturing confidence. Revisit when more than one book clears the funded-policy expectancy gate with positive expectancy.
- [ ] **Deliberately deferred:** `CorporateActionAdjuster` (unadjusted prices mean a split distorts ATR, RS63 and every barrier; the Edge dividends table publishes **cash only** — every row across the catalog is `Type of Dividend = Cash` and MAC's 21% stock dividend is absent — so no split ratio may be inferred from it), embedding access (`/api/embed` answers `401` for this key, so retrieval is lexical), and the DQR staying manual-only. (The F-03 prompt-fencing patch once listed here **has since landed**: `<untrusted_data>` fencing with delimiter escaping in `OllamaPromptBuilder.cs:747-754` — see `docs/audits/audit_report.md` §4.)

### UI/UX follow-ups (2026-11-26 legibility pass)

- [ ] Real browser **and screen-reader** pass (VoiceOver / NVDA) over Simple and Pro from 320px to 2560px; the repo has no DOM test harness, so announcement behaviour is reasoned, not observed.
- [ ] **Validate the up/down colour convention with 3–5 PH retail readers** before any further colour work (several Philippine broker apps use red-up/green-down). Record the outcome in `productContext.md`; the `▲/▼` glyph shipped as the interim redundancy.
- [x] ~~Put the remaining Simple surfaces on the same type floor~~ — the 2026-11-26 typography pass made the floor **global**: `--text-2xs` (11px) is the smallest size in the app and no `text-[8px]`/`[9px]`/`[10px]` survives, so `MarketDirectionHero`'s drawer copy, `DropPanel` and `WelcomeSetupBanner` inherit it without per-surface classes.
- [ ] A **pixel** check of that ramp in a real browser (dark + light, Simple + Pro, 320 → 2560) — the pass was verified through the emitted CSS and the grep inventory, not screenshots; headless Chrome hangs on the seeded app in this environment.
- [ ] Optional: a `GET /api/signals/run-status` read so a mid-run reload attaches to the in-flight run instead of starting a second one — needs a `systemPatterns.md` decision first because it adds a run-state resource.
- [x] ~~**Install surface is still missing**~~ — **landed 2026-12-09.** `public/manifest.webmanifest` carries the 192/512 + maskable icons (`npm run icons`), `public/sw.js` caches the shell only, and the *More* menu / phone sheet offer *Install app*; the API serves the bundle so the installed page is same-origin. Still open from that thread: an `og:image` for link previews (the desk is loopback-only, so a share card has no reader) and a **real browser + device install/offline-relaunch pass**, which no harness in this repo can run.
- [~] **Remaining breakpoint + assistive pass** — the 2026-11-26 responsive pass now *covers* 320px and 2560px in CSS (new `xs`/`3xl`/`4xl` stops, `.shell` clamp gutters, container queries, `.tap`, `.scroll-x`), but only 390 (iframe), 768, 1024, 1280 and 1440-Pro were ever captured in a real browser. Still open: a visual capture at 320 and 2560, and the VoiceOver/NVDA run (never attempted — no DOM harness exists).
- [ ] **Phase 2 — page-body hierarchy** (decision deferred until the header is seen in a browser): a visual weight ladder so the market-call hero outranks the "Nothing changed" strip, and deleting the duplicated empty-state copy in `DropPanel`. The shared section-header shape is done — `AdviceCardList`, `SignalTable`, `DropPanel` and `RegimeStrip` all use `.type-eyebrow` + `.type-title` at `px-4 py-3` / `p-4 sm:p-5`.

### Performance pass — follow-ups

- [ ] Invalidate the download cache from the other manual entry points if a warm body ever proves stale there (`DailyQuotationImportService`, `POST /api/signals/train-all`); the daily run, research and replay deliberately reuse it.
- [ ] Confirm the Edge pagination split against a real outage — first page fatal, extra pages logged and skipped.
- [ ] Re-run the benchmark only in `Release`; `Debug` timings on this laptop are noise.
- [ ] Raise `MarketDataCache.DefaultMaxEntries` if the tracked universe grows far beyond the 64 names in `PseTickerCatalog`.

### Security remediation (`docs/audits/audit_report.md`, 2026-11-30 — supersedes the 2026-11-26 numbering)

- **Current state (verified 2026-11-30, after both remediation passes).** All fifteen findings in `docs/audits/security_audit_report.md` are accounted for — 12 fully closed (F-02 … F-08, F-10, F-11, F-13, F-14, F-15) and 3 in part (F-01, F-09, F-12) — with none open, and every finding (A-01 … A-14) in `docs/audits/audit_report.md` §3 is fixed. The per-finding table with file:line evidence is `docs/audits/audit_report.md` §4; the old report is kept only as history, under a "superseded 2026-11-30" banner.
- **Fixed — A-01 (High).** Unbounded `decimal` prices and capital: `GET /api/portfolio/order-ticket?entry=<decimal.MaxValue>` answered `500` (`OverflowException` in `NormalizeTradePlan`) and `PUT /api/portfolio/settings` with `startingCapitalPhp = decimal.MaxValue` was **persisted**, after which every ordinary ticket `500`d. Now: `PortfolioService.NormalizeOrderPlan` rejects an entry that is not `IsTradablePrice` and any stop/target above `MaximumTradablePrice`; `MaximumStartingCapitalPhp = 1_000_000_000` bounds capital **and** cash; `AboveTradableCeiling` bounds the stop/exit/trim legs (they used to settle at PHP 0); `NormalizeTradePlan` checks the band *before* adding a tick and asserts `target > entry`; `OrderTicketCalculator` uses `ScaleOrZero`/`SharesAffordable` so no equity figure can throw. Six regression tests + a live re-run; see *A-01 fix verification* at the top of this file.
- **Fixed — A-04 / A-05 / A-09.** The `eval-llm` row is in the README API table; README test counts (`691`/`690`, frontend `104`), `MaxSnippets` (10) and the nine macro dials are correct; `NormalizeTradePlan`'s nudge loop can no longer stall silently.
- **Fixed — A-02 / A-03.** `SecurityHeadersMiddleware` (five headers via `Response.OnStarting`), `UseHsts()` outside Development and `AddServerHeader = false`; `LicensedCommercial` now keys reads by default through `Compliance:RequireOperatorKeyOnReads` (`bool?`, unset = keyed when licensed), with `OPTIONS` and `/health` exempt. The terminal sends the key on reads once `VITE_OPERATOR_API_KEY` is set.
- **Fixed — low/info.** A-06 non-backtracking regexes; A-07 an 8 MB `MaxResponseContentBufferSize`; A-08 the "never front a `PersonalLocal` API with a proxy" caveat in `README.md`/`PRIVACY.md`; A-10 all six band edges checked; A-11 `MovableHolidayYears` + a next-year coverage test; A-12 `Directory.Build.props` + five committed `packages.lock.json` (`restore --locked-mode` green); A-13 the book is `0600` before SQLite opens it; A-14 a `400` shape gate before the research fan-out.
- **Free text.** Research-note fields are now bounded (title ≤ 160, body ≤ 4000, KPI ≤ 240, source ≤ 160), as are macro titles, ticker symbols and uploads; `PortfolioTrades.Notes` is still unfiltered and remains the DPA/PII ingress point to fix next.
- **Auth unchanged.** There is still no user identity: the loopback refusal, the cross-site write guard and the per-caller operator-key lockout cover drive-by writes and key guessing, but the key is a single-operator convenience (a bundle-shipped key is readable by anyone who loads the page). Keep the desk on `127.0.0.1` and treat `LicensedCommercial` as "one trusted operator behind their own network boundary", not as multi-user identity.

### Live verification (needs network + `OLLAMA_API_KEY`)

- [ ] `POST /api/signals/run-now` × four horizons, twice, to exercise drift and drop categories.
- [ ] `POST /api/signals/quotation-report` against a stored session (`foreignFlowSource`, suspension trap).
- [ ] `POST /api/signals/train-all` → four books `LEARNED`, then a second call → `skipped: every horizon already carries a fitted model`.
- [ ] `GET /api/signals/backtest?horizon=WEEK` once `PSEI.PS` returns ≥200 bars.
- [ ] Ticket parity: `SignalItemDto.orderTicket` = `/api/research/{ticker}` = `/api/portfolio/order-ticket`.
- [ ] Real browser pass, Simple and Pro, 320 → 2560px (no component suite exists).

### Product tuning (policy defaults, not fitted)

- [ ] Direction pillars 20/14/8/6/6, 60/45 thresholds, 1.25 chase floor (2.0 on `DAY`).
- [ ] `+1R` break-even / `+1.5R` trail and the 5%/10% ladder — currently duplicated in training, replay and wave plans.
- [ ] Governor `[0.50, 1.50]`, 2% Kelly reference, 6% heat, 2 names / 35% sector, λ = 25, `EV > 0` on a thin tape.
- [ ] Calibration prior 0.42 / 12 pseudo-observations / ±10pp clamp after ≥30 graded picks.
- [ ] Slippage model (`2 × tick / price` + √impact, ≤ 1.5%) against real fills.
- [ ] Optional: horizon-specific net-R:R and EV minima beyond the current uniform 2.0 floor.

### UI / device

- [ ] Manual iOS Safari + Android Chrome pass (sheet dismissal, safe areas, 16px inputs, chart legibility).
- [ ] Decide whether a component/DOM harness (jsdom + Testing Library) is worth the dependency; today `lib/` is the only tested surface.
- [ ] A lint/format step is still absent (no ESLint/Prettier config).

### Docs

- [ ] Keep the sync rules in `techContext.md` current; refresh `README.md` counts only from real command output.

## Known issues and limitations

- **Fundamentals enrichment can fail on a unique-index collision (open, intermittent).** Seen once, on
  2026-12-11, during a live `run-all`: `SQLite Error 19: 'UNIQUE constraint failed:
  StockFundamentalSnapshots.Ticker, StockFundamentalSnapshots.AsOfDate'` out of
  `SignalRepository.SaveFundamentalsAsync`. It never blocks a book — `SignalPipelineService` catches it and
  falls back to stored snapshots with a warning — but that session's fundamentals are then not refreshed. The
  second run on the same database logged no occurrence, so the cause is unproven; the two candidates are a
  duplicate `(Ticker, AsOfDate)` pair inside one incoming list, or an existing row the existence query missed
  (case/whitespace or date-representation mismatch). Do not "fix" it by swallowing the exception: find which.

- **The drift verdict is invisible in the UI.** Sizing changes and the ticket carries the `Describe` warning, but no DTO exposes `LiveDriftStatus`, so the pages cannot badge it.
- **Trailing dividend yield is now live, with an upstream ceiling.** `PseEdgeDividendSource` reads the exchange's own per-company dividends table and the yield reaches `StockDailyMetric.TrailingDividendYieldPct` (verified live 2026-11-28: JFC 5.55/share 3.78%, GLO 100.00 7.78%, TEL 92.00 9.78%, MAC 0.11, SCC `null`). Limits that must not be papered over: coverage is uneven (SCC/PXP answer `no data.`, `PHEN` has no Edge company page), the table lists **cash only** (property dividends print as prose, stock dividends are not published at all), no pagination exists (`pageNo` is inert), and — measured 2026-11-28 — **its history is only about one year** (oldest ex-date seen `Dec 5 2025`), so no session before December 2025 can have a trailing dividend. A name with no row reports `null` (UI `—`), never 0%. The 4.5% cash-yield sleeve threshold is still a product default, not a fitted number.
- **The learned book is one of four, and the dividend weight is honestly zero.** After the 2026-11-28 refit only `YEAR` is `LEARNED`; `DAY`/`WEEK`/`MONTH` are `PRIOR_FALLBACK` because the funded-policy expectancy gate fails (their held-out Brier still improved, to `0.2235` / `0.2352` / `0.2415`). `trailing_dividend_yield_pct` carries weight `0` and neutral stats on all four books: the exchange's ~1-year dividend history does not reach the 70% training slice (which ends `2025-03-03`), and `MinimumFeatureObservations = 25` now makes that structural rather than accidental. The column starts pricing once the training slice itself reaches December 2025.
- **The live disclosure pillar currently yields nothing.** `edge.pse.com.ph/announcements/search.ax` answers `200` with a "no records found" page (2.4 KB) and `companyDisclosures/search.ax` returns rows with **no company column** (filing type, timestamp, form, reference only), so `AttributeFilings` cannot attach a headline to a ticker. The code path and its tests are intact; the upstream layout changed. Fixing it means reading a per-company disclosure listing (or the filing's own company id) rather than the market-wide table.
- **Edge history stops where the exchange stops printing.** `VLL` (newest bar 2026-06-01), `RRHI` (2026-07-10) and `VREIT` (2026-06-01) have no recent Edge sessions and are skipped honestly (`no live daily series … PSE Edge: 160 bar(s), newest 2026-06-01.`); `RCB` lags one session. Expect those names missing from a session until the exchange resumes them.
- **The drift read costs one full ledger pass.** `EvaluateLiveDriftAsync` loads the horizon's runs *with* their items on every book build (so `GET /api/signals/latest` pays for it too) and writes only when the verdict or the graded count changed. That is one query per book, not per ticket, but it is the expensive part of a list render; a `LIMIT 30` projection over graded rows is the obvious next optimisation.
- **Prices are unadjusted.** History is raw OHLC; a split inside a lookback still distorts ATR/RS/barriers until `CorporateActionAdjuster` lands. The Edge dividends feed cannot help: it publishes cash rows only, so a stock dividend (MAC's 21%) has no ratio to read anywhere on it.
- **Unverified live feeds.** Yahoo no longer serves PSE equities at all (every `{TICKER}.PS` → `404`, `PSEI.PS` → a sparse legacy series plus a live price), so the PSE tape now comes from PSE Edge daily history, which **is** verified end-to-end here (283 real bars per ticker, proxy index, `GET /api/research/JFC` `200`). Still unobserved live: anything past the LLM step (`OLLAMA_API_KEY` unset), the DQR live templates and the replay's PSEi benchmark (the index has no Edge series either). By design a failure is a `503`, never synthetic data.
- **The `MarketDataOptions` lists are additive.** `ConfigurationBinder` appends a bound section to the collection the class already initialized, so `appsettings.json` entries *extend* the code defaults and cannot remove one. `MarketDataOptions.Normalize()` (applied in `Program.cs` and again in the provider constructor) makes that harmless by de-duplicating, which is why the shipped file can keep listing the same 12 heavyweights the class already declares.
- **No UI automation.** Responsiveness and the Simple/Pro switch are verified by reading code and by `tsc`, not by a test.
- **Deliberately in-sample walk-forward.** `WalkForwardEdge` accepts its residual model by comparing it to the base rate on its own trades; it is a replay aid, not a validated out-of-sample result — and it never writes `TrainedHorizonModels`.
- **Bootstrap success path unobserved.** Only the failure branch (`cold-boot refit skipped: every horizon already carries a fitted model`) has been seen. A promoted book has been produced — `POST /api/signals/train-all` on 2026-11-28 promoted `YEAR` — but never by the scheduler's own cold-boot branch.
- **SQLite decimals.** Amounts are `decimal` and read back through SQLite's `TEXT` provider; the desk treats values as advisory and rounds at the board lot.
- **Calendar, not exchange calendar.** The scheduler fires on weekdays 15:35 Asia/Manila and does not know PSE holidays.
- **Thin books start on the prior.** Below 25 held-out trades (training) or 20 graded picks (calibration) the desk prices off the structural prior with small tilts, so a fresh database reports `PRIOR_FALLBACK`.
- **Retrieval degrades silently by design.** No embeddings key, an embeddings failure or a BM25-only fallback all still retrieve through guardrails rather than erroring. As of 2026-11-26 `POST /api/embed` answers `401 unauthorized` for every model name with the project's key, so this deployment is lexical-only until the account has embed access.
- **Ollama Cloud model names are account-scoped, not free text.** `GET /api/tags` listed 25 chat models on 2026-11-26; anything else answers `404 "model … not found"`. Check the catalogue before trusting a name: the shipped fast model was `qwen3.5:4b`, which had never existed there. The engine now switches an unknown fast model off after one warning, but a wrong **ranking** model still fails the run with `502` (correctly — that run has no book).
- **Ladder duplication.** The break-even/trail ladder lives in three services; a change must be applied in all three (training, replay, wave plans).
- **Replay/training cost.** Both refetch long lookbacks for the liquid universe per call; the chart cache now absorbs the *repeat* requests (the four horizons of a session, research, a second refit within ten minutes), but a cold `train-all` on a fresh process is still the slowest operation in the app. The indicator work is linear in bars now, so what remains is upstream latency, not arithmetic.
- **The download cache is per process.** It lives in memory, so a restart is cold and two API processes would each download their own copies; there is no on-disk cache and no cross-process invalidation.
- **A failed extra Edge page is now silent.** `FetchDisclosuresAsync` still fails the run when the announcements page itself fails, but a failed second/third page is logged and skipped (the old `throwOnFailure` flag is gone). The suite pins the split; a real Edge outage has never been observed here.

- **An orphaned API host can hang while holding both loopback sockets.** A debuggee apphost whose debug session died can sit at PPID 1 accepting TCP but answering nothing (`GET /health` times out with 0 bytes), and it does **not** exit on SIGTERM — graceful shutdown waits on work that never completes. `kill -9` is the only reliable release; `backend: free port 5236` now does that automatically after a 6 s grace. The cause of the hang itself has never been captured (no dump taken), so treat it as "recover and relaunch", not "fixed".

## Verification log (newest first, observed output)

**2026-12-01 — eighth pass, reliability re-check after the remediation (re-verification only, no code change).**

```
cd /Users/froilanbanaticla/Projects/PSEDesk
dotnet test backend/PseSignalDesk.slnx
  -> Passed! - Failed: 0, Passed: 721, Skipped: 1, Total: 722 (net10.0), 9 s, exit 0
cd frontend && npm test
  -> tests 104 / pass 104 / fail 0, exit 0
cd frontend && npm run build
  -> tsc --noEmit + vite build, exit 0 (index 97.77 kB / vendor-radix 118.02 kB / vendor-react 206.75 kB)
sqlite3 -readonly backend/src/PseSignalDesk.WebApi/pse_signals.db
  -> SignalRuns 7 rows: 2026-11-25 x4 (DAY/WEEK/MONTH/YEAR, ModelRetryCount 0),
                          2026-11-27 x3 (WEEK/MONTH/YEAR, ModelRetryCount 1)
  -> SignalItems 67 picks: SMALL_SIZE 18, TRADE 0, WATCH_ONLY 49
  -> OutcomeStatus: OPEN 62, LOSS_STOP 5 (avg RealizedNetR -1.0)
  -> DailyMarketSnapshots: 2026-11-25 + 2026-11-27 both BEARISH, PseiClose/Sma50/Sma200 0.0,
     NetForeignFlowPhp NULL, breadth above SMA200 10.0% then 8.3%
  -> stored WinProbability unchanged (PNB MONTH 0.4883, ICT YEAR 0.5241) => pre-fix, un-shrunk values
```

**2026-11-26 — fast-model fix (448 → 452; +4 executed rows).**

```
cd backend && dotnet build PseSignalDesk.slnx --nologo
  -> Build succeeded. 0 Warning(s) 0 Error(s)
cd backend && dotnet test PseSignalDesk.slnx --nologo
  -> Passed! - Failed: 0, Passed: 451, Skipped: 1, Total: 452 (net10.0), exit 0
dotnet test --filter FullyQualifiedName~OllamaSignalEngineTests
  -> Passed! 4/4 (86 ms)
curl -H "Authorization: Bearer <user-secret>" https://ollama.com/api/tags
  -> 200, 25 models (deepseek-v4.1-flash, glm-5.3-flash, mimo-v2.6-flash, ... no qwen3.5:4b)
curl POST https://ollama.com/api/chat  model=qwen3.5:4b
  -> 404 {"error": "model 'qwen3.5:4b' not found. Try glm-5.3-flash:cloud."}
curl POST https://ollama.com/api/chat  model=glm-5.3-flash   (the real fast-extraction prompt)
  -> 200 {"message":{"content":"{\"summary\": \"In a BULLISH regime, ICT shows the cleanest
      structure: STAGE_2 uptrend, +1.25% on 1.40x volume ...", \"trap_flags\": [...]}"}}
curl POST https://ollama.com/api/embed  model=nomic-embed-text
  -> 401 {"error": "unauthorized"}   (same for nomic-embed-text:latest and glm-5.3-flash)
```

**2026-11-26 — Yahoo-delisting pass (440 → 448; Edge history fallback + a cache race, +8 executed rows).**

```
cd backend && dotnet build PseSignalDesk.slnx --nologo
  -> Build succeeded. 0 Warning(s) 0 Error(s)
cd backend && dotnet test PseSignalDesk.slnx --nologo
  -> Passed! - Failed: 0, Passed: 447, Skipped: 1, Total: 448 (net10.0), exit 0
dotnet test --list-tests -> 448 rows (PseMarketDataProviderTests 29, MarketDataCacheTests 9, ...)
curl .../v8/finance/chart/JFC.PS  -> 404 {"chart":{"result":null,"error":{...,"description":"No data found, symbol may be delisted"}}}
curl '.../autoComplete/searchCompanyNameSymbol.ax?term=VLL' -> [{"cmpyId":"607",...,"symbol":"VLL"}]
curl '.../autoComplete/searchCompanyNameSymbol.ax?term=PSEI' -> []            (no index security exists)
curl '.../psei/form.do' -> 200, but /psei/search.ax is a company-news list, not a chart
fresh DB + POST /api/signals/run-now?date=2026-11-25
  -> 280 Edge chart POSTs, 284 Yahoo .PS GETs, 0 failures
  -> "Reading TEL from PSE Edge (283 daily bars)" ... for the whole universe
  -> "The PSEi index has no live history; reading the 11/25/2026 trend from an
      equal-weight proxy of 12 PSE heavyweights"
  -> "Skipping VLL: no live daily series for VLL.PS (HTTP 404 for VLL.PS. PSE Edge: 160 bar(s), newest 2026-06-01)"
  -> 400 Ollama Cloud is not configured   (ingestion and scoring completed)
GET /api/research/JFC -> 200 close 147.20, turnover 72828984, rsi14 49.67, asOfDate 2026-11-25
GET /api/research/RCB -> 200 (before the cache fix: 500 NullReferenceException in MarketDataCache.EvictOldest)
```


**2026-11-26 — feed-diagnostics pass (434 → 440; two failure-path defects, +6 executed rows).**

```
cd backend && dotnet build PseSignalDesk.slnx --nologo
  -> Build succeeded. 0 Warning(s) 0 Error(s)
cd backend && dotnet test PseSignalDesk.slnx --nologo
  -> Passed! - Failed: 0, Passed: 439, Skipped: 1, Total: 440 (net10.0), exit 0
     (skip: BacktestGoldenTests.Benchmark_reports_elapsed_time_and_allocations)
dotnet test --list-tests -> 440 rows over 32 test files
  (PseMarketDataProviderTests 22, MarketDataOptionsTests 4, MarketDataCacheTests 8, ...)
curl .../v8/finance/chart/PSEI.PS?range=1y -> 200, regularMarketPrice 5465.79, 1 timestamp
curl .../v8/finance/chart/{SM,TEL,BDO,JFC}.PS -> 404 each; then {AAPL,EPHE} -> 429
smoke: dotnet bin/Debug/net10.0/PseSignalDesk.WebApi.dll on :5299, /tmp/psedesk-verify.db
  POST /api/signals/run-now?horizon=WEEK -> 503
  "No PSEi index series is published by the live feed and the equal-weight heavyweight proxy
   could only use 0 of 12 constituents (6 required): PSEI.PS: 0 bar(s), 200 required;
   TEL: HTTP 404 for TEL.PS; SM: ...; GLO: HTTP 404 for GLO.PS. The live market feed is unavailable."
  (before the pass the same run said "0 of 24" and listed PSEI.PS twice)
```

The upstream probe is the important half of this pass: the `503` was **not** a desk bug. `PSEI.PS` still publishes a live level but no daily history, and no `.PS` stock resolves from this network, so the index/proxy resolution cannot be satisfied without fabricating bars — which the desk refuses to do by invariant.

**2026-11-26 — performance pass (cache, fan-out, linear indicators; 416 → 434, +17 executed rows and 1 skipped benchmark).**

```
cd backend && dotnet test PseSignalDesk.slnx --nologo
  -> Passed! - Failed: 0, Passed: 433, Skipped: 1, Total: 434 (net10.0), exit 0
     (skip: BacktestGoldenTests.Benchmark_reports_elapsed_time_and_allocations)
dotnet test -c Release --filter 'FullyQualifiedName~Benchmark_reports' --logger 'console;verbosity=detailed'
  before (stashed src, three runs): 6,554 / 6,327 / 6,224 ms, 1,708.4 MB allocated
  after  (three runs):              4,741 / 5,649 / 6,247 ms, 1,401-1,404 MB allocated
  both: DAY 48 trades 89,975.20 (-10.02%), WEEK 36 89,709.45 (-10.29%),
        MONTH 30 88,919.05 (-11.08%), YEAR 27 89,081.12 (-10.92%)
dotnet test -c Release --filter 'FullyQualifiedName~BacktestGoldenTests' with backend/src stashed
  -> Passed! - Failed: 0, Passed: 5, Total: 5   (goldens match the pre-optimisation source)
dotnet test --list-tests -> 434 rows over 31 test files
  (MarketDataCacheTests 8, PseMarketDataProviderTests 20, QuantitativeFilterServiceTests 38,
   BacktestGoldenTests 5, QuantitativeFilterGoldenTests 1)
git status --porcelain   -> 9 modified + 7 new paths; git stash list empty
```

The `Debug` figures taken mid-pass (7,274 ms → 9,633 ms) were re-measured properly before being believed: on this machine the wall clock swings ±30 % run to run, so the claim rests on allocations (a steady −18 %) and on the goldens proving the numbers did not move.

**2026-11-26 — live-drift throttle wiring (five new tests, 411 → 416).**

```
cd backend && dotnet test PseSignalDesk.slnx --nologo
  -> Passed! - Failed: 0, Passed: 416, Skipped: 0, Total: 416 (net10.0), exit 0
cd frontend && npm test            -> tests 49 · pass 49 · fail 0
cd frontend && npm run build       -> ✓ built in 248ms (exit 0)
dotnet ef migrations script 20261125212733_AddRobustLiquidityColumns
  -> ALTER TABLE "TrainedHorizonModels" ADD "LiveDrift" TEXT NOT NULL DEFAULT 'STABLE';
     ALTER TABLE "TrainedHorizonModels" ADD "LiveDriftGradedPicks" INTEGER NOT NULL DEFAULT 0;
cp pse_signals.db /tmp/... && sqlite3 (apply both ALTERs)
  -> PRAGMA table_info ends 22|LiveDrift|TEXT|1|'STABLE'|0, 23|LiveDriftGradedPicks|INTEGER|1|0|0
dotnet run with ConnectionStrings__DefaultConnection='Data Source=/tmp/psedesk-smoke.db'
  -> fresh DB: 11 migrations applied, ... 'AddLiveDriftState' applied
     GET /health 200, /api/portfolio 200, /api/signals/latest?horizon=WEEK 200,
     /api/portfolio/order-ticket 200 (unthrottled, no warnings)
     only failure: Bootstrap money-manager refit -> MarketDataUnavailableException (offline, by design)
```

The smoke run is what proves the real container binds the new constructor: `PortfolioService` gained an optional `SignalOutcomeService`, and `Program.cs` `AddScoped<PortfolioService>()` resolves it because `SignalOutcomeService` is registered too, so the throttle is live in production rather than only in tests.

Suite growth: 411 → 416 (+3 `SignalOutcomeServiceTests`: `HALTED` with exact gaps and a persisted verdict, prior-priced book stays `STABLE` without writing, 30-pick window cap; +2 `PortfolioServiceTests`: a halted book sizes zero shares with the `HALTED` warning, and a horizon-less ticket stays unthrottled). The `PortfolioServiceTests` fake `ISignalRepository` had to grow `GetTrainedModelAsync`/`SaveTrainedModelAsync`/`GetAllRunsAsync` backing lists — the previous stub answered `null`/empty, which silently made every drift check a no-op.

**2026-11-26 — accuracy pass (five pillars, 21 new tests).**

```
cd backend && dotnet test PseSignalDesk.slnx --nologo
  -> Passed! - Failed: 0, Passed: 411, Skipped: 0, Total: 411 (net10.0), exit 0
ls backend/src/PseSignalDesk.Infrastructure/Migrations
  -> 20261125212733_AddRobustLiquidityColumns.cs + .Designer.cs present
     Up: AddColumn MedianTurnover20dPhp TEXT(18,2) default 0, ActiveTradingDays20d INTEGER default 0
     Down: drops both
cd frontend && npm test            -> ℹ tests 49 · ℹ pass 49 · ℹ fail 0
```

Suite growth: 390 → 411 (+5 `PseBoardLotServiceTests`, +8 new `LiveDriftPolicyTests`, +4 `QuantitativeFilterServiceTests`, +4 `OrderTicketCalculatorTests`). Two mid-pass suites failed on the first attempt and drove real changes rather than test edits: the per-horizon `MinimumVolumeRatio` relaxations (MONTH/YEAR left too few eligible names for the replay and training fixtures) and the `NetRiskPhp` re-pin (9,979.73 → 9,979.64 once the commission floor was charged).

**2026-11-26 — documentation pass.**

```
cd backend && dotnet test PseSignalDesk.slnx --nologo
  -> Passed! - Failed: 0, Passed: 390, Skipped: 0, Total: 390 (net10.0)
cd frontend && npm test            -> ℹ tests 49 · ℹ pass 49 · ℹ fail 0
cd frontend && npm run build       -> tsc --noEmit exit 0; vite ✓ 129 modules, ✓ built in <350ms
sqlite3 …/pse_signals.db "select slug, chunkcount …" -> 8 built-in documents, 46 chunks
git ls-files | wc -l               -> 230 tracked; 5531 ignored; tree clean before edits
```

**2026-11-26 — compliance hardening** (`ComplianceGuardMiddleware`, legal notices, first-run
gate, non-solicitation copy): 390 / 49 / `tsc` / build green; no behaviour-critical number changed.
**2026-11-26 — security audit** (`docs/audits/security_audit_report.md`, read-only): 15 findings, no code changed.
**2026-11-26 — money-manager pass** (training, learned edge, calibration, desk memory): backend went
369 → 390, frontend 42 → 49. **2026-11-25 — data-accuracy pass**: 363 backend / 42 frontend at the
time; per-leg fees, single slippage debit, `UNFILLED`, proxy regime and row-attributed filings landed
with regression tests.

Earlier smoke tests against the real SQLite database (each on a throwaway port, then stopped):

```
POST startup migration          -> PRAGMA table_info(PortfolioTrades) ends with PyramidCount INTEGER NOT NULL DEFAULT 0
GET  /api/portfolio             -> 200, expectancyR / profitFactor / payoffRatio / riskPosture / drawdownPct
POST /api/portfolio/trades/999999/trim -> 400 {"title":"Order rejected","detail":"Position 999999 does not exist."}
GET  /health                    -> 200 {"status":"ok","service":"PseSignalDesk.WebApi",…}
POST /api/signals/quotation-report (date=1999-01-01) -> 404 "No stored session for that trading day"
POST /api/signals/quotation-report (notes.xlsx)      -> 400 "'.xlsx' is not a quotation-report format…"
GET  /api/knowledge             -> 200 (built-in docs, source: builtin); reindex 0 indexed / N skipped
DELETE /api/knowledge/{builtin} -> 409 (built-ins are protected); Markdown upload 201 -> delete 204
GET  /api/signals/backtest?horizon=WEEK -> 503 "PSEi (PSEI.PS) returned only 1 live daily bars…"
```

The `503` is the sandbox feed, not the code: `FetchIndexBarsAsync` refuses an index series shorter
than `MinimumIndexBars`, and Yahoo answered `429 Too Many Requests` on both `query1` and `query2`
from this network, so `run-now` and `/api/research/{ticker}` correctly returned `503` too.

Environment notes: use `./node_modules/.bin/tsc` (a bare `npx tsc` only prints npm notices and looks
like a silent failure); if NuGet resolves a relative global-packages folder, prefix the build/test with
`NUGET_PACKAGES=$HOME/.nuget/packages`.

