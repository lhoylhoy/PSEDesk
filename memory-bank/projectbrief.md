# Project Brief — PSE Signal Desk

> Foundation document. Everything else in the memory bank builds on this file.

## What this is

**PSE Signal Desk** (`PseSignalDesk`) is a full-stack research terminal for the Philippine Stock Exchange:

- A **.NET 10 Clean Architecture API** that screens the liquid PSE universe, ranks a **screened list for four horizons** (`DAY`, `WEEK`, `MONTH`, `YEAR`), grounds every thesis in a **local RAG knowledge base** of PSE rules and playbooks, reconciles **day-over-day drift**, and explains **what dropped out and why**.
- A **React 19 + TypeScript + Vite** terminal with four horizon tabs, a market-regime strip, the drop panel, a per-ticker detail dialog (board lot, SMA150/52-week high, Weinstein stage, trap flags, playbook citations) and a **Knowledge Base drawer** for curating the grounding library.

The product is research tooling, **not investment advice**, and it is **not a licensed market-data service**: `LICENSE` (one personal, non-commercial copy — no redistribution or hosting for others), `README.md`, `DISCLAIMER.md` (§7: the instruction-shaped copy is for one self-user, so passing it on as advice or running someone else's money is out of scope), `PRIVACY.md` and `THIRD_PARTY_NOTICES.md` state the posture, the API refuses non-loopback callers by default, the terminal opens behind a first-run legal gate, and the endpoints that fan out to the exchange and the model are bounded by a single-job gate (`409`) and per-group hourly ceilings (`429`). Redistributing PSE market data or operating for other people needs an exchange market-data agreement and SEC licensing that this repository does not have.

## Core requirements

1. **Live data only.** Every candle comes from a public exchange feed — the Yahoo Finance v8 chart endpoint (`PHP=X` and the `^TNX`/`BZ=F`/`EPHE` dials) and, for every PSE equity and the equal-weight index proxy, **PSE Edge's own daily history** (`common/DisclosureCht.ax`), because Yahoo stopped publishing `{TICKER}.PS` charts — and every disclosure from PSE Edge (the market-wide announcement page plus each screened candidate's own company page). No synthetic series, no demo tape, no offline engine, no quant top-up: a missing feed is an error (`503`), not an excuse to invent data.
2. **Grounded, not free-form.** The reasoning model sees only retrieved `knowledge-base/` sections (mandatory PSE guardrails + horizon/sector/trap-matched playbooks) plus a deterministic candidate table. A citation the retrieval did not supply is dropped server-side.
3. **Quant filter first.** Compute a deterministic technical picture per ticker from the live daily OHLCV: Wilder RSI-14, ATR-14, EMA-20, SMA-50/150/200, 52-week high, Weinstein stage, 20-day turnover, volume ratio, support/resistance and a 0–100 pre-score. The 15-point foreign-flow pillar is scored only when the official PSE Daily Quotation Report was parsed for the session; otherwise it stays `null` and the verified 85 technical points are rescaled.
4. **Hard liquidity floor.** Exclude any ticker below **PHP 5,000,000 average 20-day turnover**. Send at most the **top 25** survivors to the signal engine. Every name the screen evaluates — refused or sent — is persisted with the disposition that decided its fate and a reference ATR plan, so the floor, the trap screen, the cap and the model's own ranking can be graded against the names they turned away.
5. **LLM ranking with guardrails.** Ollama Cloud returns strict JSON; parsing is defensive (fences, prose, numeric strings); unknown tickers, thesis-less picks and picks tripped by a **hard trap** (`SRO_DILUTION`, `TENDER_OFFER_PIN`, `TRADING_HALT_RISK`) are discarded; one corrective retry on malformed output; drift and drops are always recomputed server-side; zero valid picks fails the run (`502`).
6. **PSE-orderable plans only.** The plan is normalized through the **15-tier board-lot/tick table**, clamped inside the **static `+50% / -30%` band** for `DAY`, must clear `target > entry > stop`, and sized in **whole board lots** by the server (`OrderTicketCalculator`: risk budget, free cash, single-position cap, 2% of 20-day turnover) into an order ticket the UI renders verbatim. `DAY` plans must also clear a **net (fee-adjusted) R:R ≥ 2.0**.
7. **Exit accountability.** Every ticker that left the Top 10 gets exactly one category: `INVALIDATED`, `TARGET_HIT` or `DISPLACED`.
8. **Two-model Ollama setup.** A reasoning model ranks the book; when the session is priced as a batch it returns all four books in **one** completion, and the optional cheap model still performs a compact disclosure/trap pre-extraction pass once per session (`FastExtractionModel`, blank disables it). `EmbeddingModel` vectorises the knowledge base and degrades gracefully to lexical BM25 when unavailable.
9. **Daily cadence.** A hosted scheduler recomputes the next weekday **15:35 Asia/Manila** run and produces all four horizons; `POST /api/signals/run-now` supports manual runs per horizon and `POST /api/signals/run-all` prices the whole session in one request, ranking the missing books in **one model call**. A book already stored for a session is **reused, not re-bought** (`reused: true`, no model call); `force=true` regenerates deliberately.
10. **Stable API contract.** Enums are serialized as strings so the UI can switch on them directly; failures use RFC 7807 `ProblemDetails` (`400` config/input, `409` protected built-in document, `502` generation, `503` feed, `404` unknown session, `499` client abort).
11. **The desk learns from its own ledger, inside published bounds.** One logistic money-manager model per horizon is refit weekly from the desk's own ATR-barrier history, scored on a purged/embargoed held-out slice and promoted only when it beats the neutral prior's Brier score. A promoted model may tilt the live win probability by at most ±6 points and rescale the Quarter-Kelly stake inside `[0.15, 0.35]`, and only a factor the training slice actually observed in at least 25 trades may carry a weight at all — a short feed history cannot become a coefficient. A rejected fit stays visible as `PRIOR_FALLBACK` and cannot reach live pricing. Calibration, the desk memory (win rate, expectancy, sectors, stop-outs) and the learned factors are fed back into the prompt, so the model's advice is conditioned on what actually happened.

## Scope (current)

| In scope | Out of scope (reserved / future) |
| --- | --- |
| `DAY`, `WEEK`, `MONTH`, `YEAR` horizons (one run per horizon per session) | Shorts, leverage, live portfolio P&L tracking |
| Long-only Top 10 per horizon | Intraday streaming, live order routing |
| On-demand research for any PSE ticker (`/api/research/{symbol}`) | Research caching per session |
| Causal walk-forward replay of each horizon's own rules (`/api/signals/backtest`) | Tick-level / intraday backtesting |
| Server-sized order tickets + a **paper** blotter (open, raise stop, close, ledger, heat) | Live broker integration, real fills, multi-account books |
| SQLite RAG knowledge base: 8 built-in Markdown documents (PSE rules + 6 playbooks + engineering references, 46 chunks), upload/reindex/delete behind a rights attestation | Multi-user editing, per-document ownership, versioned document history |
| PSE 15-tier board-lot/tick table, static price band, net-R:R gate, board-lot sizing | A licensed, redistributable market-data feed (the desk reads Yahoo/PSE Edge under a personal posture and refuses non-loopback traffic by default) |
| Official PSE Daily Quotation Report ingestion (live templates + operator upload) for net foreign flow | A stable, guaranteed exchange DQR URL (operator supplies or mirrors it) |
| Screening-funnel audit: one persisted row per evaluated name (`9` dispositions), the liquidity figures the floor tested, a reference ATR plan, graded in R on the same ladder as a pick, published at `/api/signals/funnel` and in the scorecard sheet's "Screening funnel" tab | Retention/pruning of funnel rows (~1,100 per session is trivial for SQLite), and provider-level skips (a name dropped for `< 200` bars never reaches the screen, so it has no row) |
| Accuracy & readiness report: `GET /api/signals/accuracy` puts all four books, the endorsed-only record, the funnel lift, the five-year holdout, the newest persisted LLM-versus-Quant benchmark and the re-graded market-direction calls under five `PASS`/`FAIL`/`PENDING` gates and a `PROVEN`/`UNPROVEN`/`FAILING` verdict; `PromptEvalRuns` keeps every benchmark and `GET`/`POST /api/signals/eval-llm` read and append it | Retention/pruning of `PromptEvalRuns` (a few rows a session), a per-day cap on paid benchmark runs, and grading market direction against anything other than the stored PSEi tape |
| Deterministic disclosure classification + structural trap flags | Fundamental database (the model reads uploaded books, the desk stores no financials) |
| PSEi regime strip (close, SMA50/200, foreign flow with provenance, USD/PHP, and the nine cross-asset dials) | Full PSE universe (discovered live from the exchange's company directory: 283 equities on 2026-12-01; research reaches any ticker) |
| SQLite single-file persistence, single-user desk (one paper account) | Server database, multi-tenant hosting, auth |
| Yahoo Finance v8 charts (FX + macro dials) + PSE Edge daily history and announcements | |


## Success criteria

- `dotnet test backend/PseSignalDesk.slnx` passes (**789 tests + 1 skipped manual benchmark = 790** as of 2026-12-02), including the golden snapshots that pin the replay's published numbers byte-for-byte.
- `npm test` in `frontend/` passes (**104 `node:test` cases**: `lib/__tests__/plainAdvice.test.ts`, which also covers `lib/pseNicknames.ts`, `lib/sessionSelection.ts` and the `riskSizing.ts` formatters, plus `legalConsent`, `queryCache`, `formatters` (a value always carries its unit, unreported renders `—` and never `0`), `deskMark` (three ascending candles that never touch, exactly one full-strength candle, every shape inside the 32-unit tile), `shortcuts`, `howToRead`, `theme`, `institutionalAdvice`, `screenerFilters` and `operatorKey`).
- `npm run build` in `frontend/` passes (`tsc --noEmit` + Vite build), with each dialog and the Pro table in their own chunk.
- The terminal is usable one-thumbed on a 320px phone and dense on a 2560px desktop from the **same payload**: dialogs become bottom sheets, wide tables fall back to cards, and no mobile variant fetches a different endpoint. Simple mode carries its own type floor (12px labels, 13px explanatory notes, both scoped to `[data-view-mode='simple']`) and one polite live region announces every run, result and failure.
- With network + `OLLAMA_API_KEY`, `run-now` for two consecutive sessions produces all four drift states and all three drop categories from real history, for every horizon.
- Without either prerequisite the API fails loudly (`503` feed, `400` key) and persists nothing.
- No run can persist a price that is not orderable on the PSE tick grid.
- Model output can never invent a ticker outside the liquid candidate set, cite a rule retrieval did not supply, nor override drift/drop classification.
- The Knowledge Base drawer lists the seeded library, re-indexes idempotently and refuses to delete built-in playbooks (`409`).
- Research and replay never invent history: both answer `503` when the feed lacks the bars the horizon needs.
- The blotter's cash ledger reconciles: every open debits the fee-paid buy leg, every close credits the net sell proceeds, and no rule breach is ever silently resized.


## Repository layout

```
.vscode/                           # launch.json (API launch/attach, Chrome) + tasks.json (build/test/dev)
backend/
  PseSignalDesk.slnx
  Directory.Build.props            # shared TargetFramework/Nullable/ImplicitUsings + RestorePackagesWithLockFile
  Directory.Packages.props         # every PackageVersion (Central Package Management); .csproj files carry no versions
  knowledge-base/                  # curated Markdown grounding library (copied to the API output; 8 docs / 46 chunks)
    pse_rules.md                   # mandatory guardrails: board lots, static band, fees, traps, Weinstein stages
    playbooks/                     # day_week_momentum_vcp, day_week_risk_sizing, month_year_quality_value,
                                   # month_year_ph_macro_sectors, probabilistic_expectancy, asymmetric_wealth_compounding
    docs/engineering-references.md # the deterministic invariants the model may never override
  src/
    PseSignalDesk.Domain/          # entities, enums, PSE board-lot/tick/static-band rules, expectancy + fee maths
    PseSignalDesk.Application/     # eight vertical slices, folder = namespace:
                                   #   AI/ (Ollama contracts), Knowledge/, MarketData/, Signals/ (quant filter,
                                   #   horizons, edge/odds, pipeline, wave plans), Outcomes/ (ledger, scorecard,
                                   #   funnel audit), Analytics/ (backtest, training, prompt eval, accuracy report,
                                   #   desk memory), Portfolio/ (book, tickets, guardrails), Research/
    PseSignalDesk.Infrastructure/  # EF Core SQLite, live provider (Yahoo FX/macro + PSE Edge history & disclosures, DQR)
                                   # with its per-URL download cache and the seven adapters in MarketData/PseEdge/,
                                   # Ollama clients, RAG, scheduler
    PseSignalDesk.WebApi/          # Program.cs = 13-line composition root over Startup/ (DI, boot pipeline, DB file),
                                   # controllers (signals family on api/signals, research, portfolio, knowledge),
                                   # compliance + 499 middleware, appsettings, EF migrations
  tests/PseSignalDesk.Tests/        # 808 cases (807 run + 1 skipped benchmark), folders mirroring the projects:
                                   # Application/<Feature>/ (a golden JSON sits beside its test), Domain/,
                                   # Infrastructure/, WebApi/: board lot, quant, edge, tickets, portfolio,
                                   # research/backtest, golden snapshots, outcome, funnel audit, training, drift
                                   # policy, direction/wave, classifier, parser, pipeline, knowledge, provider +
                                   # download cache, prompt, compliance, cancellation middleware
frontend/
  public/       # favicon.svg / favicon.ico (16+32+48) / apple-touch-icon.png — generated by `npm run icons`;
                # fonts/ = outfit-latin.woff2 (variable 100–900) + OFL.txt, vendored by `npm run fonts`
  scripts/      # generate-icons.mjs: zero-dependency SVG/PNG/ICO writer over src/lib/deskMarkGeometry.ts;
                # fetch-fonts.mjs: Google Fonts API → public/fonts (refuses a non-WOFF2 body)
  src/
    api/        # typed fetch client (ApiError + ProblemDetails handling, FormData uploads)
    components/ # grouped by the feature that owns each component:
      shell/       # TerminalHeader (+ phone "Desk controls" sheet), DeskLogo (desk mark badge),
                   # WelcomeSetupBanner, BeginnerGuideDialog, KeyboardShortcutsDialog, LegalDisclaimerGate
      signals/     # SignalTable (+ ProSignalCard), AdviceCardList (Simple's signal list), RegimeStrip,
                   # MarketDirectionHero (the Simple call bar), HowToReadStrip, DropPanel, DriftBadge,
                   # VerdictBadge, RiskSizerBar, InstitutionalSnapshotPanels, QuotationReportImportButton
      scorecard/   # ScorecardDialog, BacktestPanel, ModelTrainerPanel, FunnelAuditPanel, AccuracyBenchmarkPanel
      portfolio/   # PortfolioDialog
      research/    # ResearchDialog, TickerDetailDialog, TickerResearchVaultPanel, CompsScreenerDialog
      knowledge/   # KnowledgeBaseDialog
      ui/          # Radix wrappers: Tabs (scrollable rail), Dialog (bottom sheet + DialogStickyHeader), Tooltip,
                   # Select, Button, InfoTip, TechnicalDisclosure
    lib/        # formatters (PHP, PSE prices, Asia/Manila dates), horizons metadata, class joiner, theme, viewMode,
                # legalConsent, plainAdvice, pseNicknames, sessionSelection, riskSizing, queryCache (SWR client cache),
                # preloaders (chunk + data warmers), shortcuts, howToRead, operatorKey, screenerFilters,
                # deskMarkGeometry (the one candlestick drawing behind the badge and both icon files)
    lib/__tests__/ # node:test suites (legalConsent, plainAdvice, institutionalAdvice, screenerFilters, queryCache,
                   # formatters, deskMark, shortcuts, howToRead, theme, operatorKey); excluded from the browser build
    types/      # API contract types
```


## Key documents

- `README.md` — user-facing run instructions, API table, limitations.
- `memory-bank/` — durable context for AI-assisted work (this file and its siblings).
