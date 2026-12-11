# Signal reliability audit — 2026-12-01

**Question asked:** how reliable are the trade signals, before real money is committed?

**Verdict: not reliable enough to size a real position from — and not because the ideas are bad, but
because the evidence does not exist yet.** Two sessions of signals, five graded outcomes from three
distinct names, and a probability engine whose effective sample size is measured in single digits. The
desk's own headline call on both stored sessions is **BEARISH / 100% cash**.

Everything below is reproducible from `backend/src/PseSignalDesk.WebApi/pse_signals.db` plus the
exchange's own daily bars.

---

## 1. What actually exists

| Item | Count | Note |
| --- | --- | --- |
| Signal runs | 7 | 2026-11-25 (4 horizons) + 2026-11-27 (MONTH/WEEK/YEAR) |
| Picks stored | 67 | 49 `WATCH_ONLY`, 18 `SMALL_SIZE`, **0 `TRADE`** |
| Distinct ticker-sessions | 31 | 40 picks / 15 names on 11-25; 27 / 16 on 11-27 |
| **Endorsed picks** (`SMALL_SIZE`) | 18 | = **9 ticker-sessions = 5 names (11-25) + 4 names (11-27)** |
| Graded outcomes | 5 | `LOSS_STOP` ×5, all −1.0R |
| **Distinct bets among those 5** | **3** | AEV ×3 horizons, AP ×2, JFC ×1 |

The same tape is sold four times. `BPI`, `ICT` and `PNB` each appear seven times across the two
sessions; the "18 endorsed picks" are five ideas on one day and four on another, concentrated in
Financials / Holding Firms / Industrials / Consumer. A portfolio built from the 11-25 book would hold
five correlated positions, not eighteen diversifying ones.

**Grading horizon:** DAY resolves after 3 sessions, WEEK 10, MONTH 42, YEAR 126
(`HorizonProfile.ForwardWindowBars`). So the single endorsed YEAR pick from 2026-11-27 (ICT) will not be
graded until roughly June 2027. At the current rate the actionable record will take months to reach a
sample worth reading.

**There is no forward tape to measure the open picks.** PSE Edge's last published bar is 2026-11-27 —
the same session as the newest run (2026-11-30 was Bonifacio Day). The 27 picks from 11-27 have had
**zero** completed sessions since they were published, so their mark-to-market is undefined, not bad.

## 2. The probability engine's sample size is illusory

`ProbabilisticEdgeService.ComputeBarrierStatistics` sweeps **every bar** (`for index = 50; index +
window < count; index++`, stride 1) with a fixed forward window, so consecutive "trials" share 90-99% of
their bars. The honest sample size is `bars / window`, not `trials`:

| Horizon | window (bars) | stored `trials` (PNB) | bars implied | **effective n** |
| --- | --- | --- | --- | --- |
| DAY | 3 | 162 | ~215 | ~70 |
| WEEK | 10 | 155 | ~215 | ~21 |
| MONTH | 42 | 123 | ~215 | **~5** |
| YEAR | 126 | 57 | ~233 | **~2** |

Every name shows the same pattern (AC, AEV, ACEN, AGI: MONTH 4-6, YEAR 2). Consequences:

- the endorsed **PNB MONTH** pick prints `P(win) = 0.488` → 95% CI **[0.05, 0.93]**;
- the endorsed **ICT YEAR** pick — the best-looking number in the whole record, `EV = +0.443R` —
  prints `P(win) = 0.524` → 95% CI **[0.00, 1.00]**, i.e. two observations;
- `SMALL_SIZE` vs `WATCH_ONLY` is decided by the **sign of EV**, and EV is computed from probabilities
  whose error bars are 4-10× wider than the edge being claimed. ICT YEAR's +0.169 edge sits inside a CI
  half-width of 0.49.

The engine is not lying — it stores `trials`, `targetHits` and `stopOuts` honestly. The problem is that
overlapping windows make those counts look like a sample.


## 3. The plan geometry, measured on the exchange's own bars

The plans are built from fixed ATR multiples — `DAY 1.2/2.6`, `WEEK 1.5/3.0`, `MONTH 2.0/4.0`,
`YEAR 2.5/5.0` (`HorizonProfile`). Measured in the store: 2026-11-27 stops sit at **2.00 ATR** (median)
and targets at **4.00 ATR** for MONTH, 3.00 for WEEK, 5.00 for YEAR — and **93% of the 11-27 picks print
R:R = 2.00 ± 0.05**.

So the "target price" is not a price objective; it is `entry + 2 × stop` by construction. R:R carries no
information across picks, and the entire edge rests on the win-probability estimate.

**Test:** every entry bar on 61 screened names, 2023-11 → 2026-11 (47,044 bars, 43,933 simulated
entries), pessimistic barrier order (stop first if both print in one bar), friction charged on both legs
at the desk's own 0.690% round trip.

| Geometry | stop hit | target hit | gross E[R] | **net E[R]** | wins | need to break even |
| --- | --- | --- | --- | --- | --- | --- |
| WEEK 1.5/3.0, every bar | 42.1% | 13.2% | −0.046 | **−0.246** | 35.1% | 40.0% |
| WEEK 1.5/3.0, trend-filtered | 44.9% | 15.8% | −0.005 | **−0.215** | 36.6% | 40.3% |
| MONTH 2.0/4.0, every bar | 58.4% | 24.0% | −0.059 | **−0.209** | 33.3% | 38.3% |
| MONTH 2.0/4.0, trend-filtered | 58.7% | 29.2% | +0.039 | **−0.118** | 36.4% | 38.6% |
| YEAR 2.5/5.0, every bar | 63.6% | 28.6% | −0.052 | **−0.172** | 32.2% | 37.3% |
| YEAR 2.5/5.0, trend-filtered | 62.2% | 34.2% | +0.075 | **−0.051** | 36.4% | 37.5% |

"Trend-filtered" mirrors the engine's own gate (`close > SMA50`, `> SMA200` when available,
`ATR/entry ≥ 1%`).

- **Gross expectancy is roughly flat** (−0.06 to +0.08R). The pattern has no edge before costs.
- **Friction is the difference.** At a 5.5% stop the 0.690% round trip costs 0.125R per trade; at a 2.7%
  stop (the legacy 1-ATR geometry) it costs 0.26R. **Stop width is fee efficiency** — which is exactly why
  the pre-floor 2026-11-25 book (median 1.23 ATR, min 0.50) could not win.
- Per name, MONTH + trend filter over the same window: PNB +0.340R, ICT +0.625R, PGOLD +0.292R,
  AEV +0.050R, **AC −0.502R, URC −0.277R**.

## 4. Does the ranking add anything? Yes — thinly, and only for the part I could test

Selection test, no lookahead: at every date, score each name by its trailing 168-bar target-hit rate
(bars closed ≤ date only), take the top 3, trade the MONTH plan forward from that date's close.

| Cohort | mean net R | win % |
| --- | --- | --- |
| top 3 by trailing hit rate (61 names) | **+0.110R** | 42.5% |
| whole pool, same dates | **−0.232R** | 32.4% |

Robustness: across **40 random 30-name universes**, the selection edge averaged **+0.226R** (sd 0.129)
and helped in **95%** of them. So this is momentum persistence, not an artefact of which names I could
fetch — the first, 27-name subset that printed −0.079R was an unlucky draw.

**Read this honestly:** the desk's core mechanism (rank by realized barrier success) captures something
real, but it converts a −0.23R baseline into +0.11R, and that +0.11R is measured with free close fills,
no queue, no market impact and no taxes. It is not a licence to trade a real book, and it does not
validate the LLM's contribution, which I could not A/B (no `OLLAMA_API_KEY`).


## 5. The structural defects a real-money user would actually hit

1. **The desk's own call contradicts its pick list.** Both sessions are `BEARISH` with
   `RecommendedCashPct = 100`, and breadth reads **10.0% then 8.3% of names above SMA200** (5 then 3
   Stage-2 names out of 60). The cards still print buy bands. Acting on the pick list means overriding the
   headline call — and the headline is the part with a defensible prior.
2. **`TRADE` is unreachable in a bear tape.** The verdict gate requires a non-`BEARISH` regime, so 0 of 67
   picks could ever reach it, and `p ≥ breakEven + 5pt` was cleared by 2 of 67. The desk's top tier is dead
   exactly when the tape is bad — defensible, but it means the strongest verdict available is always the
   half-size one.
3. **Marginal endorsements.** `URC MONTH` was endorsed at `EV = +0.020R` — twenty basis points of "edge"
   from a 4-observation estimate.
4. **Dark inputs.** `PseiClose` / `PseiSma50` / `PseiSma200` are `0.0`, `NetForeignFlowPhp` is `NULL` and
   `BrentCloseUsd` is `NULL` on both sessions; regime, breadth and volatility run on a 12-name
   equal-weight proxy and the 15-point foreign-flow pillar is scored on 85 points instead of 100.
5. **Model quality signals.** All three 2026-11-27 runs needed a corrective retry (`ModelRetryCount = 1`),
   the 11-27 WEEK book returned 7 picks instead of 10, and the MONTH model↔quant rank correlation was
   measured earlier at ρ = −0.006.
6. **Concentration, again.** Four to five names, four sectors, with PNB/ICT/AEV repeated across horizons
   and sessions. One bank-sector move is one outcome, not five.

## 6. What would change the verdict

Nothing about the code — only outcomes, recorded in order:

1. **≥ 30 resolved endorsed picks** (`ActionableRecord`), i.e. the `SMALL_SIZE` / `TRADE` book only.
2. **Positive after-fee expectancy** on that set, with the realized win rate *inside* the CI of the
   `P(win)` the desk printed at the time. Calibration is the entire claim.
3. **`modelTop3WinRate ≥ quantTop3WinRate`** — otherwise the model is decoration and the quant score
   should be the signal.
4. **`Brier ≤ baseline`** on the endorsed set.
5. **Backtest alpha vs the PSEi proxy over ≥ 900 sessions** — already in the published gate.

Until (1)–(5) hold, the honest position is: the desk is a research notebook with a plausible mechanism and
no track record. If a real position is taken anyway, the only defensible way is a **tranche sized as if the
system were unproven** — 0.1–0.25% of equity risked per trade, at most two concurrent names, every trade
journaled against these same metrics — and it should not start while the desk's own market call reads
BEARISH / 100% cash.

## Caveats on this audit

- One tape (2023-11 → 2026-11, deteriorating at the end). Momentum premia are regime-dependent.
- Universe = today's ~61-name screened catalog → mild survivorship bias.
- Close fills, no queue, no market impact, no capital-gains tax. The desk charges 0.690% statutory fees
  plus an optional slippage estimate, so its own friction is at least this large.
- The barrier test reproduces the *geometry*, not the full pipeline (LLM rank + quant score + odds + trap
  flags + drift). The selection test isolates the probability engine's core idea only.
- Not tested: execution risk on illiquid names, the learned money-manager models, and the model's own
  contribution.

## Remediation applied (2026-12-01, seventh pass)

The two engine-level defects above were fixed after this audit was written:

- `BarrierStatistics` now shrinks the empirical hit rate against `EffectiveTrials`
  (`Trials / forward-window`), so the 90-99%-overlapping sweep no longer behaves like an independent
  sample. Every persisted row carries `effectiveTrials`; with a 126-bar window, YEAR is now
  prior-dominant, exactly as its effective sample implies.
- A profitable break-even/EMA20/SMA50 trail exit is counted in a new `TrailingExits` bucket instead of
  `Expiries`, so `ExpiryRate` means what its name says and
  `targetHits + stopOuts + trailingExits + expiries == trials`.

The verdict is unchanged: there is still no resolved endorsed record, so the desk remains unproven. The
odds it publishes are now honest about how much evidence stands behind them.
## Remediation applied (2026-12-05, twentieth pass) — the report audited against itself

The desk's returned signals were re-audited against the live ledger (11 runs, 97 picks over 20 tickers, 716 funnel
rows, 4 trained models, 6 stored sessions) and the report's own verdict — **FAILING** — was confirmed and
explained. 22 of 97 picks are graded: 2 wins (12.5%, Wilson CI 3.5–36%), mean −0.65 R, PF 0.26. The endorsed
record is 0-for-4 across 2 distinct names at −1.00 R/pick; the mean printed probability is 0.288 against a
realized 0.125. `LLM_BEATS_QUANT` fails on the live ledger (LLM 13.3% / −0.611 R versus quant 25.0% / −0.414 R at
ρ = 0.9405), and all four learned models are `IsActive = 0` with held-out expectancy of −0.247 / −0.063 / −0.143 /
−0.046 R.

Two defects made the report *under-count* rather than over-count, and both are fixed:

1. **Horizon-scoped grading froze three books.** The pre-run pass graded only the horizon being priced, so once
   runs became WEEK-only the DAY/MONTH/YEAR rows stopped resolving against a tape that had already settled them
   (a DAY pick holding ≈ +1.5 R still read `OPEN`). `SignalPipelineService.GradeOpenOutcomesAsync` now grades all
   four books once per session tape (`ResolveOpenSignalsAsync(horizon: null)`, `SessionTape.OutcomesGraded`).
2. **The calibration gate measured two populations.** Profit Brier came from the endorsed subset; ECE came from
   the whole book, which includes the `WATCH_ONLY` rows the desk told the reader to skip. That pairing printed
   16.3 pp against a 10 pp ceiling while the endorsed sets were 18.9–35.4 pp off. Both legs now read the endorsed
   subset, and the book figure is quoted as context instead of deciding the gate.

The endorsed record also stopped hiding its correlation: `DistinctTickers` / `DistinctResolvedTickers` are
published, named in the `SAMPLE_SIZE` detail, and printed in the accuracy panel. The threshold still counts rows
— that is a separate decision — but 4 graded rows can no longer be read as 4 bets.

Still open, in the order that would move the verdict: the tape stores one bar per name per session and only six
sessions, so the 3-bar DAY window is reachable while the 42/126-bar MONTH/YEAR windows are not and recent runs
produced **zero** endorsed rows; stored picks predate rule set `f05ee27` and carry no pricing-rule version, so the
old endorsed cohort cannot be separated from the new one (only 3 of the 20 graded picks would be endorsed today,
all 3 still `OPEN`); and `PseiClose` / `PseiSma50` / `PseiSma200` are `0.0` on every snapshot, so the
market-direction block should read `unmeasurable` rather than 0.0%.

## Follow-up (2026-12-12) — re-audited, verdict unchanged

This file is the 2026-12-01 note, kept as the record of that pass. The ledger has since been re-read from
`pse_signals.db` twice more; the current, self-contained reading is
**`docs/audits/2026-12-12-signal-accuracy-audit.md`** — 16 runs, 138 picks, 30 graded, 4 wins (13.3%, Wilson CI
5.3–29.7%), mean −0.576 R, PF 0.27, printed mean p 0.281 against a 0.341 break-even, endorsed (`SMALL_SIZE`)
**0-for-6 across two ideas on one session**, ECE 14.7 pp with the probability buckets ordered backwards, and all 30
graded rows unversioned (nothing graded under `2026-12-r1`/`r2`). Neither a pass nor a fail of the mechanism: the
sample is 19 graded ticker-sessions across 9 names and one ticker (IMI) carries every win.


