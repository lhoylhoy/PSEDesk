# Signal accuracy audit — 2026-12-12

**Question asked:** are the trade signals the desk actually stored accurate, and is the probability it prints
calibrated against what happened?

**Verdict: FAILING — the desk's own endorsements have no track record, and the probability it prints is not
calibrated on the sample that exists.** 30 of 138 stored picks are graded: **4 wins (13.3%)** against a mean
printed win probability of **28.1%**, mean **−0.576 R** per pick, profit factor **0.27**. The only picks the desk
told a reader to take (`SMALL_SIZE`) are **0-for-6 across two ideas on one session** at **−0.864 R** each, while
**all four** wins the ledger does hold came from picks the desk printed as *negative* expectancy. The sample is
too thin and far too concentrated to condemn the mechanism — but it is more than enough to say the numbers on the
card should not be sized from yet.

This is a read-only audit. No code, prompt, threshold or stored row was changed.

---

## 1. Sample and coverage — what the 30 grades actually are

Source: `backend/src/PseSignalDesk.WebApi/pse_signals.db`, copied **with** its `-wal`/`-shm` (the dev book runs in
WAL mode) and read with `sqlite3`. `PRAGMA integrity_check` → `ok`.

| Item | Count | Note |
| --- | --- | --- |
| Signal runs | 16 | 2026-11-25 → 2026-12-10 |
| Picks stored | 138 | over 22 tickers, 88 distinct ticker-sessions |
| Funnel rows | 1,587 | only runs from 2026-12-01 (the feature shipped on the 2nd) |
| Stored sessions (the tape) | **8** | 11-25, 11-27, 12-01, 12-02, 12-03, 12-04, 12-07, 12-10 |
| Outcomes still `OPEN` | 98 | 71.0% of all picks |
| `UNFILLED` (never traded) | 10 | DAY 3 / WEEK 4 / MONTH 3 — 25% of the 40 resolved attempts |
| **Graded** (`RealizedNetR` present) | **30** | 21.7% of picks, 75% of resolved attempts |

| Outcome status | n | Mean bars held |
| --- | --- | --- |
| `LOSS_STOP` | 22 | 2.9 |
| `EXPIRED_LOSS` | 4 | 3.0 |
| `WIN_TARGET` | 3 | 3.0 |
| `EXPIRED_WIN` | 1 | 3.0 |

**Four coverage facts bound everything below.**

1. **The tape is eight sessions long.** `StockDailyMetrics` spans 2026-11-25 → 2026-12-10 (1,302 rows). DAY's
   forward window is 3 bars and fits; WEEK's is 10, MONTH's 42, YEAR's 126 — none of those can complete on this
   store. So every WEEK/MONTH/YEAR grade in this ledger is an **early barrier hit** (stop or target), never a
   finished hold. The five `EXPIRED_*` rows are all DAY, which is also the only horizon where an expiry is a real
   expiry rather than tape truncation. Nothing produced a false expiry yet; nothing prevents one either.
2. **Every graded row predates every pricing-rule stamp.** 97 picks are unversioned, 10 are `2026-12-r1`, 31 are
   `2026-12-r2` — and **all 30 graded rows are unversioned**. The desk has **zero** graded evidence for the rules it
   prices with today (including the 2026-12-10 hard-trap memory and stop-out cooldown).
3. **The four graded horizons are not four independent tests.** They are the same PSE tape sold four times; 30 rows
   are **19 graded ticker-sessions across 9 names**.
4. **The market call was uniformly bearish.** `MarketRegime = BEARISH` and `RecommendedCashPct = 100.0` on all 8
   snapshots; breadth ran 18.3–29.3% of names above their 50D and 10.0–28.4% above their 200D. `PseiClose`,
   `PseiSma50` and `PseiSma200` are `0.0` on every snapshot (the index series is dark; regime and breadth run on
   the 12-name equal-weight proxy) and `NetForeignFlowPhp` is unreported throughout.

## 2. Headline accuracy

| Metric | Value |
| --- | --- |
| Graded picks | **30** |
| Wins (`WIN_TARGET` + `EXPIRED_WIN`) | **4** → **13.3%** (Wilson 95% CI **5.3% – 29.7%**) |
| Total realized | **−17.285 R** |
| Mean realized | **−0.576 R** per pick |
| Gross wins / gross losses | +6.269 R / −23.554 R → **PF 0.27** |
| Mean printed `WinProbability` | **0.281** |
| Mean printed break-even win rate | **0.341** |
| Mean printed `ExpectedValueR` | **−0.150 R** |

The realized 13.3% sits below the printed 28.1%, and both sit below the fee break-even of 34.1%. In plain terms:
the average plan in this ledger was one the desk itself graded as a **negative-expectancy** trade, and the four
that paid did not pay enough to cover the twenty-six that did not.

Per horizon:

| Horizon | Picks | Graded | Wins | Total R | Mean R | Mean printed p | Mean printed EV | Mean net R:R |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| DAY | 12 | 7 | 1 | −2.70 | −0.386 | 0.274 | −0.130 | 2.22 |
| WEEK | 67 | 13 | 2 | −7.42 | −0.571 | 0.310 | −0.252 | 1.62 |
| MONTH | 29 | 5 | 1 | −2.16 | −0.433 | 0.315 | −0.125 | 1.93 |
| YEAR | 30 | 5 | 0 | −5.00 | **−1.000** | 0.283 | −0.141 | 1.92 |

YEAR is 0-for-5 and every one of those five is a full −1.00 R stop. WEEK carries the most graded rows and the
weakest mean. No horizon has a positive mean.

## 3. Is the printed probability calibrated? No — and on this sample it points the wrong way

`WinProbability` means one thing (the chance a *filled* pick ends profitable after fees under the desk's own exit
ladder). Bucketing the 30 graded picks by that number:

| Printed `WinProbability` | Graded | Wins | Mean printed p | Realized win rate | Gap |
| --- | --- | --- | --- | --- | --- |
| 0.10 – 0.19 | 3 | 0 | 0.194 | **0.0%** | −19.4 pp |
| 0.20 – 0.29 | 16 | 3 | 0.264 | **18.8%** | −7.7 pp |
| 0.30 – 0.39 | 11 | 1 | 0.328 | **9.1%** | −23.7 pp |
| **All graded** | **30** | **4** | **0.281** | **13.3%** | **−14.8 pp** |

- **Every bucket over-forecasts.** Expected calibration error over the three buckets is **14.7 pp**, against the
  desk's own `CALIBRATION_HONEST` ceiling of 10 pp.
- **The ordering is inverted.** The bucket that printed the *highest* odds (0.30–0.39) realized the *lowest* win
  rate (9.1%), and the mid bucket out-performed it. With 11 rows that inversion is not statistically meaningful,
  but it is the opposite of what a calibrated estimate looks like.
- **The top of the range is untested.** Across all 138 picks the printed p spans 0.136 – 0.541, yet no *graded* pick
  ever printed above 0.384. The buckets where a calibrated model should be right are exactly the ones the tape
  cannot reach yet.

In the desk's own arithmetic: 24 of the 138 picks printed `p ≥ breakEven` (positive expectancy) and 29 printed
`EV > 0`. §4 turns on those subsets.

## 4. `EdgeVerdict` and the endorsed subset — the desk's own picks are its worst record

| `EdgeVerdict` | Picks | Graded | Wins | Total R | Mean R | Mean printed p |
| --- | --- | --- | --- | --- | --- | --- |
| `WATCH_ONLY` | 116 | 24 | 4 | −12.10 | −0.504 | 0.275 |
| `SMALL_SIZE` | 22 | **6** | **0** | **−5.19** | **−0.864** | 0.304 |
| `TRADE` | **0** | 0 | 0 | — | — | — |

Two things to read carefully:

1. **There has never been a `TRADE`.** It requires a non-`BEARISH` regime plus `p ≥ breakEven + 5 pp`; every session
   in this ledger is BEARISH, so the top tier has been structurally unreachable. The strongest thing the desk has
   ever said is *half size* — and half size is 0-for-6.
2. **Split by the desk's own break-even line, the record inverts:**

| Printed odds | Graded | Wins | Total R | Mean R |
| --- | --- | --- | --- | --- |
| `p < breakEven` (desk said: negative expectancy) | 24 | **4** | −12.10 | −0.504 |
| `p ≥ breakEven` (desk said: positive expectancy) | 6 | **0** | −5.19 | −0.864 |

All six positively-priced plans lost; every win came from a plan the desk had already told the reader was a bad
bet. The six endorsed grades are:

| Run | Horizon | Ticker | Printed p | Break-even | Printed EV | Realized |
| --- | --- | --- | --- | --- | --- | --- |
| 2026-11-25 | MONTH | AC | 0.3087 | 0.2143 | +0.442 | −1.00 |
| 2026-11-25 | WEEK | AEV | 0.3837 | 0.2474 | +0.550 | −1.00 |
| 2026-11-25 | WEEK | AC | 0.3245 | 0.2509 | +0.295 | −1.00 |
| 2026-11-25 | YEAR | AEV | 0.1891 | 0.1730 | +0.093 | −1.00 |
| 2026-11-25 | DAY | AC | 0.3318 | 0.2997 | +0.108 | −0.19 |
| 2026-11-25 | DAY | AEV | 0.2890 | 0.1730 | +0.670 | −1.00 |

The endorsed record is **2 names on 1 session** (AC and AEV, each counted in three books). The desk claimed
**+2.16 R** of expectancy across those six rows; they returned **−5.19 R**. That is one trading day, not a sample —
but it is also the entire actionable record that exists, and it is worse than the book it was selected from.

## 5. Where the losses came from — and why this sample cannot judge the mechanism

Per ticker:

| Ticker | Picks | Graded | Wins | Total R |
| --- | --- | --- | --- | --- |
| **IMI** | 11 | 3 | **3** | **+5.42** |
| AC | 8 | 8 | 0 | −7.19 |
| LTG | 7 | 5 | 0 | −4.28 |
| AEV | 5 | 3 | 0 | −3.00 |
| AP | 3 | 3 | 0 | −3.00 |
| BPI | 11 | 4 | 1 | −2.15 |
| ICT | 12 | 2 | 0 | −1.54 |
| JFC | 5 | 1 | 0 | −1.00 |
| CNPF | 4 | 1 | 0 | −0.55 |
| other 13 names | 72 | 0 | 0 | — |

- **The entire positive side of the ledger is one name.** IMI's three wins (+1.84, +1.80, +1.78 R) are the same
  setup republished on 11-27, 12-01 and 12-02 at ~PHP 5.47 — one idea, sold three times.
- **The entire negative side is effectively two.** AC (−7.19 R over 8 grades) and LTG (−4.28 R over 5) account for
  66% of all losses.
- **Remove either and the picture reverses.** Without IMI the book is −22.7 R over 27 grades; without AC and LTG it
  is +5.13 R over 17. A nine-name, nineteen-bet sample that swings sign on two names cannot decide whether the
  geometry, the ranking or the tape is at fault.

Outcome causes (`OutcomeCause`), which the ledger now records deterministically:

| Cause | n | Note |
| --- | --- | --- |
| `TRAP_FILED_AFTER_ENTRY` | 7 | **all AC** (tender offer dated 2026-10-29/30) — −7.00 R |
| `STOP_BREACH` | 7 | ordinary stop-out |
| `NONE` | 7 | graded before the cause taxonomy landed (2026-11-25/27 rows) |
| `EXPIRY_LOSS` | 4 | DAY only |
| `TARGET_HIT` | 3 | all IMI |
| `STOP_TOO_TIGHT` | 1 | LTG YEAR |
| `EXPIRY_PROFIT` | 1 | BPI DAY |

- Stops outnumber targets **26 : 4**. At the median 2.0-ATR stop / 4.0-ATR target geometry that is the expected
  shape of a flat-edge plan, not a defect — but it is what a 13% win rate looks like from the inside.
- The single largest cause is the one the 2026-12-10 pass already fixed: a hard trap that had aged out of the WEEK
  book's 21-day news window. `BuildHardTrapMemory` now refuses those names at the screen, and `EXCLUDED_HARD_TRAP`
  holds **12 funnel rows with 0 graded** — the fix is in place and unproven.

### The screen is the one part that still looks like it adds something

Funnel rows exist only for the six runs from 2026-12-01, so this compares the same tape's picks against what the
screen refused (`SignalFunnelEntries`, graded on the identical ladder):

| Disposition | Rows | Graded | Wins | Mean R |
| --- | --- | --- | --- | --- |
| `PICKED` | 71 | 6 | 1 | **−0.537** |
| `CANDIDATE_NOT_PICKED` | 135 | 8 | 0 | −1.000 |
| `MODEL_DISCARDED_NET_RR` | 15 | 5 | 0 | −1.038 |
| `EXCLUDED_RANK_CAP` | 215 | 14 | 3 | −0.462 |
| `EXCLUDED_LIQUIDITY` | 1,130 | 157 | 9 | −0.898 |
| `EXCLUDED_HARD_TRAP` | 12 | 0 | 0 | — |
| `EXCLUDED_STOP_OUT_COOLDOWN` | 5 | 0 | 0 | — |

Picks are **less bad** than the names ranked below them (−0.54 vs −1.00 R) and than the liquidity floor's rejects
(−0.90 R), and the net-R:R gate avoided five full losses. Every cohort is still negative in absolute terms, and one
comparison cuts the other way: the **`EXCLUDED_RANK_CAP` cohort — names ranked outside the ten — actually
out-performed the picks** (−0.46 R over 14 grades, 3 wins), so the model's own ordering is not adding anything this
tape can detect. The two brand-new refusals (12 rows, 5 rows) have no graded outcome yet.

## 6. What this audit cannot say

- **It cannot grade the current rules.** All 30 graded rows are unversioned; the 41 rows stamped `2026-12-r1`/`r2`
  are still open. Any statement about "the desk as it prices today" is untested.
- **It cannot finish a long horizon.** With eight stored sessions, MONTH (42 bars) and YEAR (126) can only be graded
  by an early barrier hit.
- **It cannot separate the LLM from the quant score.** `PromptBatchSize` is 1 on all 16 runs (no `run-all` batch has
  ever been stored) and the newest stored `eval-llm` benchmark is the one from 2026-12-02.
- **It cannot say the market call was wrong.** `PseiClose` / `PseiSma50` / `PseiSma200` are `0.0` on all eight
  snapshots, so market-direction grading is `UNMEASURABLE`, not 0%.
- **It does not re-price anything.** The realized R values are the ones the ledger stored; totals were taken with
  `CAST(... AS REAL)` over 4-dp decimals and can differ from exact decimal arithmetic in the third decimal.

One provenance note: 4 of the 16 runs (all of 2026-11-25) carry no engine or model name at all, and the 12 that do
are `Ollama Cloud (deepseek-v4.1-flash)` with 5 corrective retries between them and a largest prompt of 24,806
tokens — the configuration `techContext.md` documents.

## 7. Verdict

| Claim | Evidence | Verdict |
| --- | --- | --- |
| The stored signals are accurate | 4 wins / 30 graded = 13.3%, −0.576 R mean, PF 0.27 | **FAIL** |
| The printed `WinProbability` is calibrated | 14.7 pp ECE; every bucket over-forecasts; bucket ordering inverted | **FAIL** |
| The endorsed subset is the best subset | `SMALL_SIZE` 0-for-6 at −0.864 R; `WATCH_ONLY` 4-for-24; all 4 wins printed negative EV | **FAIL** |
| The screen adds value over the names it refuses | picks −0.54 R vs refused candidates −1.00 R and liquidity rejects −0.90 R | **WEAK PASS** (relative only; both sides negative) |
| The desk has a track record | 19 graded ticker-sessions, 9 names, all 30 unversioned, 71% of picks still open | **NO — not yet** |

**Overall: FAILING, and the failure is as much about evidence as about edge.** The desk has to its name one and a
half good weeks of tape, four winning rows from a single ticker, six endorsed rows from a single session, and zero
graded rows under the rules it currently prices with. Nothing in this ledger proves the idea is bad; nothing in it
supports sizing a position either, and the one number the desk prints with confidence — the win probability — is
measurably optimistic and, on this sample, ordered backwards.

This is the same verdict the readiness report has carried since 2026-12-02 (`FAILING`), recomputed here directly
from `SignalItems` / `SignalRuns` / `SignalFunnelEntries` rather than read from the endpoint.

## 8. Recommendations, in the order that would move the verdict

1. **Do not size from the endorsed tier yet.** If a real position is taken anyway, the 2026-12-01 guidance stands
   unchanged: 0.1–0.25% of equity risked per trade, at most two concurrent names, every trade journaled against
   these same fields — and not while the desk's own call reads BEARISH / 100% cash (it did on all eight sessions).
2. **Fix the tape before touching the geometry.** The binding constraint is that eight stored sessions cannot
   complete a 42- or 126-bar window, so MONTH/YEAR can never be graded on a finished hold and `SAMPLE_SIZE` cannot
   advance. Persisting the forward bars that grading read (or an explicit, versioned outcome series) is the single
   change that unlocks every other measurement — and it makes a truncated expiry distinguishable from a real one.
3. **Make the published odds answer for themselves.** A calibration gate already exists in the report; the gap is
   that a pick can print `p = 0.33` against a 0.34 break-even and a 9% realized rate and still lead a card. Shrink
   the *published* number harder toward the horizon prior until the endorsed set clears the 10 pp ceiling, and print
   the effective-sample confidence interval beside every p (the 2026-12-01 fix shrank the estimate; it did not
   publish its uncertainty).
4. **Stop leading with a buy band on a plan the desk grades as negative expectancy.** 24 of the 30 graded picks
   (80%) were `p < breakEven` at issue. Those rows are research context, not trades; the Simple view should say
   "the desk would not take this" rather than print an entry, stop and target with equal weight. This is a
   copy/presentation change that moves no number.
5. **Do not add more `EvaluateSetup` tilts or prompt tweaks.** Selection is not the constraint (picks −0.54 R vs
   refused −1.00 R) and the endorsed subset is the *worst* cohort. Adding tilts to a probability that over-forecasts
   by 15 pp compounds the error.
6. **Re-run this audit when ≥30 current-rule endorsed picks are graded.** Until then every number here describes the
   pre-`2026-12-r1` desk. The gate that will answer it (`GET /api/signals/accuracy`, `SAMPLE_SIZE` /
   `CALIBRATION_HONEST`) is already published.
7. **Confirm the two 2026-12-10 gates on live evidence.** `EXCLUDED_HARD_TRAP` (12 funnel rows) and
   `EXCLUDED_STOP_OUT_COOLDOWN` (5) currently have zero graded outcomes. The AC case they were built for is worth
   −7.19 R in this ledger, so their first grades are the cheapest evidence available.

## 9. Reproduction

Read-only. Copy the book **with** its WAL and sidecar before querying, or a completed run looks like it never
happened:

```bash
cd backend/src/PseSignalDesk.WebApi
mkdir -p /tmp/psedesk-audit
cp pse_signals.db pse_signals.db-wal pse_signals.db-shm /tmp/psedesk-audit/
sqlite3 /tmp/psedesk-audit/pse_signals.db "PRAGMA integrity_check;"      # ok
```

```sql
-- sample
SELECT COUNT(*) FROM SignalRuns;                                         -- 16
SELECT COUNT(*), COUNT(DISTINCT Ticker) FROM SignalItems;                -- 138, 22
SELECT COUNT(*) FROM SignalFunnelEntries;                                -- 1587
SELECT COUNT(DISTINCT TradeDate) FROM StockDailyMetrics;                 -- 8

-- headline
SELECT OutcomeStatus, COUNT(*) FROM SignalItems GROUP BY OutcomeStatus;
SELECT COUNT(*) AS graded,
       SUM(OutcomeStatus IN ('WIN_TARGET','EXPIRED_WIN')) AS wins,
       ROUND(SUM(CAST(RealizedNetR AS REAL)),3) AS totalR,
       ROUND(AVG(CAST(RealizedNetR AS REAL)),3) AS avgR,
       ROUND(AVG(CAST(WinProbability AS REAL)),3)  AS avgP,
       ROUND(AVG(CAST(BreakEvenWinRate AS REAL)),3) AS avgBE
FROM SignalItems WHERE RealizedNetR IS NOT NULL;                         -- 30 | 4 | -17.285 | -0.576 | 0.281 | 0.341

-- calibration
SELECT CAST(CAST(WinProbability AS REAL)*10 AS INT) AS bucket, COUNT(*),
       SUM(OutcomeStatus IN ('WIN_TARGET','EXPIRED_WIN'))
FROM SignalItems WHERE RealizedNetR IS NOT NULL GROUP BY bucket;         -- 3/0, 16/3, 11/1

-- verdict split, and the split by the desk's own break-even line
SELECT EdgeVerdict, COUNT(*), SUM(RealizedNetR IS NOT NULL) FROM SignalItems GROUP BY EdgeVerdict;
SELECT CASE WHEN CAST(WinProbability AS REAL) >= CAST(BreakEvenWinRate AS REAL)
            THEN 'p>=BE' ELSE 'p<BE' END AS side,
       COUNT(*), SUM(OutcomeStatus IN ('WIN_TARGET','EXPIRED_WIN')),
       ROUND(SUM(CAST(RealizedNetR AS REAL)),2)
FROM SignalItems WHERE RealizedNetR IS NOT NULL GROUP BY side;           -- p<BE 24/4/-12.10 | p>=BE 6/0/-5.19

-- rule coverage of the graded record
SELECT PricingRuleVersion, COUNT(*) FROM SignalItems WHERE RealizedNetR IS NOT NULL GROUP BY 1;  -- '' | 30
```

The funnel comparison in §5 groups `SignalFunnelEntries` by `Disposition` over the same `RealizedNetR IS NOT NULL`
filter; the per-ticker and per-cause tables are plain `GROUP BY Ticker` / `GROUP BY OutcomeCause` over that same
graded subset.

## Caveats on this audit

- One tape, 2026-11-25 → 2026-12-10, uniformly BEARISH. Breakout and momentum geometry is regime-dependent and this
  window is the bad half of one.
- 30 graded rows are 19 ticker-sessions across 9 names; two names drive the sign of the whole result.
- The stored tape is eight sessions, so long-horizon grades are early barrier hits only, and an "expiry" on a longer
  horizon would be tape truncation rather than a completed hold.
- Nothing here re-fetches market data or re-prices a plan; every figure is what the desk itself persisted.
- No statement is made about the LLM's contribution — the A/B benchmark that would answer it has not been re-run
  since 2026-12-02.




