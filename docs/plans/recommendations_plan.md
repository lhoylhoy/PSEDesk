# PSE Signal Desk — Full Recommendations Execution Plan (P0–P4)

> **Executor Target:** Cline (autonomous execution checklist)
> **Plan Date:** 2026-12-02
> **Scope:** Operational hygiene (P0), Screening-Funnel Audit API/UI (P1), Bear-Tape & EV Noise-Floor Discipline (P2), Milestone 2 Phase C Portfolio Intelligence (P3), and Progressive Learning / Full-Universe Attribution (P4).

---

## 0. Verified Baseline & Non-Negotiable Invariants

### Current Verified Baseline (2026-12-02)
- **Backend Build & Tests:** `dotnet test backend/PseSignalDesk.slnx` → **789 passed, 1 skipped (`BacktestGoldenTests.Benchmark_reports_elapsed_time_and_allocations`), 790 total** (`0` warnings, `0` errors).
- **Frontend Tests & Build:** `cd frontend && npm test` → **104 passed, 0 failed**; `npm run build` → clean (`tsc --noEmit` + Vite).
- **Live SQLite State** ([pse_signals.db](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.WebApi/pse_signals.db)):
  - `DailyMarketSnapshots`: `2` (`2026-11-25`, `2026-11-27`)
  - `StockDailyMetrics`: `237`
  - `SignalRuns`: `7`, `SignalItems`: `67` (`0` `TRADE`, `18` `SMALL_SIZE`, `49` `WATCH_ONLY`)
  - `SignalFunnelEntries`: `0` (migration `AddSignalFunnelAudit` applied, no read path yet)
  - `PortfolioAccounts`: `1`, `PortfolioTrades`: `0`
  - `TrainedHorizonModels`: `4` (`DAY`, `WEEK`, `MONTH` have `IsActive = 0`; `YEAR` still has legacy `IsActive = 1` with `ValidationExpectancyR = -0.0271` and `PolicyExpectancyR = NULL`)

### Hard Invariants Cline Must Preserve (Do Not Break)
1. **Live-only data posture:** Never invent prices, candles, foreign flows, dividends, or quant-only top-ups when the feed or LLM fails (`400`/`502`/`503`).
2. **Domain purity:** `PseSignalDesk.Domain` must keep zero framework or infrastructure dependencies.
3. **Funnel rows are never bets:** `SignalFunnelEntries` must never leak into `SignalItems`, `SignalScorecardDto` headline KPIs, `ActionableRecord`, `BrierScore`, calibration buckets, verdict counts, or `DESK_TRACK_RECORD`.
4. **PSE microstructure & overflow safety:** Every price stays on the 15-tier PSE tick grid (`PseBoardLotService.NormalizeTradePlan`), every order share count is a whole board lot, and bounded capital/price rules (`PortfolioService.MaximumStartingCapitalPhp = 1_000_000_000m`, `PseBoardLotService.MaximumTradablePrice`) must never overflow `decimal`.
5. **Field-by-field repository updates:** `SignalRepository.UpdateResolvedOutcomesAsync` and `SignalRepository.UpdateResolvedFunnelAsync` copy columns explicitly by field name. Any new persisted outcome column **must** be added there and pinned in `SqliteSignalOutcomePersistenceTests`.
6. **Database backup before every EF migration:** Before running `dotnet ef database update` on [pse_signals.db](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.WebApi/pse_signals.db), copy a timestamped backup to `/tmp/pse_signals.db.bak-$(date +%Y%m%d%H%M%S)` and verify `sqlite3 -readonly ... "PRAGMA integrity_check;"` returns `ok` afterward.
7. **Gate after every phase:** Run the 4-command verification gate (Section 6) after completing each phase **before** starting the next phase, and update [progress.md](file:///Users/froilanbanaticla/Projects/PSEDesk/memory-bank/progress.md) and [activeContext.md](file:///Users/froilanbanaticla/Projects/PSEDesk/memory-bank/activeContext.md) at the end of each phase.

---

## 1. Locked Design Decisions (Edit Before Running If Desired)

1. **P0 — LLM Reasoning Mode:** Default **`"ReasoningEffort": "off"`** in [appsettings.json](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.WebApi/appsettings.json) to stop `deepseek-v4.1-flash` from exhausting `NumPredict = 4096` on thinking tokens and paying `ModelRetryCount = 1` on every run. *(Alternative: set `"ReasoningEffort": "low"` and raise `"NumPredict": 8192` / `"SessionNumPredict": 16384`.)*
2. **P2 — Bear-Tape Gate:** Default **Strict Cash Gate** — when `MarketRegime == BEARISH` **and** `BreadthAboveSma50Pct < 20m` (causing `RecommendedCashPct` to hit 95–100%), cap verdicts at `WATCH_ONLY` with zero sized shares so the card list never contradicts the headline cash call. Apply across **both live and backtest/trainer** for parity, and document any intentional golden snapshot update. *(Alternative: high-bar `SMALL_SIZE` requiring `ExpectedValueR >= profile.MinimumExpectedValueR`.)*
3. **P0–P4 Execution Pacing:** Execute sequentially **P0 → P1 → P2 → P3 → P4**, passing all automated tests and builds after every phase.

---

## Phase P0 — Operational Quick Wins, UI Batch Run & Hygiene

**Objective:** Eliminate wasted double-calls on Ollama Cloud, silence repeated `/api/embed` `401` auth failures, expose whole-session `run-all` in the UI, and refresh `TrainedHorizonModels`.

### Checklist
- [ ] **P0.1 — Stop LLM thinking-token retries** in [appsettings.json](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.WebApi/appsettings.json)
  - Set `"ReasoningEffort": "off"` under `"OllamaCloud"`.
  - Verify [OllamaSignalEngine.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Infrastructure/AI/OllamaSignalEngine.cs) respects `"off"` (`ResolveThinkingMode` sends `"think": false`) so `ModelRetryCount` drops from `1` to `0`.
- [ ] **P0.2 — One-shot auth latch for `/api/embed` 401/403** in [OllamaEmbeddingClient.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Infrastructure/Knowledge/OllamaEmbeddingClient.cs)
  - Add `private volatile bool _authUnavailable;` (mirroring `_fastExtractionUnavailable` in [OllamaSignalEngine.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Infrastructure/AI/OllamaSignalEngine.cs)).
  - In `EmbedAsync`: return `null` immediately when `_authUnavailable` is `true`.
  - When `response.StatusCode` is `HttpStatusCode.Unauthorized` or `HttpStatusCode.Forbidden`, set `_authUnavailable = true`, record one clear `FeedSource.Embeddings` failure (`"HTTP 401/403 from /api/embed — embeddings disabled for this process; lexical BM25 active."`), and log one warning instead of hammering `/api/embed` on every startup/upload/query.
  - Add unit tests in [OllamaEmbeddingClientTests.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/tests/PseSignalDesk.Tests/Infrastructure/OllamaEmbeddingClientTests.cs) verifying that a `401` response disables subsequent HTTP calls on the same client instance while returning `null` cleanly.
- [ ] **P0.3 — Expose `POST /api/signals/run-all` in the Frontend**
  - In [signalsApi.ts](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/api/signalsApi.ts), add `runAll(date?: string | null, force = false): Promise<SignalRun[]>` calling `POST /api/signals/run-all`.
  - In [TerminalHeader.tsx](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/components/TerminalHeader.tsx), add `onRunAll: () => void` and a **"Run All 4 Horizons"** (Simple) / **"Run all horizons"** (Pro) menu action inside `MoreMenu` and the mobile controls sheet.
  - In [App.tsx](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/App.tsx), implement `handleRunAll`:
    - Call `signalsApi.runAll(selectedDate, viewingHistory)` under the existing `busy === 'run'` state and elapsed-seconds progress bar.
    - On success, invalidate all 4 `queryKeys.signalsLatest(...)` / `queryKeys.signalsByDate(...)` keys, reload the active view, and show a concise `notice` summarizing how many horizons were newly priced vs. reused and whether they shared a single batched call (`promptBatchSize > 1`).
- [ ] **P0.4 — Refresh `TrainedHorizonModels` (Operational Verification)**
  - Start the API in `Development` (so `OllamaCloud:ApiKey` loads from user-secrets if needed; note `train-all` only uses market-data feeds) and trigger `POST /api/signals/train-all` (or document if live market feeds are unreachable in an offline environment).
  - Verify in [pse_signals.db](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.WebApi/pse_signals.db) that `YEAR` is re-evaluated under the current `PolicyExpectancyR > 0` promotion gate and no longer stays `IsActive = 1` with `-0.0271R` validation expectancy.
- [ ] **P0.5 — Phase P0 Gate:** Run full backend + frontend build & test suite (Section 6) and update `memory-bank/progress.md` + `memory-bank/activeContext.md`.

---

## Phase P1 — Publish the Screening-Funnel Audit (API + UI)

**Objective:** Expose the already-persisted & graded [SignalFunnelEntry](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Domain/Entities/SignalFunnelEntry.cs) table so every filter (₱5M floor, hard traps, 25-name cap, `DAY` net-R:R gate, LLM selection) is empirically falsifiable in R.

### Checklist
- [ ] **P1.1 — Create Funnel Audit DTOs**
  - **[NEW]** `backend/src/PseSignalDesk.Application/Models/FunnelAuditDtos.cs`:
    - `SignalFunnelAuditDto(string Horizon, int RunCount, int TotalEvaluated, int TotalWithReferencePlan, int TotalGraded, int TotalOpen, FunnelCohortMetricsDto PickedCohort, FunnelCohortMetricsDto CandidateNotPickedCohort, FunnelCohortMetricsDto ExcludedCohort, IReadOnlyList<FunnelDispositionSummaryDto> ByDisposition, IReadOnlyList<LiquidityBucketAuditDto> LiquidityFloorSensitivity, IReadOnlyList<FunnelHighlightDto> BiggestAvoidedLosses, IReadOnlyList<FunnelHighlightDto> BiggestMissedWinners)`
    - `FunnelCohortMetricsDto(int EvaluatedCount, int GradedCount, int UnfilledCount, decimal WinRate, decimal AverageRealizedNetR, decimal TotalRealizedNetR)`
    - `FunnelDispositionSummaryDto(string Disposition, int EvaluatedCount, int WithPlanCount, int GradedCount, int OpenCount, int UnfilledCount, decimal WinRate, decimal AverageRealizedNetR, decimal TotalRealizedNetR, decimal AvgPreScore, IReadOnlyList<string> TopReasons)`
    - `LiquidityBucketAuditDto(string BucketLabel, int EvaluatedCount, int GradedCount, decimal WinRate, decimal AverageRealizedNetR)`
    - `FunnelHighlightDto(string Ticker, DateOnly RunDate, string Disposition, string Reason, int QuantPreScore, int? QuantRank, decimal? RealizedNetR, string OutcomeStatus, string OutcomeCause)`
- [ ] **P1.2 — Implement `BuildFunnelAuditAsync` in [SignalOutcomeService.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Application/Services/SignalOutcomeService.cs)**
  - Load runs for `horizon` via `_repository.GetAllRunsAsync(horizon, cancellationToken)` (which already `.Include(r => r.Funnel)`).
  - Flatten `(Run, Entry)` pairs from `run.Funnel`.
  - Reuse `SignalOutcomeSemantics.IsGraded(entry.OutcomeStatus, entry.RealizedNetR)` and `SignalOutcomeSemantics.IsProfitable(entry.OutcomeStatus)` for all win rates and average/total R calculations.
  - Group cohorts:
    - `PickedCohort`: `Disposition == ScreenDisposition.PICKED`
    - `CandidateNotPickedCohort`: `Disposition is CANDIDATE_NOT_PICKED or MODEL_DISCARDED_NO_THESIS or MODEL_DISCARDED_NET_RR`
    - `ExcludedCohort`: `Disposition is EXCLUDED_LIQUIDITY or EXCLUDED_HARD_TRAP or EXCLUDED_RANK_CAP or EXCLUDED_ALREADY_RESOLVED`
  - Compute `LiquidityFloorSensitivity` buckets on `MedianTurnover20dPhp` (or `Math.Min(AvgTurnover20dPhp, MedianTurnover20dPhp)` matching the floor logic): `< ₱1M`, `₱1M–₱3M`, `₱3M–₱5M`, `≥ ₱5M`.
  - Populate `BiggestAvoidedLosses` (top 5 worst negative `RealizedNetR` among refused entries) and `BiggestMissedWinners` (top 5 highest positive `RealizedNetR` among refused entries).
  - Verify zero changes to `BuildScorecardAsync` (funnel rows must never affect scorecard KPIs, Brier, calibration, or `ActionableRecord`).
- [ ] **P1.3 — Expose Endpoint in [SignalsController.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.WebApi/Controllers/SignalsController.cs)**
  - Add `[HttpGet("funnel")]` returning `ActionResult<SignalFunnelAuditDto>` with `[FromQuery] SignalHorizon horizon = SignalHorizon.WEEK` (uncapped read, matching `GetScorecard`).
- [ ] **P1.4 — Frontend Types, API Client, Cache & UI Panel**
  - [signals.ts](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/types/signals.ts): add `SignalFunnelAudit` and child TypeScript interfaces matching `FunnelAuditDtos.cs`.
  - [signalsApi.ts](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/api/signalsApi.ts): add `funnel(horizon: Horizon, signal?: AbortSignal): Promise<SignalFunnelAudit>`.
  - [queryCache.ts](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/lib/queryCache.ts): add `funnel: (horizon: Horizon) => \`signals:funnel:${horizon}\`` under `queryKeys`.
  - **[NEW]** `frontend/src/components/FunnelAuditPanel.tsx`:
    - Honest empty state when `totalEvaluated === 0` explaining that existing pre-funnel runs have no stored refusals and a fresh screen run will populate it.
    - Picked vs. Model-Skipped vs. Screen-Excluded KPI comparison strip.
    - 9-disposition breakdown (table on `md+`, stacked cards on `< md` down to 320px).
    - Liquidity-floor sensitivity buckets (`<₱1M`, `₱1M–₱3M`, `₱3M–₱5M`, `≥₱5M`).
    - Avoided losses vs. missed winners highlight cards.
  - [ScorecardDialog.tsx](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/components/ScorecardDialog.tsx): add 4th tab `'funnel'` (`"What the desk skipped"` in Simple mode, `"Funnel audit"` in Pro mode) rendering `<FunnelAuditPanel />`.
- [ ] **P1.5 — Tests & Phase P1 Gate**
  - Add `SignalOutcomeServiceFunnelAuditTests` verifying cohort aggregation, liquidity buckets, empty DB behavior, and non-leakage into `BuildScorecardAsync`.
  - Add controller test for `GET /api/signals/funnel`.
  - Run full Section 6 verification gate and update `memory-bank/progress.md` + `memory-bank/activeContext.md`.

---

## Phase P2 — Resolve Bear-Tape Contradiction & Marginal EV Noise Floor

**Objective:** Stop printing `SMALL_SIZE` verdicts on noise-level expected values (e.g., `+0.02R` inside wide confidence intervals) and eliminate the contradiction where `BEARISH / 100% cash` sessions still display actionable buy tiers.

### Checklist
- [ ] **P2.1 — Add Noise-Floor Thresholds to [HorizonProfile.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Application/Models/HorizonProfile.cs)**
  - Add `SmallSizeMinimumExpectedValueR` (default values: `DAY: 0.08m`, `WEEK: 0.06m`, `MONTH: 0.08m`, `YEAR: 0.10m`) and `SmallSizeProbabilityBuffer` (`0.015m` above `BreakEvenWinRate`) with defaults so existing constructor call sites remain source-compatible.
- [ ] **P2.2 — Enforce Noise Floor & Bear-Tape Cash Gate in [ProbabilisticEdgeService.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Application/Services/ProbabilisticEdgeService.cs)**
  - Add optional `string? VerdictReason = null` init property on `EdgeAssessment`.
  - In `Evaluate` (around lines 847–865):
    - Check strict bear-tape cash gate: if `request.MarketRegime == MarketRegime.BEARISH && request.BreadthAboveSma50Pct is decimal breadth && breadth < 20m`, assign `EdgeVerdict.WATCH_ONLY` with `VerdictReason = "Bearish tape cash-preservation gate (<20% breadth above 50D)."`.
    - Otherwise if `expectedValue < request.Profile.SmallSizeMinimumExpectedValueR || probability < breakEven + request.Profile.SmallSizeProbabilityBuffer`, assign `EdgeVerdict.WATCH_ONLY` with `VerdictReason = "Expected value or probability edge sits inside the noise floor."`.
    - Preserve existing `TRADE` conditions (`netRiskReward >= TargetNetRiskReward && expectedValue >= MinimumExpectedValueR && probability >= breakEven + 0.05m && MarketRegime != BEARISH && softWarnings == 0`).
  - Surface `VerdictReason` on `SignalItemDto` / `SignalItem` mapping if present (or derive deterministically via a shared helper so no DB migration is required unless persisted).
- [ ] **P2.3 — Align UI Copy in [AdviceCardList.tsx](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/components/AdviceCardList.tsx) & [plainAdvice.ts](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/lib/plainAdvice.ts)**
  - When `recommendedCashPct >= 95`, render a clear **"Watchlist Posture — Cash Preservation"** banner above the signal rows so the reader immediately sees why rows are `WATCH_ONLY`.
  - Display the plain-language downgrade reason on `WATCH_ONLY` cards/sheets without breaking Simple mode's 12px/13px type floor.
- [ ] **P2.4 — Golden Snapshot Check, Tests & Phase P2 Gate**
  - Add unit tests in `ProbabilisticEdgeServiceTests` proving `+0.02R` EV is downgraded to `WATCH_ONLY` and `BEARISH` + `10% breadth` enforces `WATCH_ONLY`.
  - Run `dotnet test backend/PseSignalDesk.slnx`: if `QuantitativeFilterGoldenTests` or `BacktestGoldenTests` shift due to stricter `WATCH_ONLY` gating, inspect the exact before/after R & drawdown delta, verify improvement/consistency, and intentionally update the golden files with a documented diff note in `memory-bank/progress.md`.
  - Run Section 6 verification gate.

---

## Phase P3 — Milestone 2 Phase C: Portfolio Intelligence (C2, C3, C4)

**Objective:** Add portfolio beta exposure, a fee- and slippage-aware position Swap Analyzer, optional per-horizon capital sleeves, and a PH cash dividend ledger.

### Checklist

#### P3.1 — Portfolio Beta Exposure (C2)
- [ ] Add `decimal? Beta252d = null` to `OpenPositionDto` and `decimal? PortfolioBeta252d = null`, `decimal? BetaAdjustedExposurePct = null`, `decimal BetaCoveragePct = 0m` to `PortfolioSummaryDto` in [PortfolioDtos.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Application/Models/PortfolioDtos.cs).
- [ ] In [PortfolioService.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Application/Services/PortfolioService.cs): join open positions against latest `StockDailyMetric.Beta252d`, compute market-value-weighted `PortfolioBeta252d` over covered positions only (never default missing beta to `1.0`), compute `BetaCoveragePct`, and compute `BetaAdjustedExposurePct = (CoveredInvestedPhp / TotalEquityPhp) * PortfolioBeta252d * 100m`.
- [ ] Include `PortfolioBeta252d` and `BetaAdjustedExposurePct` in `CURRENT_BOOK:` inside [OllamaPromptBuilder.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Infrastructure/AI/OllamaPromptBuilder.cs).
- [ ] Display Portfolio Beta & Beta-Adjusted Exposure tiles in [PortfolioDialog.tsx](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/components/PortfolioDialog.tsx) (and [portfolio.ts](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/types/portfolio.ts)).

#### P3.2 — Fee- & Slippage-Aware Swap Analyzer (C3)
- [ ] **[NEW]** `backend/src/PseSignalDesk.Application/Models/PortfolioSwapDtos.cs`:
  - `PortfolioSwapRequest(int OpenTradeId, string CandidateTicker, decimal CandidateEntryPrice, decimal CandidateStopLoss, decimal CandidateTargetPrice, SignalHorizon CandidateHorizon, EdgeVerdict CandidateVerdict, decimal? CandidateWinProbability = null, decimal? CandidateExpectedValueR = null)`
  - `PortfolioSwapAnalysisDto(int OpenTradeId, string ExitTicker, string CandidateTicker, decimal ExitNetProceedsPhp, decimal ExitSellCostPhp, decimal ExitRemainingUpsidePhp, decimal ExitRemainingDownsidePhp, OrderTicketDto ReplacementTicket, decimal TotalSwapFrictionPhp, decimal TotalSwapFrictionPct, decimal NetExpectedValueDeltaPhp, string Recommendation, string Rationale, IReadOnlyList<string> Warnings)`
- [ ] **[NEW]** `backend/src/PseSignalDesk.Application/Services/PortfolioSwapService.cs`:
  - Compute exact exit proceeds of `openTradeId` using `PseBoardLotService.SellLegFeeRateOn(...)` + tick-spread/impact slippage.
  - Build a simulated post-exit `BookSizingSnapshot` (cash credited with `ExitNetProceedsPhp`, `open` list excluding `openTradeId` so sector, conglomerate, heat, and 63D correlation caps re-evaluate cleanly without the sold position).
  - Size replacement candidate via `OrderTicketCalculator.Build(...)`.
  - Compare candidate expected net peso gain against remaining upside of the held trade + `TotalSwapFrictionPhp` (sell leg + buy leg + round-trip slippage).
  - Emit deterministic recommendation: `FAVORABLE_SWAP` | `MARGINAL_HOLD_EXISTING` | `REJECT_FRICTION_EXCEEDS_EDGE`.
- [ ] Register `PortfolioSwapService` in WebApi DI (`Program.cs`) and add `[HttpPost("swap-analysis")]` to [PortfolioController.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.WebApi/Controllers/PortfolioController.cs).
- [ ] **[NEW]** `frontend/src/components/SwapAnalyzerPanel.tsx` and wire **"Compare Swap"** inside [PortfolioDialog.tsx](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/components/PortfolioDialog.tsx) (and [signalsApi.ts](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/api/signalsApi.ts)).

#### P3.3 — Capital Sleeves (C4a) & Cash Dividend Ledger (C4b)
- [ ] **Domain Entities:**
  - In [PortfolioAccount.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Domain/Entities/PortfolioAccount.cs), add optional nullable sleeve caps: `DaySleeveCapPct`, `WeekSleeveCapPct`, `MonthSleeveCapPct`, `YearSleeveCapPct` (null = unconstrained).
  - **[NEW]** `backend/src/PseSignalDesk.Domain/Entities/PortfolioDividendEvent.cs`: `Id`, `PortfolioTradeId` (`int?`), `Ticker`, `ExDate` (`DateOnly`), `PaymentDate` (`DateOnly?`), `SharesHeld` (`int`), `GrossDividendPerSharePhp` (`decimal`), `WithholdingTaxRate` (`decimal`, default `0.10m`), `NetDividendPhp` (`decimal`), `Notes`, `RecordedAtUtc`.
- [ ] **Persistence & EF Migration (Backup DB First!):**
  - Add `DbSet<PortfolioDividendEvent>` to `PseSignalDbContext` and repository methods to `IPortfolioRepository` / `PortfolioRepository`.
  - Run `cp backend/src/PseSignalDesk.WebApi/pse_signals.db /tmp/pse_signals.db.bak-$(date +%Y%m%d%H%M%S)`.
  - Create migration `AddPortfolioSleevesAndDividends` and apply to `pse_signals.db`.
- [ ] **Application & API Wiring:**
  - Enforce remaining horizon sleeve room inside `BookSizingSnapshot` / `OrderTicketCalculator.Build` and `PortfolioService.OpenTradeAsync` (rejecting breaches with `400 PortfolioRuleViolationException`, never silently resizing).
  - Update `PortfolioService` settings update to validate & clamp sleeve caps (`0..100m`, nullable).
  - Implement dividend logging in `PortfolioService`: `RecordDividendAsync` computes `NetDividendPhp = decimal.Round(SharesHeld * GrossDividendPerSharePhp * (1m - WithholdingTaxRate), 2, AwayFromZero)` and credits `PortfolioAccount.CashBalancePhp += NetDividendPhp`; `DeleteDividendAsync` reverses the credit atomically; `GetSummaryAsync` reports `TotalDividendsPhp` and `TotalReturnWithDividendsPhp` without distorting price-only `RealizedNetR`.
  - Add `GET /api/portfolio/dividends`, `POST /api/portfolio/dividends`, `DELETE /api/portfolio/dividends/{id}` in [PortfolioController.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.WebApi/Controllers/PortfolioController.cs).
- [ ] **Frontend & Tests:**
  - Update [PortfolioDialog.tsx](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/components/PortfolioDialog.tsx) with sleeve utilization bars, sleeve cap inputs in *My Rules / Settings*, and a *Cash Dividends* ledger tab/section.
  - Add comprehensive unit + SQLite integration tests for C2, C3, C4a, C4b.
  - Run Section 6 verification gate and update `memory-bank/progress.md` + `memory-bank/activeContext.md`.

---

## Phase P4 — Progressive Learning, Provider-Level Skips & Attribution

**Objective:** Account for 100% of the ~283 exchange-listed equities in the funnel audit, expose live Model-vs-Quant attribution in the UI, and add ledger-native training alongside tape simulation.

### Checklist
- [ ] **P4.1 — Persist Provider-Level Skips (Full Exchange Coverage)**
  - In [EdgeTypes.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Domain/Enums/EdgeTypes.cs), add `EXCLUDED_INSUFFICIENT_HISTORY` and `EXCLUDED_STALE_OR_MISSING_FEED` to `ScreenDisposition`.
  - In [MarketDataBatch.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Application/Models/MarketDataBatch.cs), add `IReadOnlyList<SkippedTickerRecord>? SkippedSymbols = null` (`SkippedTickerRecord(string Ticker, string CompanyName, string Sector, ScreenDisposition Disposition, string Reason)`).
  - In `PseMarketDataProvider.cs`, record every discovered PSE Edge symbol dropped before `QuantitativeFilterService.Screen` (e.g., `< MinBarsRequired` or missing/stale Edge chart) into `SkippedSymbols`.
  - In `SignalPipelineService.cs`, append those `SkippedSymbols` as plan-less `SignalFunnelEntry` rows (`ReferenceEntryPrice = null`, so `SignalOutcomeService` keeps them `OPEN` / ungraded and never treats them as bets).
  - Update `FunnelAuditPanel.tsx` / `FunnelAuditDtos.cs` to handle the 2 new dispositions cleanly.
- [ ] **P4.2 — Surface Model-vs-Quant Attribution Clearly in the UI**
  - Inspect `BuildRankingQuality` in [SignalOutcomeService.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Application/Services/SignalOutcomeService.cs) (lines 750–781): currently `quantTop3` only checks `run.Items` (picks the LLM actually returned). Enhance `RankingQualityDto` (or add `FunnelQuantTop3Resolved`, `FunnelQuantTop3WinRate`, `FunnelQuantTop3AverageRealizedNetR` with defaults) using `run.Funnel` where `QuantRank is >= 1 and <= 3`, so even a quant top-3 stock the LLM skipped is measured fairly.
  - Surface the Model Top-3 vs. Quant Top-3 comparison + Spearman ρ prominently in [ScorecardDialog.tsx](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/components/ScorecardDialog.tsx) (under both Simple and Pro views).
- [ ] **P4.3 — Ledger-Native Training Mode**
  - Add `TrainingSource` enum (`TAPE_SIMULATION`, `DESK_LEDGER`, `HYBRID`) in [EdgeTypes.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Domain/Enums/EdgeTypes.cs).
  - Add `public TrainingSource TrainingSource { get; set; } = TrainingSource.TAPE_SIMULATION;` to [TrainedHorizonModel.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Domain/Entities/TrainedHorizonModel.cs) and `TrainedModelSummaryDto`.
  - Backup [pse_signals.db](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.WebApi/pse_signals.db) and create EF migration `AddTrainedModelSource`.
  - In [MoneyManagerTrainingService.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.Application/Services/MoneyManagerTrainingService.cs):
    - Accept `TrainingSource source = TrainingSource.TAPE_SIMULATION` on `TrainAsync` / `TrainAllAsync` and `POST /api/signals/train` / `train-all` in [SignalsController.cs](file:///Users/froilanbanaticla/Projects/PSEDesk/backend/src/PseSignalDesk.WebApi/Controllers/SignalsController.cs).
    - Implement `BuildLedgerTrialsAsync(SignalHorizon)` reading graded `SignalItems` + graded `SignalFunnelEntries` joined to point-in-time `StockDailyMetric` on `RunDate`.
    - Enforce the exact same `MinimumTrials = 80` / `MinimumValidationTrials = 25` purged/embargoed gate so `DESK_LEDGER` automatically stays `PRIOR_FALLBACK` until enough live outcomes exist, and promotes cleanly once proven.
  - Update [ModelTrainerPanel.tsx](file:///Users/froilanbanaticla/Projects/PSEDesk/frontend/src/components/ModelTrainerPanel.tsx) with a source selector (`Tape simulation` vs. `Desk ledger` vs. `Hybrid`) and clear badge showing which source produced each horizon's model.
- [ ] **P4.4 — Tests & Phase P4 Gate**
  - Add unit/integration tests for provider skip persistence, funnel-inclusive `QuantTop3` attribution, and `DESK_LEDGER` training fallback/promotion.
  - Run Section 6 verification gate and update `memory-bank/progress.md` + `memory-bank/activeContext.md`.

---

## 6. Master Verification Gate (Run After Every Phase)

```bash
# 1. Backend build (must be 0 warnings, 0 errors)
dotnet build backend/PseSignalDesk.slnx

# 2. Backend unit + integration tests
dotnet test backend/PseSignalDesk.slnx

# 3. Frontend unit tests
cd frontend && npm test

# 4. Frontend TypeScript check + production bundle
cd frontend && npm run build

# 5. SQLite integrity check (after any migration)
sqlite3 -readonly backend/src/PseSignalDesk.WebApi/pse_signals.db "PRAGMA integrity_check;"
```

### Live Manual Smoke Checklist (After All Phases Complete)
- [ ] Start API in `Development` (`dotnet run --project backend/src/PseSignalDesk.WebApi`) and UI (`cd frontend && npm run dev`).
- [ ] Click **More → Run All 4 Horizons**: confirm single batched completion (`PromptBatchSize = 4`), `ModelRetryCount = 0`, and at most one `/api/embed` 401 log line per process.
- [ ] Open **Past Results / Desk scorecard → Screen Audit**: confirm cohorts, 9+ dispositions, and liquidity buckets render on desktop and 320px phone.
- [ ] Open **My Trades**: verify Portfolio Beta, Horizon Sleeves, **Compare Swap**, and **Cash Dividends** (10% withholding tax → net cash credit).
- [ ] Confirm `GET /api/signals/model` shows refreshed `TrainedHorizonModels` with zero stale negative-expectancy active rows.
