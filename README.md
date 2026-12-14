# PSE Signal Desk

A full-stack research notebook for the Philippine Stock Exchange: a .NET 10 Clean Architecture API that screens the liquid PSE universe, ranks a **screened list for four horizons** (`DAY`, `WEEK`, `MONTH`, `YEAR`) grounded in a **local RAG knowledge base** of PSE rules and playbooks, prices each name with **horizon-matched, fee-adjusted odds**, a **dividend-aware yield tilt** and **server-computed order tickets**, forces a **bear-case pre-mortem**, reconciles **day-over-day drift** and explains what **dropped out** — then **grades itself** against the sessions that follow — every pick *and* every name its own screen refused, on the same ladder — **replays its own rules causally** on the real tape and **refits one money-manager model per horizon** from that ledger, promoting a fit to live pricing only when it beats the neutral prior on trades it never saw. The React/TypeScript terminal renders it in a **Simple** reading mode (one compact market call, then one row per signal — tap a row to open its detail sheet) or the dense **Pro** terminal, with a Knowledge Base drawer, a scorecard with a walk-forward replay tab, on-demand research for any PSE ticker and a paper blotter that sizes positions server-side.

> **Research tooling only — not investment advice, and not a licensed market-data service.**
> The desk is built for one person's own research on their own machine. Read
> [`LICENSE`](LICENSE), [`DISCLAIMER.md`](DISCLAIMER.md), [`PRIVACY.md`](PRIVACY.md) and
> [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md) before you run it. The licence grants one
> personal, non-commercial copy and nothing else: no hosting for other people, no selling.

## What it does

- **Live-only data.** Every candle comes from a public exchange feed — Yahoo Finance's v8 chart endpoint (`PHP=X` and the `^TNX`/`BZ=F`/`EPHE` dials) or, for every PSE equity and the equal-weight index proxy, **PSE Edge's own daily history** (`common/DisclosureCht.ax`), because Yahoo stopped publishing `{TICKER}.PS` charts (every one now answers `404`) — and every disclosure from PSE Edge: each screened candidate's **own company page**, keyed on the exchange's `cmpy_id` (`companyDisclosures/search.ax?keyword=…`), with the market-wide announcement page as the fallback. There is **no synthetic series, no demo tape and no offline engine**: if the tape or the disclosure page fails the run fails (`503`) instead of inventing prices. The optional enrichments (the official Daily Quotation Report and the nine cross-asset macro dials) are best-effort and degrade to `null`, never to a fabricated number. Each download is cached in memory per request URL (charts, Edge history and per-company disclosure pages for ten minutes; the market-wide Edge listing for five) so the four horizons of one session, a replay and an ad-hoc research call share one fetch; `POST /api/signals/run-now` clears that cache first, and a failed download is never cached.
- **Grounded, not free-form.** The reasoning model only sees retrieved sections from `backend/knowledge-base/` (mandatory PSE guardrails first, then horizon/sector/trap-matched playbooks) plus a deterministic candidate table. Citations the retrieval did not supply are dropped server-side, so a thesis can only point at rules that were actually loaded.
- **Quant filter first — on the whole market.** The traded universe is discovered live from the exchange's **own company directory** (`GET companyDirectory/search.ax?pageNo=…`, five columns per row: company name, stock symbol, sector, subsector, listing date — **283 equities** on 2026-12-01, the one listed ETF excluded, paged until a page adds no new symbol). The compiled `PseTickerCatalog` is only **naming metadata** now (aliases, disclosure-attribution phrases, curated sectors); it no longer decides who can appear in a Top 10, and a name it has never carried is fetched, scored and ranked exactly like any other. Live daily OHLCV per ticker → Wilder RSI-14, ATR-14, EMA-20, SMA-50/150/200, 52-week high, Weinstein stage, 20-day turnover, volume ratio, support/resistance, **relative strength vs the PSEi (63D)**, **ATR as a share of price** and a **volatility-contraction ratio (VCP)**, plus a 0–100 pre-score. Anything below **PHP 5M average 20-day turnover** is excluded, and a name must also clear **PHP 5M on the median** of its last 20 sessions with at least **16 sessions that actually traded**; the best 25 names go to the model. **Universe breadth** (% above 50D/200D, Stage-2 count) is measured across the screen and fed to both the prompt and the probability model. The 15-point foreign-flow pillar is scored only when an **official PSE Daily Quotation Report** was parsed for the session; otherwise it stays `null` (rendered `—` / `unreported`) and the 85-point technical score is rescaled to 0–100 instead of awarding phantom points. A directory that cannot be read is a **`503` on the run** — `"The desk does not substitute a curated list: a Top 10 must be drawn from the market itself"` — because ranking the curated sixty-four and calling it a Top 10 *is* the preselection this design removes. The failure is logged and `PseEdgeDirectory` is marked `failed` in `GET /api/health/feeds`. A curated name the exchange does not list is **never** appended to the universe either: the directory is the whole list, not a starting point. (`MarketData:EnablePseEdgeUniverse=false` is the explicit, logged rollback to catalog-only.) **Every name the screen evaluates leaves a row.** Each ticker gets exactly one funnel entry per run, carrying the deterministic disposition that decided its fate — `EXCLUDED_LIQUIDITY` (with the average, median and traded-session count the floor actually tested), `EXCLUDED_HARD_TRAP`, `EXCLUDED_STOP_OUT_COOLDOWN`, `EXCLUDED_RANK_CAP`, `EXCLUDED_ALREADY_RESOLVED`, then `CANDIDATE`, `CANDIDATE_NOT_PICKED`, `MODEL_DISCARDED_NO_THESIS`, `MODEL_DISCARDED_NET_RR` or `PICKED` — the plain-words reason, its pre-score and rank, and the reference ATR plan the desk would have issued for it, so a refused name can be graded in R on the ladder a pick is graded with. A filter with a written-down refusal list is a claim that can be argued with; a filter without one is a claim taken on trust. Two of those refusals are **stateful**. `EXCLUDED_HARD_TRAP` reads the whole 120-day rolling disclosure history, not the book's own 7/21/60/120-day news window, because a tender offer pins the price long after a WEEK book stops seeing the filing; `EXCLUDED_STOP_OUT_COOLDOWN` refuses a name this book stopped out on until the horizon's own entry window (1/3/5/10 sessions) has elapsed, because re-issuing the setup that was just proven wrong is not a fresh bet.
- **Official foreign flow, two ways in.** Net foreign flow comes only from the exchange's Daily Quotation Report (DQR). The provider tries date-addressed templates from `MarketData:PseDailyQuotationUrlTemplates` after the tape is fetched, and an operator can push a downloaded report through `POST /api/signals/quotation-report` (PDF, CSV, TXT, TSV). Both paths store per-ticker flow for the names the report states (an unmatched ticker keeps `null`), add a `TRADING_HALT_RISK` disclosure for suspended rows, and stamp the provenance (`pse-dqr-live` / `pse-dqr-upload`) so the prompt and the regime strip can say where the number came from. A missing or unreadable report never becomes a zero.
- **Cross-asset backdrop & event calendar.** Nine Yahoo series ride along with the session: **US 10Y yield (`^TNX`)** with its 20-session change in basis points, **US 3M (`^IRX`)** and the **10Y–3M curve spread**, **DXY (`DX-Y.NYB`)**, **VIX (`^VIX`)**, **EM Sovereign Bond ETF (`EMB`)**, **Brent (`BZ=F`)**, **Gold (`GC=F`)**, **Copper (`HG=F`)** and **MSCI Philippines ETF (`EPHE`)**. They are best-effort — any failing series leaves its tile `—` — and ride in the regime strip, the persisted snapshot and the prompt's `CROSS-ASSET:` line alongside `UPCOMING_MACRO_EVENTS` (seeded BSP, PH CPI/GDP, FOMC and PSEi/MSCI rebalance dates plus operator-managed events).
- **Corporate fundamentals & Form 13-1 insiders (Tier 1).** For screened candidates and researched tickers, the desk reads share structure (`stockData.do`: Market Cap, Free Float %, Foreign Ownership Limit %) and standardized financial reports (`financial_reports_view.do`: revenue/net income growth YoY, ROE, net margin, liabilities/equity, Book Value/Share, TTM EPS) with per-section unit scaling (handles mixed `US Dollar` Annual vs `US Dollar in Thousands` Quarterly on names like `ICT` and enforces a strict consecutive-year TTM EPS guard so stale annuals like `JFC`'s 2023 fiscal report never mix with 2026 Q3). Director and principal officer transactions are parsed from PSE Form `13-1` (`openDiscViewer.do` -> `downloadHtml.do`, common shares only, persisted once per `EdgeNo`) and paired with 5D/20D cumulative DQR foreign-flow streaks when official DQR data is stored.
- **Four mandates, one desk.** `HorizonProfile` gives each horizon its own mission, history requirement, RSI band, ATR stop/target multiples, disclosure lookback, hysteresis and playbook shelf. `DAY` additionally clamps plans inside the PSE static band (`+50%/-30%`) and must clear a **net (fee-adjusted) R:R ≥ 2.0**.
- **Disclosure traps.** PSE Edge headlines are classified (`DisclosureCategory`) and turned into `PseTrapFlag`s. Hard traps — `SRO_DILUTION`, `TENDER_OFFER_PIN`, `TRADING_HALT_RISK` — disqualify a pick; the softer ones (`FOO_PLACEMENT_OVERHANG`, `EX_DIVIDEND_DROP`, static-band chases) surface as badges. Attribution is the exchange's own company id, not a headline match: before the trap check, each screened candidate's company page is merged into its rolling disclosure set, so a filing titled just "Rights Offering" still reaches the one company it belongs to.
- **LLM ranking with guardrails.** Ollama Cloud returns strict JSON (`top_10`, `dropped_from_yesterday`, `bear_case`). The pipeline parses defensively (fences, prose, numeric strings), discards tickers outside the liquid candidate set, discards picks without a thesis or carrying a hard trap, retries once on malformed JSON, and **never trusts model drift/ranks or model probabilities** — drift, ranks, odds, sizing and the actionability verdict are all recomputed server-side. No quant top-up: a response with zero valid picks fails the run (`502`).
- **Probabilistic, not narrative.** Every pick is priced server-side: **settled-peso** fee-adjusted reward and risk (0.690% round trip today; 1.190% before the 2025-07-01 CMEPA cut, when the sale tax was 0.60% — and the PHP 20 + 12% VAT broker minimum is charged on every clip, not a flat percentage) → **break-even win rate** → **calibrated win probability** (historical ATR-barrier hit rate shrunk against its effective, non-overlapping sample and blended with the barrier geometry, then bounded tilts for stage, relative strength, volatility contraction, breadth, regime, trap warnings, **trailing dividend yield** and conviction) → **expected value in R** → **Quarter-Kelly** size. The model never supplies a probability. The horizon shapes the edge: `DAY` charges an ATR-risk premium, while `MONTH`/`YEAR` let a genuine trailing cash yield tilt the estimate.
- **History is replayed honestly.** The backtest and the trainer only see what had printed: no live foreign-flow figure, no disclosure dated after the session or filed after the 15:00 close (an unreported time on a same-day filing still counts), a stop that gapped through fills at the **open**, and every fee charged at the trade's **own date**. Liquidity is judged on the **median** 20-session turnover with at least 16 sessions that actually traded, not an average one block trade can buy. Hyper-parameters are picked on a nested inner split, so the promotion slice never influences the fit that is judged on it.
- **Dividends are part of the odds, not decoration.** Cash dividends are read from the exchange's own per-company dividends table (`POST companyPage/dividends_and_rights_list.ax?DividendsOrRights=Dividends` with the numeric `cmpy_id` — the route settled by live probe on 2026-11-28) and summed over the trailing 365 calendar days per name. Only `COMMON` rows count: the same table prints preferred series beside the common (`JFCPB` at Php10.60 next to `COMMON` at Php2.11) whose rate cell is a coupon sentence, so reading every row would value the common on a preferred's coupon. A cell that is not readable as pesos (`N/A`, a percentage, prose) is dropped rather than guessed, a declared ex-date that has not gone ex yet is excluded, a re-published circular is counted once, and two declarations sharing an ex-date are summed. A name with no cash dividend on record (`SCC`, `PXP`) reports `null` (UI `—`), never a 0% payout. The yield tilts the probability for the longer horizons, feeds the cash-yield sleeve and the dividend-versus-US10Y dial, and is disclosed with its last ex-date in the ticker dialog. Yahoo's chart `events.dividends` block is still preferred when it answers — it no longer does for PSE names, which is what left every trailing yield unreported.
- **A verdict, not a maybe.** The desk labels each name `TRADE`, `SMALL_SIZE` or `WATCH_ONLY`. `WATCH_ONLY` means zero or negative expected value after fees — a real no-bet kept in the list for research context and sized at zero shares. The run also reports a **recommended cash percentage** from the regime, breadth and how many names actually cleared the gate.
- **Order tickets, not guesses.** Each pick carries a server-computed **order ticket** against the stored account equity: whole board lots, the all-in buy outlay including the buy leg, fee-paid peso risk and reward, and the break-even stop tick. The terminal renders those numbers; `lib/riskSizing.ts` only falls back to a local budget conversion for legacy runs with no ticket.
- **Mandatory pre-mortem.** Each pick carries a `bear_case`: the specific tape action that invalidates the thesis, written before the trade. If the model omits it, the server writes a deterministic fallback naming the stop, the overhead resistance and the shrunk probability.
- **Self-grading, and self-replaying.** A **forward-outcome ledger** re-reads the real OHLC sessions after each run date, grades every open pick (`WIN_TARGET` / `LOSS_STOP` / `EXPIRED_WIN` / `EXPIRED_LOSS` / `UNFILLED`, conservative on same-session stop+target ties and only grading a plan the tape actually filled), stores realized R after fees and exposes `GET /api/signals/scorecard`: win rate, expectancy in R, profit factor, **Brier calibration**, per-verdict breakdown and the recent resolved picks. `GET /api/signals/backtest` replays the horizon's **own** entry/stop/time-stop rules causally on the real tape with the live book's money rules — up to five concurrent slots, 6% portfolio heat, two names and 35% of equity per sector, fractional Kelly, a 5%/10% drawdown governor, board-lot slippage on every round trip and a `+1R` break-even → `+1.5R` EMA20 exit ladder — prefix-only with no look-ahead, and returns the equity curve against a **PSEi buy-and-hold benchmark** plus alpha, drawdown, expectancy, Sharpe/Calmar and every simulated round trip. The **refused cohort is graded too**: every funnel row carries the reference plan the screen would have issued for that name, and the same resolution pass walks it through the same barrier ladder a pick goes through, so the liquidity floor, the trap screen, the 25-name cap and the model's own ranking can be measured against what they turned away instead of assumed correct. A funnel row is never a bet — it stays out of the scorecard, the Brier score, the calibration offset, the verdict counts and the prompt's track record, and the pass still returns the pick count only.
- **It answers "can this be trusted yet?" itself.** `GET /api/signals/accuracy` puts every evidence stream the desk owns into one payload — the live ledger, the **endorsed-only** record (TRADE + SMALL_SIZE, never the negative-expectancy WATCH_ONLY rows the headline also counts), the funnel lift, the five-year holdout, the newest persisted LLM-versus-Quant benchmark and the market-direction calls **re-graded today** from the stored tape — under five readiness gates: `SAMPLE_SIZE` (≥ 30 graded endorsed picks), `POSITIVE_EXPECTANCY`, `CALIBRATION_HONEST` (profit Brier ≤ 0.25 and calibration error ≤ 10 points), `LLM_BEATS_QUANT` and `HOLDOUT_EDGE`. A gate is `PASS` **only on evidence that exists**, `PENDING` when the measurement is missing and `FAIL` when the evidence is negative, so a thin book reads "not proven yet" instead of a flattering zero; the verdict is `PROVEN` only if every gate passes, `FAILING` if one fails. Every benchmark is stored in `PromptEvalRuns` (`GET`/`POST /api/signals/eval-llm`), so the gate cites the newest run rather than a memory of it, and the scorecard sheet's **Accuracy & AI test** tab shows the report and can run the paid test in place.
- **Learns from its own ledger, inside published bounds.** One logistic money-manager model per horizon is refit weekly from the desk's own ATR-barrier history. It learns a **residual over the structural prior** (`eta = logit(prior) + β₀ + w·z`) on a purged, embargoed 70/30 split, and is promoted only when the held-out slice holds ≥25 trades, it beats the neutral prior's **Brier and log-loss**, and its policy expectancy is positive. Anything else is stored and shown as `PRIOR_FALLBACK` and is structurally unable to price (`LearnedEdgeModel.FromActive` returns `null`). A promoted model may tilt the live win probability by at most ±6 points and rescale the Quarter-Kelly stake — a bound the 2026-11-28 refit re-tested (it improved the held-out Brier on all four books but left funded expectancy negative on three) and left in place. A factor the **training slice itself never observed** carries no weight at all: a column seen in fewer than 25 training trades is stored with a neutral mean, unit scale and a zero coefficient, so live odds cannot be priced off a factor the fit never faced — which is exactly what keeps the trailing dividend yield honest today, because the exchange's dividends table only lists about a year of ex-dates and the fit's own slice ends before them. `GET /api/signals/model`, `POST /api/signals/train`, `POST /api/signals/train-all` and `GET /api/signals/desk-memory` publish the books, the refit and the realized record — win rate, expectancy, sectors that paid/bled, recent stop-outs, ranked factor weights — which the prompt prints as `DESK_TRACK_RECORD_AND_LEARNED_EDGE` and `RECENT_STOP_OUTS`. A rejected fit is never hidden.
- **Two ways to read the same payload.** **Simple** (the default) is a **list of trade signals**: one compact call bar (traffic light, one instruction, one sentence — the score, reasons and sector money flows behind *Why this call*), then one row per pick with the company name, the verdict, the buy/target/cut-loss prices and where the price sits against the model's entry band. Clicking a row opens its detail sheet with the whole why: the thesis, the four-step plan (buy band, cut-loss, break-even lock, trail trigger), the server order ticket, the chance it reaches the target, what would prove it wrong and the raw math. **Pro** restores the dense 14-column table, nine regime tiles, rotation strip, governor/slippage tiles and the Knowledge Base action for readers who already work in odds, R:R and Kelly sizing. Both read the same run and the same endpoint; the choice persists per browser, the palette follows the reader's local clock (**light 06:00–18:00**, dark overnight), and one layout reflows from a 320px phone (bottom sheets, stacked rows, scrolling tab rail) to a 2560px desktop. A first-run legal gate must be accepted before anything renders.
- **Research on demand.** `GET /api/research/{symbol}` prices any PSE ticker, in the catalog or not: live OHLCV, ATR plan snapped to the tick grid, calibrated odds, the server order ticket, trap flags, liquidity-floor verdict, recent disclosures and the pre-mortem. A ticker with no usable history answers `503` instead of a placeholder.
- **A paper blotter the server owns.** `POST /api/portfolio/trades` logs a position against stored capital and the API debits the cash with the buy leg; `GET /api/portfolio` marks every open position to the latest stored session and derives the exit instruction (`STOP_BREACHED`, `TARGET_REACHED`, `MOVE_STOP_TO_BREAKEVEN` at +1R, `TRAIL_STOP_EMA20` at +1.5R for DAY/WEEK or `TRAIL_STOP_SMA50` for MONTH/YEAR, `TIME_STOP_DUE`). Stops can be raised, positions closed at a fill and partly banked (`/trim`, whole board lots on both legs), and a second order on an open ticker is routed into a **legal pyramid add** — only above the existing entry, only at the break-even tick, only at ≥ +1R, at most twice, at 0.50x then 0.25x risk — or refused. The summary publishes the drawdown, peak equity, `riskPosture`, per-sector exposure and the **expectancy / profit factor / payoff ratio** of the closed ledger; the settings (`1%` risk per trade, `SMALL_SIZE` factor, position cap, portfolio heat cap, sector caps, drawdown ladder, volatility target) are validated server-side — a rule breach is a `400`, never a silent resize. The blotter also enforces the same hard gates as the ticket path: a **hard-drawdown halt**, a `HALTED` horizon, a sector or **PSE conglomerate group** breach (11 groups, 2 names / 35% each) and a clip above **2% of 20-day turnover** are refused before any cash moves, and an unfilled limit entry now expires as `UNFILLED` after its horizon's wait (`1`/`3`/`5`/`10` bars) instead of filling on a crash-back months later.
- **Pod-shop risk governance.** Order tickets no longer scale only on the verdict: `OrderTicketCalculator` applies an **edge (Quarter-Kelly) multiplier**, a **volatility-target multiplier** (realised PSEi 20D vol against `TargetAnnualVolPct`, cutting only), a **drawdown multiplier** from the book's own equity high-water mark (`NORMAL` → `DEFENSIVE` between the soft and hard thresholds → `HALTED` past the hard one) and a **live-drift multiplier** that compares the last 30 graded picks with the record the promoted model was accepted on (1.00 / 0.65 / 0.35 / 0.00, released only once both gaps halve). Each governor multiplier is clamped to `[0.50, 1.50]`, so a weak edge is halved, never deleted, and a strong one can never double the base risk; the drift multiplier is applied **after** that clamp so a book that has stopped earning its record can be halted outright without ever re-pricing a published signal. Sector caps (`MaxSectorExposurePct`, `MaxPositionsPerSector`), a **no-averaging-down** rule and the remaining sector room are enforced before any share is funded, and the summary publishes the drawdown, peak equity, `riskPosture` and per-sector exposure gauges. Two further haircuts sit inside the same clamp: a **macro event throttle** (`0.50x` for DAY/WEEK, `0.80x` for MONTH) when a `HIGH`-impact calendar event lands within two days, and a **correlation haircut** — a candidate whose 63-session returns move with a holding already in the book is funded at `0.50x` (ρ ≥ 0.85) or `0.75x` (0.70–0.85), measured only when at least 20 returns overlap and never applied to a same-ticker pyramid add, so the ticket names the duplicate while the entry, stop, target and every fee stay exactly where they were. The same service reports the worst correlated pair in the book to the prompt's `CURRENT_BOOK:` line, so the ranker stops answering a concentrated book with a third copy of the same exposure.
- **PSE transaction-cost analysis.** Every ticket prices the round trip beyond the 0.690% fee: the **round-trip tick spread** (`2 × tick / price`), a square-root **market-impact** term on ADV participation (capped at 1.5%), the resulting **slippage rate and peso cost**, fee-plus-slippage net risk/reward, the order's **share of 20D turnover** and an **execution guidance** label (`LIQUID_MARKETABLE`, `STAGED_ENTRY`, `LIMIT_ONLY`, `WORK_THE_ORDER`, `NO_TRADE`). Slippage also feeds the edge engine when it is supplied, so a coarse-tick name is priced against what it really costs to cross.
- **Sector rotation and the factor sleeve.** `SectorRotationService` scores each sector 0–100 from breadth, Weinstein Stage 2 share, 63D relative strength and up/down volume, labels it `LEADING` / `IMPROVING` / `WEAKENING` / `LAGGING`, renormalises the weights over whatever a sector actually reports, and publishes the ranking to the prompt, the candidates and the regime strip (persisted as `SectorRotationJson`). The quant filter also computes an accumulation/quality sleeve — **up/down volume ratio 20D**, **Chaikin money flow 20D**, **Kaufman trend efficiency 63D**, **beta 252D vs the PSEi**, **max drawdown 252D**, **tick spread** — plus a barrier hit rate for **each of the four horizons** in one pass, and an **entry-geometry** sleeve: a close **2.5 ATRs above EMA20** costs 6 points on `DAY`/`WEEK`/`MONTH` (a `YEAR` position is not entered for next month's range), while a close inside **−0.5 … 1.0 ATRs of EMA20** and still above a rising `SMA200` earns 5 on `WEEK`/`MONTH`/`YEAR`.
- **Deterministic post-processing.** Every plan is rounded to the official **15-tier** PSE board-lot/tick table with `target > entry > stop`, and sized in **whole board lots** from the desk's real book — the risk budget, free cash, the single-position cap, the sector room and 2% of the name's 20-day turnover — into a server order ticket the terminal renders verbatim. A pick whose **prior stop** or **prior target** was already touched is treated as a closed trade and removed from today's list, so exits are always classified:
  - `INVALIDATED` — close at/below the prior stop
  - `TARGET_HIT` — close at/above the prior target
  - `DISPLACED` — otherwise (or when the model explains it)
- **Dual-model Ollama setup.** A reasoning model ranks the book; an optional cheap model (`OllamaCloud:FastExtractionModel`) runs a compact disclosure/trap pre-pass first, and `OllamaCloud:EmbeddingModel` vectorises knowledge chunks. Both optional passes degrade gracefully — retrieval falls back to BM25 + tag scoring.
- **Daily cadence.** A hosted scheduler recomputes the next 15:35 Asia/Manila trading-day run (weekends and PSE holidays skipped) and produces all four horizons; `POST /api/signals/run-now` is available for manual runs per horizon.


## Repository layout

```
backend/
  PseSignalDesk.slnx
  Directory.Build.props            # shared TargetFramework/Nullable/ImplicitUsings + RestorePackagesWithLockFile
  Directory.Packages.props         # Central Package Management: every PackageVersion lives here
  knowledge-base/                  # curated Markdown grounding library (copied to the API output)
    pse_rules.md                   # board lots, static band, fees, disclosure traps, Weinstein stages
    playbooks/                     # day_week_momentum_vcp, day_week_risk_sizing, month_year_quality_value,
                                   # month_year_ph_macro_sectors, probabilistic_expectancy, asymmetric_wealth_compounding
    docs/engineering-references.md # the deterministic invariants the model may never override
  src/
    PseSignalDesk.Domain/          # entities, enums, PSE board-lot/tick/static-band rules + expectancy maths
    PseSignalDesk.Application/     # vertical slices — one folder per feature, namespace == folder:
      AI/                          # Ollama request/response contracts
      Analytics/                   # backtest, money-manager training, prompt eval, accuracy report, desk memory
      Knowledge/                   # RAG contracts and models
      MarketData/                  # provider contract, batch/DTO models, market mapper, DQR import
      Outcomes/                    # forward-outcome ledger, scorecard, funnel audit
      Portfolio/                   # book, order tickets, correlation haircut, guardrails
      Research/                    # catalog, screener, fundamentals/valuation, ticker research
      Signals/                     # horizons, quant filter, probabilistic edge, pipeline, wave plans, classifier
    PseSignalDesk.Infrastructure/  # EF Core SQLite (Persistence/), live Yahoo/PSE Edge provider (MarketData/ with
                                   # the per-company adapters in MarketData/PseEdge/ and one provider split across
                                   # PseMarketDataProvider.*.cs partials), Ollama clients (AI/ + Knowledge/),
                                   # scheduler (Scheduling/), feed ledger (Diagnostics/)
    PseSignalDesk.WebApi/
      Program.cs                   # composition root only: AddDeskServices() → Build() → UseDeskPipelineAsync()
      Startup/                     # ServiceCollectionExtensions (options, typed clients, rate-limit policies, DI),
                                   # WebApplicationExtensions (0600 hardening, migrations, middleware order, /health,
                                   # the served terminal + its SPA fallback), DatabaseConnection (SQLite path
                                   # resolution + owner-only permissions), TerminalAssets (where the built
                                   # terminal lives; which paths it may never answer)
      wwwroot/                     # absent in the source tree — `npm run package` drops the built terminal here
      Controllers/                 # SignalsController, ScorecardController, TrainingController, MacroCalendarController
                                   # (all [Route("api/signals")]) + SignalControllerHelpers, Research/Portfolio/
                                   # Knowledge/FeedHealth controllers
      Middleware/  Services/       # compliance + 499 + security headers; DeskWorkGate / rate-limit policies
  tests/PseSignalDesk.Tests/       # 855 xUnit cases (854 run + 1 skipped benchmark). Folders mirror the projects:
                                   # Application/<Feature>/ (a golden JSON travels with the test that asserts it),
                                   # Domain/, Infrastructure/, WebApi/
frontend/
  public/          # favicon.svg / favicon.ico (16+32+48) / apple-touch-icon.png / icons/ (192, 512, maskable) —
                   # generated, see `npm run icons`; manifest.webmanifest + sw.js (the installable app shell);
                   # boot-theme.js (pre-paint palette); fonts/ = Outfit (latin subset, OFL 1.1), see `npm run fonts`
  scripts/         # generate-icons.mjs: zero-dependency SVG/PNG/ICO writer driven by src/lib/deskMarkGeometry.ts;
                   # fetch-fonts.mjs: re-download the bundled woff2 + its OFL licence from the Google Fonts API;
                   # package-app.mjs: build → `dotnet publish` → stage the terminal into wwwroot (`npm run package`)
  src/
    api/       # typed fetch client (ApiError + ProblemDetails handling, JSON + FormData bodies)
    components/
      shell/       # TerminalHeader, DeskLogo (the desk mark + its header badge), WelcomeSetupBanner,
                   # BeginnerGuideDialog, KeyboardShortcutsDialog, LegalDisclaimerGate
      signals/     # SignalTable (+ ProSignalCard), AdviceCardList (Simple's signal list), RegimeStrip,
                   # MarketDirectionHero, HowToReadStrip, DropPanel, DriftBadge, VerdictBadge, RiskSizerBar,
                   # InstitutionalSnapshotPanels, QuotationReportImportButton
      scorecard/   # ScorecardDialog + BacktestPanel, ModelTrainerPanel, FunnelAuditPanel, AccuracyBenchmarkPanel
      portfolio/   # PortfolioDialog
      research/    # ResearchDialog, TickerDetailDialog, TickerResearchVaultPanel, CompsScreenerDialog
      knowledge/   # KnowledgeBaseDialog
      ui/          # Radix wrappers: Tabs, Dialog (+ phone bottom sheet / sticky header), Tooltip, Select, Button,
                   # InfoTip, TechnicalDisclosure
    lib/       # formatters, horizons, viewMode, theme, legalConsent, plainAdvice, pseNicknames, sessionSelection,
               # riskSizing, queryCache (SWR client cache), preloaders, cn, shortcuts, howToRead, operatorKey,
               # screenerFilters, deskMarkGeometry (the one candlestick drawing the badge and both icons render from)
    lib/__tests__/ # node:test suites (plainAdvice, institutionalAdvice, screenerFilters, legalConsent, queryCache,
                   # installApp, formatters, deskMark, shortcuts, howToRead, theme, operatorKey); excluded from the
                   # browser build
    types/     # API contract types
```

## Run it

### 1. API

```bash
cd backend
dotnet build PseSignalDesk.slnx
dotnet run --project src/PseSignalDesk.WebApi
```

The API listens on `http://localhost:5236` (see `Properties/launchSettings.json`), applies EF migrations at startup, and creates `pse_signals.db` next to the WebApi project.

Optional Ollama Cloud configuration (environment variables override `appsettings.json`):

```bash
export OLLAMA_API_KEY="..."          # required: there is no offline engine
export OLLAMA_BASE_URL="https://ollama.com"
export OLLAMA_MODEL="deepseek-v4.1-flash"        # reasoning model that ranks the book
export OLLAMA_FAST_MODEL="glm-5.3-flash"         # optional cheap disclosure/trap pre-pass (blank = off)
export OLLAMA_EMBEDDING_MODEL="nomic-embed-text"  # optional knowledge embeddings (blank = lexical only)
```

Every model name must exist in your account's catalogue (`GET https://ollama.com/api/tags`, or
`ollama ls` against the cloud). An unknown **fast** model is logged once and the optional pass is
switched off, so the book still ranks; an unknown **reasoning** model fails the run with `502`.

`OllamaCloud:ReasoningEffort` controls the `think` field (blank leaves the provider default,
`off` disables it, `low`/`medium`/`high`/`max` forward the level). `num_predict` caps the reasoning
trace *and* the answer together, so a thinking model can spend the whole completion budget before it
writes a single JSON character. When that happens the engine logs the stop reason
(`done_reason: length`) and retries that call once with thinking disabled, then keeps that model on
the no-thinking setting for the rest of the run — the book still ranks, and the extra call is
recorded in the run's `modelRetryCount`. Set `OllamaCloud:ReasoningEffort=off` (or raise
`OllamaCloud:NumPredict`) to avoid the retry altogether.

Without a key every `run-now` answers `400` with a configuration problem; the desk never fabricates a ranking.

`run-all` prices the four books in **one** model call. The session prompt prints the tape, the regime,
the breadth, the macro dials and the retrieved rules once, then one `### BOOK: <HORIZON>` section per
horizon carrying that book's candidates, playbooks, yesterday's list and own book state. The engine
sends it with `OllamaCloud:SessionNumCtx` (ships at `65536`), `OllamaCloud:SessionNumPredict`
(default `8192`) and `OllamaCloud:SessionRequestTimeoutSeconds` (default `300`) — the single-book
`NumCtx`/`NumPredict`/`RequestTimeoutSeconds` are unchanged, and each call enforces its own budget.
Every run of that call records the same `promptBatchId` and its `promptBatchSize`, so four identical
token counts read as one bill rather than four. A book the model leaves out (or that fails server-side
validation) is re-asked on its own afterwards, and a session call that fails outright falls back to one
call per book: batching can only ever save tokens, never a book.

Legal and deployment posture (see `LICENSE`, `DISCLAIMER.md`, `PRIVACY.md`, `THIRD_PARTY_NOTICES.md`):

```bash
export Compliance__DeploymentMode="PersonalLocal"   # default; refuses non-loopback callers with 403
export PSEDESK_OPERATOR_API_KEY="..."               # required for mutating calls in LicensedCommercial
export Compliance__RequireOperatorKeyOnReads=false  # licensed mode keys reads by default; false opts out
export Compliance__AllowedHosts="desk.example.ph"   # licensed mode only; overrides the loopback allowlist
export Compliance__ExpensiveRequestsPerHour=30      # hourly ceiling on run-now / backtest / train
export Compliance__SessionRequestsPerHour=6         # hourly ceiling on run-all (one call prices four horizons)
export Compliance__ResearchRequestsPerHour=120      # hourly ceiling on single-ticker research lookups
export Compliance__KnowledgeRequestsPerHour=10      # hourly ceiling on knowledge uploads / reindex (embeddings)
```

**This is not open source.** `LICENSE` grants one personal, non-commercial copy on a machine you
control and nothing else: no redistribution, no hosting for other people, no selling, no derivative
distribution. It also carries the "as is" warranty disclaimer and the liability cap, so the terms
travel with a copy instead of living only in the README.

`PersonalLocal` is the shipping default: any request whose remote address is not loopback is answered
`403` before it reaches an endpoint (a caller with no remote address, e.g. an in-process test host,
counts as loopback). `LicensedCommercial` only flips that check off — it assumes **you** hold the PSE
market-data/redistribution agreement and an SEC licence for whatever you are offering. In that mode
**reads are keyed too**: every mutating verb (`POST`, `PUT`, `PATCH`, `DELETE`) must present the
operator key in `X-PseDesk-Key`, and so must `GET`/`HEAD` unless the operator sets
`Compliance:RequireOperatorKeyOnReads=false`. The flag is unset by default, which means "decide by
mode": `true` in `LicensedCommercial` (otherwise "licensed" silently equals "public read API over
scraped prices") and `false` in `PersonalLocal` (the loopback rule is the boundary and the terminal
has no login to present). `OPTIONS` is never keyed — a browser preflight cannot carry a header — and
`GET /health` stays open for probes. A licensed deployment that terminates its own per-user login in
front should set the flag to `false` **and** accept that its market data is then served to whoever
reaches that proxy; that trade-off is the operator's to make, not this desk's to assume. A missing or
wrong key is `401`, and a blank key in licensed mode falls closed with `503`. The terminal sends the
header itself once `VITE_OPERATOR_API_KEY` is set at build time (see `frontend/.env.example`) — on
writes always, and on reads whenever a key is configured — so the documented mode is reachable from
the UI and not only from `curl`. `Compliance:AllowedHosts` replaces the loopback-only `AllowedHosts`
**only** when the licensed mode is declared, so a licensed deployment can answer to its own host name
without a leftover value ever widening the personal desk. The outbound `User-Agent` is
`MarketData:UserAgent`, so the desk identifies itself honestly to Yahoo and PSE Edge instead of
impersonating a browser.

Three guards keep the "polite, personal, bounded" claim true rather than aspirational. Only **one**
expensive job runs at a time — a second concurrent `run-now`, `run-all`, `train` or `train-all` is
answered `409` immediately instead of queueing behind minutes of work and re-fetching the same
session — and those endpoints share an hourly ceiling (`Compliance:ExpensiveRequestsPerHour`, default
`30`, clamped 1–1000) that answers `429` with `Retry-After` and a ProblemDetails body.
`run-all` prices four horizons in one request, so it has its own, tighter ceiling
(`Compliance:SessionRequestsPerHour`, default `6`, clamped 1–1000): the expensive budget counts
requests, not model calls, and six whole-session runs is at most 24 rankings an hour. A single-ticker
research lookup has its own ceiling (`Compliance:ResearchRequestsPerHour`, default `120`, clamped
1–10000) because walking the catalog would otherwise hammer Yahoo Finance and PSE Edge without ever
touching the run budget, and the knowledge-base writes that spend embedding credit share
`Compliance:KnowledgeRequestsPerHour` (default `10`, clamped 1–1000). `lookbackDays` on `backtest`,
`train` and `train-all` is capped at **1,825 calendar days** (five years) and answers `400` outside
`1..1825`, so one request cannot ask for a century of bars. A human driving four horizons never
notices any of it; a loop cannot hammer the exchange or spend unlimited model credit. Stored-session
reads stay uncapped because they are free.

Two more guards close the drive-by paths. Every mutating request must come from the desk's own
browser origin (the `Cors:AllowedOrigins` list, or the API's own host): CORS only hides a response,
so without this check a page on another site could still press the desk's buttons on loopback. And
the operator key is rate-limited per caller — five wrong `X-PseDesk-Key` values in five minutes
answer `429` with `Retry-After` for the rest of the window, so a constant-time comparison is not an
unlimited guessing oracle. Knowledge uploads additionally accept only `.md`, `.markdown`, `.txt` and
`.pdf`; anything else is a `400` instead of being decoded as text.

Every response also carries `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`,
`X-Frame-Options: DENY`, `Content-Security-Policy: default-src 'none'; frame-ancestors 'none';
base-uri 'none'` and a `Permissions-Policy` that grants no feature; outside Development, an HTTPS
request also gets `Strict-Transport-Security`, and Kestrel's `Server` banner is switched off. The
headers are registered through `Response.OnStarting`, so they are present on the `400`/`403`/`429`/
`499`/`503` bodies the guard, the limiter and the problem-details handler write, not only on `200`.

**Never put this API behind a reverse proxy while it runs `PersonalLocal`.** The loopback refusal
judges `HttpContext.Connection.RemoteIpAddress`, and forwarded headers are deliberately not
processed: a proxy on the same machine would present every external caller as `127.0.0.1` and the
"market data may not be redistributed off this machine" rule would stop protecting anything. If a
proxy ever becomes necessary, terminate it in `LicensedCommercial` mode with a per-user login in
front of it, or add an explicit trusted-proxy allowlist — never a blanket `UseForwardedHeaders`.

One rule is not enforceable in code, so `DISCLAIMER.md` §7 states it plainly: the plain-language cards
are written **as instructions for one self-user** ("buy in this band", "cut here", "lock break-even at
+1R"). Do not pass that output to another person as advice and do not run anyone else's money through
it — that is what turns research tooling into unregistered investment advice under the Securities
Regulation Code. The first-run gate repeats it, and bumping `CURRENT_LEGAL_VERSION` re-prompts every
browser.


Live feed tuning lives in the `MarketData` section (`YahooFinanceBaseUrl`, `PseEdgeAnnouncementsUrl`, `PseEdgeCompanyDisclosuresUrl`, `DisclosurePagesToScan` = 2, `DisclosureCompanyFanoutLimit` = 25, `EnablePseEdgeHistory` = true, `PseEdgeChartUrl`, `PseEdgeSymbolSearchUrl`, `PseEdgeCompanyPageUrl`, `PseDailyQuotationUrlTemplates` = `[]`, `Us10YahooSymbol` = `^TNX`, `BrentYahooSymbol` = `BZ=F`, `EpheYahooSymbol` = `EPHE`, `LookbackCalendarDays` = 420, `MaxConcurrency` = 8, `RequestTimeoutSeconds` = 15). `DisclosureCompanyFanoutLimit` is how many screened candidates get their own Edge company page each run; `0` disables the per-company pass and leaves only the market-wide scrape. The typed client runs on one pooled, decompressing `SocketsHttpHandler`, the session's charts, FX series, Edge pages, DQR and macro dials are fetched in a single fan-out once the index has fixed the session date, and repeat requests within ten minutes (charts, Edge history and the company disclosure pages) / five minutes (the market-wide Edge pages) are served from the in-process `MarketDataCache` instead of the network.

The `OllamaCloud:ApiKey` in `appsettings.json` is deliberately blank; put yours in user-secrets instead of the repository:

```bash
cd backend/src/PseSignalDesk.WebApi
dotnet user-secrets set "OllamaCloud:ApiKey" "..."
```

Knowledge-base tuning lives in the `KnowledgeBase` section (`RootPath` = `knowledge-base`, `MaxSnippets` = 10, `MaxChunkCharacters` = 1600, `EnableEmbeddings` = true, `IndexOnStartup` = true). The built-in Markdown library is parsed, hash-compared and indexed into SQLite at startup; set `KnowledgeBase__EnableEmbeddings=false` to index and retrieve without calling the embeddings endpoint.

### 2. Terminal

```bash
cd frontend
npm install
npm run dev     # http://localhost:5173
```

`VITE_API_BASE_URL` overrides the API base (see `.env.example`); CORS is pre-configured for `http://localhost:5173`. Unset, the dev server talks to `http://localhost:5236` and a **built** bundle talks to its own origin — which is what `npm run package` relies on, since the API then serves the terminal itself (see *Install it as an app* below). `VITE_OPERATOR_API_KEY` adds the `X-PseDesk-Key` header on writes and, whenever it is set, on reads too — the personal loopback desk needs no key, so a blank value changes nothing.

The terminal opens behind a first-run **legal gate**, then in **Simple** mode. `Simple | Pro` (`psedesk.viewMode`) persists per browser, the palette follows the local clock (**light 06:00–18:00**, dark overnight, with no stored choice), dialogs become bottom sheets below `sm`, and the same run reflows from a 320px phone to a 2560px desktop without a second endpoint or component tree. A first-visit *three steps to read this screen* strip sits above the list (dismissed once, remembered in `psedesk.howToReadDismissed`, and restorable from the footer), and every action has a keyboard accelerator — `1`–`4` horizons, `R` run, `K` research, `C` compare, `T` trades, `D` scorecard, `S`/`P` view, `G` guide, `?` the shortcut sheet — documented by `src/lib/shortcuts.ts`, which the help sheet, the guide and each control's `aria-keyshortcuts` all read, so a key can never be bound but undocumented. `npm test` runs the dependency-free `node:test` suites over the React-free `lib/` layer (advice/labels, institutional advice, the comps/screener filters, shortcuts, the "how to read" preference, the automatic day/night palette, legal consent, the SWR cache, formatters, the operator-key header, the install offer and its service-worker gate, and the desk mark); `npm run build` is the UI gate.

The tab icon is not a hand-drawn asset: `src/lib/deskMarkGeometry.ts` describes the mark once (three ascending candlesticks on a 32-unit grid), `DeskLogo` renders it in the header in `currentColor`, and `npm run icons` rasterises the same geometry into `public/favicon.svg`, `public/favicon.ico` (16/32/48, PNG-compressed entries) and `public/apple-touch-icon.png` (180px, full-bleed because iOS masks it and paints transparent corners black). Re-run `npm run icons` after touching the geometry — the command needs no dependency, it writes PNGs through `node:zlib` and the ICO container by hand.

The typeface is **Outfit** (variable 100–900), served from `public/fonts/` rather than from a font CDN: the woff2 is bundled, `index.html` preloads it, and `npm run fonts` re-downloads the `latin` subset plus its OFL licence from the Google Fonts API if you ever want to move the font forward. Bundling is what keeps the privacy notice literal — a page load talks to nothing but the API — and the font file ships under the SIL Open Font License with `public/fonts/OFL.txt` beside it. The peso sign, the `▲ ▼` direction glyphs and `→` are not covered by any Google-served Outfit subset (measured against the upstream cmap: 360 glyphs, none of those), so those few characters render from the reader's system font beside Outfit digits; the rest of the UI — all copy, tickers and the digits of every price — is the bundled face.

#### Install it as an app

The terminal is installable — its own window, its own icon, no address bar — once the API serves it.
One command does both halves: it builds the bundle, publishes the API, and stages the bundle into
the API's `wwwroot`.

```bash
cd frontend
npm run package                       # -> ../artifacts/psedesk (needs the .NET 10 runtime)
npm run package -- --self-contained  # bundles the runtime too; runs on a machine with no SDK
```

```bash
./artifacts/psedesk/PseSignalDesk.WebApi     # Windows: PseSignalDesk.WebApi.exe
```

Open `http://localhost:5236` and press **Install** (Chrome/Edge, desktop or Android); on iPhone and
iPad, Safari's Share → **Add to Home Screen** is the only route, so the desk prints those steps
instead of a button it cannot honour. The *More* menu and the phone's *Desk controls* sheet carry
the same install action and retire it once the app is installed. One process now serves the
terminal **and** its API, so every request is same-origin and the app follows whatever port the
operator runs it on: a built bundle has no baked-in API URL. Set `VITE_API_BASE_URL` only to point a
build at an API that lives somewhere else.

The app-shell service worker (`public/sw.js`) caches the **shell only** — HTML, hashed bundle,
fonts, icons. It never caches `/api`, `/health` or `/openapi`: an offline launch still opens the
terminal and every fetch then fails visibly, because a cached quote would be a fabricated price.
Installing the desk does not free it from the API — the installed app *is* the local desk, and the
local desk needs its process. The packaged folder holds everything (SQLite book, knowledge library,
logs), so deleting it removes every trace of the desk.

### 3. First live run

```bash
curl -X POST "http://localhost:5236/api/signals/run-now"
curl -X POST "http://localhost:5236/api/signals/run-now?date=2026-11-24&horizon=DAY"
curl -X POST "http://localhost:5236/api/signals/run-all"                      # all four horizons, one gate
```

`run-now` without a date means **today in Asia/Manila** (the provider then re-dates the run to the newest real session in the fetched batch, so a weekend or holiday run cannot invent a session); pass `date=YYYY-MM-DD` to re-run a stored day. `horizon` defaults to `WEEK` and accepts `DAY`, `WEEK`, `MONTH`, `YEAR`.

A session the desk has already priced is **reused**: `run-now` answers the stored book with
`"reused": true` and spends nothing, and `run-all` reuses the horizons that exist while pricing only
the missing ones. Pass `force=true` to regenerate deliberately. The terminal does that for a past
session ("Re-run This Day") but not for the latest one, so a double-click can no longer buy the same
ranking twice; the 15:35 scheduler always regenerates, because its stamp is the session's
authoritative book.

The provider resolves the real session date from the newest `PSEI.PS` bar, requires USD/PHP within 7 days of it, needs at least 10 tickers with enough bars on that same session, and then persists candles + metrics + the model's ranked list with server-computed odds, verdicts, a bear case and an open ledger entry. Re-running the next trading day is what produces `NEW`/`HELD`/`UPGRADED`/`DOWNGRADED`, the three drop categories and the first graded outcomes — the drift and the scorecard are real history, not scripted data.

```bash
curl "http://localhost:5236/api/signals/scorecard?horizon=WEEK"
```

The scorecard reads the stored ledger only (no network): win rate, expectancy in R, profit factor, Brier score, calibration buckets, the TRADE / SMALL_SIZE / WATCH_ONLY breakdown and the recent resolved picks. It stays empty until picks actually resolve.

The funnel audit answers the other half of the same question — what the screen refused:

```bash
curl "http://localhost:5236/api/signals/funnel?horizon=WEEK"
```

It reports the picked, ranked-but-not-picked and excluded cohorts side by side, the refusal reason behind every disposition, the same names banded by 20-day turnover so the PHP 5M floor can be re-tested, and the worst losses it avoided against the best winners it missed. It is a control group: its rows never enter the scorecard's KPIs, its Brier score or its verdict counts. Empty until a screening run has executed since the funnel table was added.

The accuracy report answers the one question neither of those can:

```bash
curl "http://localhost:5236/api/signals/accuracy"
```

One payload for all four books: the live ledger, the endorsed-only record (TRADE + SMALL_SIZE), the funnel lift, the five-year holdout, the newest stored LLM-versus-Quant benchmark and a market-direction call re-graded from the stored tape — under five readiness gates (`SAMPLE_SIZE`, `POSITIVE_EXPECTANCY`, `CALIBRATION_HONEST`, `LLM_BEATS_QUANT`, `HOLDOUT_EDGE`) and one verdict. A gate is `PASS` only on evidence that exists, `PENDING` when the measurement is missing and `FAIL` when the evidence is negative, so a thin book reads "not proven yet" instead of a flattering zero. The verdict is `PROVEN` when every gate passes, `FAILING` when one fails and `UNPROVEN` otherwise.

Every LLM-versus-Quant benchmark is persisted, so a run can be compared with the one before it and the `LLM_BEATS_QUANT` gate cites the newest one. Each run grades **three** books, not two: the LLM ranker, the deterministic Quant Top-10, and a **veto arm** — the screen's own order restricted to the names the model endorsed, so the model can only strike names off and never promote one past the screen. The names it struck off the screen's top ten are priced and graded on the same barrier ladder, which turns "was the model right to refuse it?" into a measured `vetoPrecisionPct` instead of an opinion; a run that refused nothing reads as the plain screen again, and an unresolved refusal reads as not measured (never a flawless zero).

```bash
curl "http://localhost:5236/api/signals/eval-llm?horizon=WEEK&limit=10"
curl -X POST "http://localhost:5236/api/signals/eval-llm?horizon=WEEK&sessions=5"   # one paid model call
```

### 4. Curate the knowledge base

```bash
curl http://localhost:5236/api/knowledge                       # list indexed documents
curl -X POST http://localhost:5236/api/knowledge/reindex       # re-scan knowledge-base/ (hash-aware)
curl -F "file=@notes.md" -F "title=My research note" \
     -F "horizons=week,month" -F "categories=risk,technical" \
     -F "confirmRightsAndCloudProcessing=true" \
     http://localhost:5236/api/knowledge/upload                # Markdown, TXT or PDF (<= 20 MB)
curl -X DELETE http://localhost:5236/api/knowledge/7           # 204 for uploads, 409 for built-ins
```

Every upload must set `confirmRightsAndCloudProcessing=true`. Unset, the endpoint answers `400`:
indexing a document and retrieving it into a prompt both copy its text, and the passages are sent to
the configured Ollama Cloud model. Upload only material you have the rights to index — your own
notes, a document you licenced, or public-domain text — and never a book, report or feed you merely
have access to. Built-in documents are immutable from the API — edit the Markdown file and re-index
instead. Uploads are append-only today (a re-upload gets a new slug), so delete the superseded one.

### 5. Import the official Daily Quotation Report (foreign flow)

```bash
# After the close: the exchange's DQR is the only public source of net foreign flow.
curl -F "file=@dqr-20261124.pdf" -F "date=2026-11-24" \
     http://localhost:5236/api/signals/quotation-report
```

The session must already exist (run the pipeline for that day first), otherwise the endpoint answers `404`; an unreadable file, a missing file and anything that is not `.pdf/.csv/.txt/.tsv` answer `400`, and the 25 MB limit is enforced before parsing. On success the response reports the session date, `source: "pse-dqr-upload"`, the market-level net foreign flow, how many stored tickers matched, how many metrics changed and which tickers were suspended. The stored snapshot keeps its macro dials, breadth, FX and rotation — the upload only owns foreign flow (plus a synthetic `TRADING_HALT_RISK` disclosure for suspended rows). The terminal's **Import DQR** button posts the same request and refreshes the dashboard.

To let the provider fetch the report by itself, configure one or more date-addressed URLs (`{yyyy}`,
`{MMddyyyy}` or `{MMddyy}` tokens). The exchange publishes no stable date-addressed URL, so only point
this at an endpoint you are entitled to read — your own copy on a local file server, or a licensed
PSE market-data feed. A third-party mirror of the exchange's report is not permitted here: serving it
would redistribute PSE market data without a redistribution agreement.

```bash
export MarketData__PseDailyQuotationUrlTemplates__0="http://localhost:8080/pse/dqr-{MMddyyyy}.pdf"
```

### 6. Research, replay and the paper blotter

```bash
# On-demand deep dive for any PSE ticker (catalog or not)
curl "http://localhost:5236/api/research/SM?horizon=WEEK"

# Causal walk-forward replay of the horizon's own rules
curl "http://localhost:5236/api/signals/backtest?horizon=WEEK"

# The book: settings, open positions marked to the last stored session, closed ledger
curl http://localhost:5236/api/portfolio
curl -X PUT http://localhost:5236/api/portfolio/settings -H 'Content-Type: application/json' \
     -d '{"maxRiskPerTradePct":1.0,"maxPortfolioHeatPct":6.0}'

# Log a trade the server already sized (shares must be whole board lots on the tick grid)
curl -X POST http://localhost:5236/api/portfolio/trades -H 'Content-Type: application/json' \
     -d '{"ticker":"SM","shares":10,"entryPrice":800,"stopLoss":760,"targetPrice":880,"horizon":"WEEK","edgeVerdict":"TRADE"}'

curl -X PATCH http://localhost:5236/api/portfolio/trades/1/stop -H 'Content-Type: application/json' -d '{"stopLoss":807.5}'
curl -X POST  http://localhost:5236/api/portfolio/trades/1/close -H 'Content-Type: application/json' -d '{"exitPrice":880}'
```

The blotter is paper-only: no broker connection, no order routing. It exists so the desk's sizing rules can be exercised and audited — cash is debited with the buy leg, credited with the net sell proceeds, and every refusal (heat cap, position cap, non-lot shares, off-grid price, stop above the last close) comes back as a `400` `ProblemDetails` naming the rule.

## API

| Method | Route | Purpose |
| --- | --- | --- |
| `GET` | `/api/signals/latest?horizon=WEEK` | Latest run + regime strip + available dates for a horizon |
| `GET` | `/api/signals/by-date?date=YYYY-MM-DD&horizon=WEEK` | Run/snapshot for a specific trading day |
| `GET` | `/api/signals/dates?horizon=WEEK` | Stored sessions (merged snapshots + runs) |
| `GET` | `/api/signals/ticker/{symbol}/history?horizon=WEEK` | Rank/conviction/level history for one ticker (incl. odds and realized R) |
| `GET` | `/api/signals/scorecard?horizon=WEEK` | Forward-outcome scorecard: win rate, expectancy, profit factor, Brier calibration, verdict breakdown, recent resolved picks |
| `GET` | `/api/signals/funnel?horizon=WEEK` | Screening-funnel audit: three graded cohorts (picked / ranked-not-picked / excluded), per-disposition reasons, liquidity-floor sensitivity bands, worst avoided losses and best missed winners — a control group, never part of the scorecard |
| `GET` | `/api/signals/accuracy` | Cross-horizon accuracy and readiness: four books × five PASS/FAIL/PENDING gates, the endorsed-only record, funnel lift, holdout, newest stored benchmark and re-graded market-direction calls |
| `GET` | `/api/signals/eval-llm?horizon=WEEK&limit=10` | Persisted LLM-versus-Quant benchmark history for one book, newest first |
| `POST` | `/api/signals/eval-llm?horizon=WEEK&sessions=5` | Run one walk-forward benchmark (one paid model call) and **store it before answering** (`400` no key, `502` generation, `409` a run already in progress) |
| `GET` | `/api/signals/backtest?horizon=WEEK` | Causal walk-forward replay of the horizon's own rules (multi-slot equity curve, benchmark/alpha, drawdown, expectancy, trades) |
| `GET` | `/api/signals/model?horizon=WEEK` | Learned money-manager book(s): status, held-out scores, factor weights |
| `POST` | `/api/signals/train?horizon=WEEK` | Refit one horizon's model from the live tape (`503` on an empty feed) |
| `POST` | `/api/signals/train-all` | Refit all four books |
| `GET` | `/api/signals/desk-memory?horizon=WEEK` | Realized record, sector memory, recent stop-outs and the learned factors |
| `GET` | `/api/signals/macro-calendar` | Baseline + operator macro & index-rebalance calendar events |
| `POST` | `/api/signals/macro-calendar` | Add an operator macro/catalyst event (`HIGH`/`MEDIUM`) |
| `DELETE` | `/api/signals/macro-calendar/{id}` | Remove an operator event (`409` for protected built-in events) |
| `GET` | `/api/research/catalog` | The **listed universe** as naming metadata (ticker, company, sector) — read live from the exchange directory, the same 283-name list the screen ranks, so the search box cannot advertise a smaller market than the screen trades |
| `GET` | `/api/research/screener?date=…&horizon=WEEK` | Tier 2 interactive Valuation & Factor Comps Screener: cross-section vs sector medians, insiders, DQR streaks, Vault notes |
| `GET` | `/api/research/notes?ticker=…&asOfDate=…` | Point-in-time Ticker Research Vault entries (`CHANNEL_CHECK`, `EARNINGS_QA`, `MANAGEMENT_CALL`, `OPERATIONAL_KPI`, `THESIS_MEMO`) |
| `POST` | `/api/research/notes` | Create a Ticker Research Vault entry (requires `confirmNoMnpi=true`) |
| `PUT` | `/api/research/notes/{id}` | Update an existing Ticker Research Vault entry |
| `DELETE` | `/api/research/notes/{id}` | Delete a Ticker Research Vault entry |
| `GET` | `/api/research/{symbol}?horizon=WEEK&averageCost=…&shares=…` | On-demand deep dive: live plan, odds, order ticket, flags, disclosures, pre-mortem; optional held-position verdict |
| `GET` | `/api/portfolio` | Book summary: settings, mark-to-market positions, heat, closed ledger, exit alerts |
| `PUT` | `/api/portfolio/settings` | Update capital and the risk caps (validated) |
| `GET` | `/api/portfolio/order-ticket?entry=…&stop=…&target=…` | Server-sized ticket for an arbitrary plan |
| `POST` | `/api/portfolio/trades` | Log a position ("Take trade"); `201` with the marked position |
| `PATCH` | `/api/portfolio/trades/{id}/stop` | Raise the live stop (e.g. to the break-even tick) |
| `POST` | `/api/portfolio/trades/{id}/close` | Close at a fill price and settle the ledger |
| `POST` | `/api/portfolio/trades/{id}/trim` | Bank part of a position: whole board lots on both legs, own `CLOSED` slice |
| `POST` | `/api/signals/run-now?date=...&horizon=WEEK&force=false` | Fetch live data, run the pipeline, grade open picks, persist the run; a stored session is reused (`reused: true`) unless `force=true` |
| `POST` | `/api/signals/run-all?date=...&force=false` | Price the whole session (DAY, WEEK, MONTH, YEAR) under one busy-gate and one cache invalidation, reusing the books already stored and ranking the missing ones in a single model call |
| `POST` | `/api/signals/eval-llm?horizon=WEEK&sessions=…&lookbackDays=…` | Offline walk-forward benchmark of the LLM ranker, the deterministic Quant Top-10 baseline **and the veto arm** (the screen's order restricted to the model's endorsements, with the refused names graded too) (1–20 sessions, one paid model call each, so it is under the expensive-endpoint budget and the single-job gate) |
| `POST` | `/api/signals/quotation-report` | Multipart upload of the official PSE Daily Quotation Report (PDF/CSV/TXT/TSV, ≤ 25 MB, optional `date`) to fill in net foreign flow |
| `GET` | `/api/knowledge` | Indexed knowledge documents with horizons/categories/chunk counts |
| `POST` | `/api/knowledge/reindex` | Re-scan `knowledge-base/` (content-hash aware) |
| `POST` | `/api/knowledge/upload` | Multipart upload (Markdown/TXT/PDF, ≤ 20 MB, optional `tickers` CSV scoping) |
| `DELETE` | `/api/knowledge/{id}` | Remove an upload; `409` for built-in documents |
| `GET` | `/health` | Liveness probe |
| `GET` | `/api/health/feeds` | Per-upstream feed ledger: what each feed answered in the last run (`Ok` / `Degraded` / `Failed` / `Unknown`), the latest stored session, and the configuration that explains an unobserved feed |

Failures use RFC 7807 `ProblemDetails`: `400` missing Ollama key, bad input, empty or oversized upload, unsupported quotation-report type or an unreadable report, **portfolio rule violation** (heat cap, position cap, non-lot shares, off-grid price, stop above the last close), `502` signal generation (model returned no tradeable pick), `503` market data, disclosure feed, research or backtest history unavailable, `404` unknown session/document (including a quotation report for a session that was never stored), `409` protected built-in document, `409` a run or training job already in progress, `429` too many expensive requests (with `Retry-After`). A client-aborted request is rethrown as cancellation and answered `499`, never converted into a fake batch.

## Tests

```bash
cd backend && dotnet test PseSignalDesk.slnx    # 854 passing + 1 skipped (manual replay benchmark)
cd frontend && npm test                       # 120 passing (node:test, no DOM)
cd frontend && npm run build                  # tsc --noEmit + vite build
```

Package versions live in one place: `backend/Directory.Packages.props` holds every
`PackageVersion` (Central Package Management), so a `.csproj` names a package without repeating its
version, and `backend/Directory.Build.props` shares the `TargetFramework`/`Nullable`/`ImplicitUsings`
settings. Restore is pinned: the same props file sets `RestorePackagesWithLockFile`, so each project
ships a `packages.lock.json` covering its transitive graph and `dotnet restore --locked-mode` fails
instead of silently resolving a different version.

The suite is offline (HTTP is stubbed, never opened) and covers the 15-tier PSE board-lot table and plan-normalisation invariants (incl. static band and net R:R), board-lot share sizing, the expectancy layer (net reward/risk per share, break-even rate, expected value, Quarter-Kelly, risk-budget sizing, order tickets), the pod-shop ticket governor (edge/volatility/drawdown multipliers, sector caps and room, no averaging down, TCA slippage and execution guidance), the sector rotation service (composite ranking, weight renormalisation, acceleration footprint, quadrant bands and lookup), the probabilistic edge service (base-rate shrinkage, barrier-geometry blend, bounded tilts, dividend tilt, `DAY` ATR penalty, per-horizon base rates, sector and accumulation tilts, tick-spread and slippage fees, walk-forward calibration offset, verdict gates, cash posture), the paper blotter (sizing against equity, cash ledger, stop/close bookkeeping, drawdown peak and posture, sector exposure, rule violations, no phantom stop-out before a session prints), the research service (live chart, stored-session fallback, an under-200-session live series never padded, catalog membership, tick-valid plan, clamped DAY band, PSEi-relative factors, the stored sector dial, both 503 shapes) and the causal-backtest service (prefix-only evaluation, no look-ahead, stop wins ties), the forward-outcome ledger (barrier walk, conservative same-bar tie, expiry, realized R, scorecard aggregation), the **screening-funnel audit** (one row per screened name, the liquidity/trap/cap/model attribution behind each refusal, a refused name graded on the same ATR ladder and fee identities as a pick, a plan-less name never graded, and a refused or invented name never reaching the scorecard or the pick count), RSI/ATR/EMA/SMA math plus relative strength, volatility contraction and market breadth, the liquidity floor and pre-score bands, disclosure classification and trap flags, JSON-fence/prose parsing plus contract validation, pipeline behaviour (knowledge retrieval, drift recomputation, deterministic drop classification, resolved-position exclusion, hard-trap/unknown-ticker/thesis-less discarding, `DAY` clamping and citation intersection, server-owned odds and bear-case fallback, failure when no valid pick remains, market-data-missing errors), the knowledge layer (front matter, chunking, hash stability, mandatory-guardrail injection, horizon/trap boosts, delete protection, upload scoping, re-index idempotence), the live provider (chart parsing, dividends, tick rounding, stale-session/404/non-2xx/empty-PSE-Edge failures, caller cancellation, macro dials that stay `null` on failure and a live DQR overlay tagged `pse-dqr-live`), the Daily Quotation Report parser (CSV/TSV/whitespace layouts, accounting negatives, suspension blocks, garbage/scanned-PDF degrades to empty) with the upload service against real in-memory SQLite (foreign overlay, macro dials preserved on re-save, pre-score recompute for changed rows, 404/400 paths), and the prompt builder's per-horizon, breadth, cross-asset, probability-input, provenance and unreported-dial handling. Newer suites cover the **learned money manager** (residual fit, purged/embargoed split, Brier/log-loss/expectancy promotion gate, ±6pp tilt, Kelly rebasing, `NeedsBootstrap`, and the observable-coverage floor that keeps a factor the training slice barely reported at a zero weight with a neutral mean and unit scale), the **live drift policy** (standard errors, gap thresholds, 1.00/0.65/0.35/0.00 multipliers, hysteresis) and its **production wiring** (a halted book persists its verdict and sizes zero shares, a prior-priced book stays stable without writing, the window is capped at the last 30 graded picks, and a horizon-less ticket is never throttled), the **point-in-time scoping** and **median-liquidity** gates, the **market call and wave plans** (pillar summing, bearish override, chase ceiling, holding ladder, trim legality), the **compliance guard** (loopback refusal, constant-time operator key, health bypass) and the **rights attestation** on uploads. The **output-equivalence harness and the download cache** layer: `SyntheticMarketFixture` + `GoldenSnapshot` replay a seeded tape through all four horizons and through `EvaluateStock` and compare the result byte-for-byte with checked-in JSON (`PSEDESK_UPDATE_GOLDEN=1` records a new baseline), while `MarketDataCacheTests` pins the shared-task guarantee, the never-served failure, the per-caller abort that cannot cancel a shared download, the TTL refetch, `Clear` and the oldest-entry eviction. The **per-company disclosure fan-out** suite is `PseEdgeCompanyDisclosuresTests`, which pins the `cmpy_id` resolution, the `?keyword=` route (never a bare `search.ax` query), the rolling window, a row the parser cannot date being dropped rather than back-dated, a company with no page counting as a skip rather than a failure, the `0` rollback, the fan-out cap with distinct ids and the ten-minute cache, while `QuantitativeFilterServiceTests`, `SignalPipelineServiceTests` and `PseMarketDataProviderTests` add the pre-trap selection order, a rights offering that only the candidate's own company page names dropping it before the model, and the captured live disclosure row. Recent suites include the **PSE Edge dividends table**: `PseEdgeDividendsTests` pins the `COMMON`-only filter (the preferred `JFCPB` row beside it is ignored), every rate spelling the exchange prints (`Php2.11`, `Php 0.11`, `P0.133/Share`, `Php0.11733697`, a bare `0.63`), `N/A`/percentage/prose rejection, an ex-date that has not gone ex yet, one-circular-one-declaration with same-ex-date summation, `no data.` as a skip rather than a zero yield, `500` as a soft failure, the `EnablePseEdgeDividends` rollback and the six-hour cache; `LearnedEdgeModelTests` pins the 12 → 14 feature append (a stored 12-key fit still prices identically) and `QuantitativeFilterServiceTests` pins the entry-geometry sleeve (chase penalty, YEAR exemption, pullback bonus and the rising-200D requirement). The **correlation haircut** has its own suite, `PortfolioCorrelationServiceTests`: identical return series correlate at 1.0 and halve the risk, a mirrored series is a hedge at −1.0 and is never haircut, the bands are proven with series built from two orthogonal signals (so 0.95 / 0.80 / 0.40 are the *design* correlations and map to 0.50x / 0.75x / 1.00x), while a thin overlap, a flat series, an unknown ticker, an empty book and a same-ticker pyramid all return 1.00x, and `BuildCloseSeries` drops a row dated after the book's own session so a replay cannot read a future price. The frontend suite is plain `node:test` over the React-free `lib/` layer — advice and label copy, legal consent and the SWR cache contracts — so there is no component/DOM harness: `tsc --noEmit` + `npm run build` are the UI gate.


## Debugging in VS Code

`.vscode/launch.json` ships three configurations and `.vscode/tasks.json` the matching build tasks:

- **API: PseSignalDesk.WebApi** — builds the solution, then launches the API on `http://localhost:5236` with `ASPNETCORE_ENVIRONMENT=Development`.
- **API: attach to running process** — attach to a `dotnet run` instance.
- **Terminal: Chrome (run `npm run dev` first)** — attaches the browser debugger to the Vite dev server (`webRoot` = `frontend/`).

**"TaskCanceledException … was not handled in user code" while debugging the API is expected.** It comes from `RequestCancellationMiddleware`: when a client abandons a request (React StrictMode's development remount, closing the tab, switching date/horizon mid-load), the token passed to EF Core is cancelled and SQLite reports it as `TaskCanceledException` from `RelationalConnection.OpenInternalAsync`. The middleware answers `499 ClientClosedRequest` and logs at Debug — nothing fails. The terminal avoids the common case by deferring its first fetch by one macrotask, so StrictMode's simulated remount cancels the timer instead of a live request. If a deliberate mid-flight abort still pauses the debugger, set `"justMyCode": false` in that launch configuration (it then stops only on truly unhandled exceptions).

## Notes and limitations

- **All four horizons are live.** `DAY`, `WEEK`, `MONTH` and `YEAR` each get their own run per session, their own mandate (`HorizonProfile`) and their own drift chain. `DAY` plans are additionally clamped inside the PSE static band and must clear a fee-adjusted R:R of at least 2.0.
- **Market data is live and fail-fast.** `PseMarketDataProvider` reads Yahoo Finance charts for FX and the macro dials, and **PSE Edge daily history for every PSE series** (Yahoo no longer publishes `{TICKER}.PS`, so a run that trusted it alone could not build a session; `EnablePseEdgeHistory` = false restores the Yahoo-only contract). Both hosts are unofficial and may change shape or rate-limit; when they do, the run answers `503` rather than falling back to anything invented. Edge's peso value traded becomes share volume through `VALUE / ((HIGH+LOW+CLOSE)/3)`, so `Close × Volume` still equals the official turnover the PHP 5M floor is measured on. Tickers with a 404, too few bars or no bar on the PSE session date are skipped with a warning that names both feeds; fewer than 10 surviving names fails the run. The DQR fetch, the second Edge listing and the nine macro dials are exempt from that rule by design: they log a warning, leave the affected figure `null` and let the live tape through.
- **The odds are a calibrated prior, not a promise.** History shorter than 60 bars leaves the empirical hit rate at `null`, so the probability falls back to the horizon's neutral prior (`DAY` `0.34`, `WEEK` `0.37`, `MONTH` `0.39`, `YEAR` `0.38`), blended 50/50 with the barrier geometry and then nudged by bounded factor tilts (clamped to `[0.05, 0.95]`). The empirical rate itself is shrunk toward that prior using the **effective** sample — `trials / forward-window`, the number of non-overlapping bets the tape could have made — so a sweep of 90–99%-overlapping windows cannot claim independent-trial confidence; with a 126-bar `YEAR` window the prior stays in charge. Only the scorecard's Brier score and realized expectancy can tell you whether it is any good — that is why the ledger exists.
- **The screen's refusals are recorded *and* published.** Every name the quant screen evaluates is persisted per run with the disposition that decided its fate (`EXCLUDED_LIQUIDITY` / `EXCLUDED_HARD_TRAP` / `EXCLUDED_STOP_OUT_COOLDOWN` / `EXCLUDED_RANK_CAP` / `CANDIDATE_NOT_PICKED` / `MODEL_DISCARDED_*` / `PICKED`), the plain-words reason, the turnover figures the floor actually tested and the reference ATR plan — then graded in R by the same resolution pass a pick goes through. `GET /api/signals/funnel?horizon=` returns that cohort as a control group: three graded cohorts (picked / ranked-but-not-picked / excluded), a per-disposition table with the commonest refusal reasons, a **liquidity-floor sensitivity** table that bands the same names by `min(average, median)` 20-day turnover (`< ₱1M` / `₱1M–₱3M` / `₱3M–₱5M` / `≥ ₱5M`) so the PHP 5M threshold can be re-tested against what it refused, and the five worst avoided losses plus five best missed winners (refused rows only). The scorecard sheet's "Screening funnel" tab renders it. Two deliberate limits: a funnel row is **never** a bet (it never reaches `SignalItems`, the scorecard, the Brier score, the calibration offset, the verdict counts or the prompt's `DESK_TRACK_RECORD`, and `ResolveOpenSignalsAsync` still returns the pick count only), and a name the provider dropped before the screen — fewer than 200 bars, no bar on the session date, a stale Edge close — has no row at all, so the funnel measures the *screen*, not the feed. There is no retention policy yet: the table grows by ~1,100 rows a session (~283 names × four horizons), trivial for SQLite, and it disappears with the same file deletion as everything else.
- **Picks stored before the probabilistic migration are inert.** They carry `winProbability = 0`, `edgeVerdict = WATCH_ONLY` and an empty bear case; the UI labels them "re-run the pipeline" instead of showing a fake forecast. The verdict breakdown counts them separately until a fresh run replaces them.
- **Net foreign flow needs the official report.** The exchange does not publish a stable, date-addressed DQR URL, so `MarketData:PseDailyQuotationUrlTemplates` ships empty and the columns stay `null` (UI `—` / `unreported`, quant score normalised over the 85 verified technical points) until an operator uploads the report or configures an endpoint they are entitled to read (a third-party mirror is not permitted — see `THIRD_PARTY_NOTICES.md`). The upload only overlays foreign flow and suspension flags; breadth keeps the pipeline's own measurement. A missing or unreadable report is never stored as a zero.
- **The macro dials are context, not signals.** All nine are best-effort Yahoo series — `^TNX`, `BZ=F`, `EPHE`, `DX-Y.NYB`, `^VIX`, `^IRX`, `EMB`, `GC=F`, `HG=F`: a stale (older than 7 calendar days), missing or renamed symbol leaves that tile `—`, and nothing in the verdict or the sizing depends on them.
- **Grounding degrades, invariants do not.** If the knowledge base is empty, the embedding model is unavailable or the fast-extraction pass fails, the run continues (logged, lexical or ungrounded prompt) — but tick rounding, the static band, net R:R, board-lot sizing, odds, verdicts, the bear-case fallback, citation filtering, drift and drop classification are always enforced.
- **Knowledge uploads are append-only and gated, not multi-user.** A re-upload creates a new slug, so delete the superseded one. The API refuses non-loopback callers in the default `PersonalLocal` mode, every upload must carry the rights/cloud-processing attestation, and in `LicensedCommercial` mode writes require the operator key — but there are still no user accounts, roles or per-document ownership.
- **Installing the desk is not hosting it.** `npm run package` produces a folder that serves the terminal and its API from one loopback process, and the browser's *Install* then gives that page its own window and icon. Nothing about that changes who may reach it: `PersonalLocal` still refuses every non-loopback caller with `403`, the packaged folder is one personal copy, and handing the app to someone else needs the PSE market-data agreement and SEC licensing described in `LICENSE`, `DISCLAIMER.md` and `PRIVACY.md`. The installed app also works only while that process runs — the service worker caches the shell, never a price.
- **The blotter is paper-only.** No broker, no order routing, no live fills: the entry is priced at the planned level, the close uses the price you supply, and everything between is marked to the latest stored session. It is a sizing and discipline harness, not an execution venue, and it shares the same SQLite file as the runs.
- **Research and replay need history.** `GET /api/research/{symbol}` and `GET /api/signals/backtest` answer `503` with the upstream reason when the feed has fewer bars than the horizon (or the 200-day regime) requires; they never substitute a synthetic series or a partially filled curve. A symbol that cannot be a PSE ticker at all (longer than 10 characters, punctuation the exchange does not use, or no letter) is answered `400` before any upstream call, so a typo costs nothing; a well-formed name the tracked catalog does not carry still goes to the feed, because research is deliberately open to any PSE listing.
- **The trading calendar is a hand-maintained table.** Fixed holidays are computed from a fixed list for every year, but the movable observances (Chinese New Year, Holy Week, both Eids, National Heroes Day) are explicit proclamation dates for 2025–2027. Review `PseTradingSessionRules.MovableHolidays` every January: a year with no entry falls back to the fixed dates and the scheduler would treat those days as sessions. A unit test fails once next year has no entry, so the review cannot be forgotten silently.
- **SQLite** keeps the MVP self-contained (signal runs, the knowledge base and the blotter share `pse_signals.db`); the repository boundary and EF Core model are ready for a server database, and embeddings are scanned in memory rather than through an ANN index. On macOS/Linux the file (and any `-wal`/`-shm` sidecar) is narrowed to owner-only `0600` at startup instead of inheriting the process umask.
- **Ollama Cloud** is a paid API and the only ranking engine — there is no offline substitute.

