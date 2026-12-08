import { useEffect, useState } from 'react';
import { signalsApi } from '../../api/signalsApi';
import type { Horizon, SignalScorecard } from '../../types/signals';
import { cn } from '../../lib/cn';
import { formatDate, formatInteger, formatPrice } from '../../lib/formatters';
import { horizonMeta } from '../../lib/horizons';
import { describeOutcomeCause, describeOutcomeStatus, explainOutcomeCause } from '../../lib/plainAdvice';
import { fetchQuery, getSnapshot, queryKeys, queryStaleTime } from '../../lib/queryCache';
import { formatProbability, formatR } from '../../lib/riskSizing';
import type { ViewMode } from '../../lib/viewMode';
import { VerdictBadge } from '../signals/VerdictBadge';
import { AccuracyBenchmarkPanel } from './AccuracyBenchmarkPanel';
import { BacktestPanel } from './BacktestPanel';
import { FunnelAuditPanel } from './FunnelAuditPanel';
import { ModelTrainerPanel } from './ModelTrainerPanel';
import { Button } from '../ui/Button';
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogStickyHeader,
  DialogTitle,
} from '../ui/Dialog';
import { InfoTip } from '../ui/InfoTip';
import { OptionalDisclosure } from '../ui/TechnicalDisclosure';
import { Tabs, TabsList, TabsTrigger } from '../ui/Tabs';
import { Tooltip } from '../ui/Tooltip';

const R_UNIT_HINT =
  '1R is one trade’s risk unit (the distance from buy price to cut-loss). +1.0R means a trade made 1× what was risked; −1.0R means it hit the cut-loss.';

interface ScorecardDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  horizon: Horizon;
  /** Simple mode renames the ledger and folds calibration depth into a drawer. */
  viewMode?: ViewMode;
}

function KpiTile({
  label,
  value,
  detail,
  tone,
  hint,
}: {
  label: string;
  value: string;
  detail?: string;
  tone?: string;
  hint?: string;
}) {
  const tile = (
    <div
      className="rounded-xl border border-line/70 bg-ink-850/80 px-3.5 py-3"
      tabIndex={hint ? 0 : undefined}
    >
      <p className="type-eyebrow text-fg-subtle">{label}</p>
      <p className={cn('tabular mt-1 text-sm font-semibold text-fg', tone)}>{value}</p>
      {detail ? <p className="tabular mt-0.5 text-2xs text-fg-subtle">{detail}</p> : null}
    </div>
  );

  return hint ? <Tooltip label={hint}>{tile}</Tooltip> : tile;
}

function outcomeTone(status: string): string {
  if (status === 'WIN_TARGET' || status === 'EXPIRED_WIN') {
    return 'text-mint-400';
  }

  if (status === 'LOSS_STOP' || status === 'EXPIRED_LOSS') {
    return 'text-rose-400';
  }

  return 'text-fg-muted';
}

/**
 * A graded pick with no realized R was never filled — the limit never traded — so it carries no
 * profit tone. Painting it rose would read as a loss that never happened.
 */
function realizedTone(value: number | null): string {
  if (value == null) {
    return 'text-fg-muted';
  }

  if (value > 0) {
    return 'text-mint-400';
  }

  return value < 0 ? 'text-rose-400' : 'text-fg-muted';
}

export function ScorecardDialog({ open, onOpenChange, horizon, viewMode = 'simple' }: ScorecardDialogProps) {
  const simple = viewMode === 'simple';
  const [scorecard, setScorecard] = useState<SignalScorecard | null>(null);
  const [status, setStatus] = useState<'idle' | 'loading' | 'ready' | 'error'>('idle');
  const [error, setError] = useState<string | null>(null);
  const [view, setView] = useState<
    'scorecard' | 'replay' | 'trainer' | 'funnel' | 'accuracy'
  >('scorecard');

  useEffect(() => {
    if (!open) {
      return;
    }

    setView('scorecard');
  }, [open]);

  useEffect(() => {
    if (!open) {
      return;
    }

    const key = queryKeys.scorecard(horizon);
    const cached = getSnapshot<SignalScorecard>(key);

    // Re-opening a sheet the terminal already graded paints instantly; the revalidation
    // still runs below, inside the same stale window rule the shell uses.
    if (cached) {
      setScorecard(cached);
      setStatus('ready');
    } else {
      setStatus('loading');
    }

    setError(null);

    // StrictMode remounts would otherwise abort a request that already reached the API,
    // which the server logs as a 499. Deferring one macrotask lets cleanup win instead.
    const controller = new AbortController();
    const timer = window.setTimeout(() => {
      fetchQuery({
        key,
        staleTimeMs: queryStaleTime.scorecard,
        signal: controller.signal,
        fetcher: (signal) => signalsApi.scorecard(horizon, signal),
      })
        .then((result) => {
          if (controller.signal.aborted) {
            return;
          }

          setScorecard(result);
          setStatus('ready');
        })
        .catch((caught: unknown) => {
          if (controller.signal.aborted) {
            return;
          }

          setError(caught instanceof Error ? caught.message : 'Could not load the scorecard.');
          setStatus('error');
        });
    }, 0);

    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [open, horizon]);

  const meta = horizonMeta[horizon];
  const graded = scorecard !== null && scorecard.resolvedCount > 0;
  // Picks persisted before the odds migration have no forecast, so the server keeps them out of
  // Brier/buckets. An empty calibration table therefore means "nothing to grade", not "0.000".
  const calibrationSamples =
    scorecard?.calibration.reduce((total, bucket) => total + bucket.sampleCount, 0) ?? 0;
  const calibrated = calibrationSamples > 0;

  const labels = simple
    ? {
        graded: 'Picks graded',
        winRate: 'Hit rate',
        expectancy: 'Average result',
        profitFactor: 'Profit factor',
        brier: 'Forecast accuracy',
        recent: 'Recent results',
      }
    : {
        graded: 'Graded',
        winRate: 'Win rate',
        expectancy: 'Expectancy',
        profitFactor: 'Profit factor',
        brier: 'Brier score',
        recent: 'Recent graded picks',
      };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent size="lg">
        <DialogStickyHeader>
          <div className="min-w-0">
            <DialogTitle className="text-lg font-semibold text-fg">
              {simple ? 'Past Results & Track Record' : 'Desk scorecard'}
            </DialogTitle>
            <DialogDescription className="mt-1 max-w-2xl type-body measure text-fg-muted">
              {simple
                ? `Every pick the desk published for the ${meta.friendlyTab.toLowerCase()} list, checked against what the price actually did afterwards. This is the model’s own paper record, not a client account, and nothing is back-filled.`
                : `${meta.label} book · every persisted pick graded against the ${meta.holding} of OHLC sessions that followed it. Win rate, expectancy and Brier calibration come from the stored ledger, never from the model's own claims, and the book is the desk's own paper record rather than a client account.`}
            </DialogDescription>
          </div>
          <DialogClose asChild>
            <Button variant="ghost">Close</Button>
          </DialogClose>
        </DialogStickyHeader>

        <div className="mt-3">
          <Tabs
            value={view}
            onValueChange={(value) =>
              setView(value as 'scorecard' | 'replay' | 'trainer' | 'funnel' | 'accuracy')
            }
          >
            <TabsList className="max-w-full">
              <TabsTrigger value="scorecard">{simple ? 'Past Results' : 'Forward scorecard'}</TabsTrigger>
              <TabsTrigger value="funnel">{simple ? 'What it passed on' : 'Screening funnel'}</TabsTrigger>
              <TabsTrigger value="accuracy">{simple ? 'Can we trust it?' : 'Accuracy & AI test'}</TabsTrigger>
              <TabsTrigger value="replay">{simple ? 'Backtest (simulation)' : 'Walk-forward replay'}</TabsTrigger>
              <TabsTrigger value="trainer">{simple ? 'Scoring model' : 'Learned edge'}</TabsTrigger>
            </TabsList>
          </Tabs>
        </div>

        {view === 'scorecard' ? (
          <>
        {status === 'loading' ? (
          <p className="mt-4 text-xs text-fg-subtle">Grading the ledger…</p>
        ) : null}

        {status === 'error' ? (
          <p className="mt-4 text-xs text-rose-400">{error ?? 'Could not load the scorecard.'}</p>
        ) : null}

        {status === 'ready' && scorecard ? (
          <>
            {scorecard.actionableRecord ? (
              <div className="mt-4 rounded-xl border border-line/70 bg-ink-850/60 px-4 py-3">
                <div className="flex flex-wrap items-baseline justify-between gap-2">
                  <h3 className="type-eyebrow text-fg-subtle">
                    {simple ? 'If you only took the desk’s own buys' : 'Endorsed picks only · TRADE + SMALL_SIZE'}
                  </h3>
                  <span className="tabular text-2xs text-fg-subtle">
                    {formatInteger(scorecard.actionableRecord.resolvedCount)} /{' '}
                    {formatInteger(scorecard.actionableRecord.picks)} graded
                  </span>
                </div>
                <div className="mt-2 flex flex-wrap items-center gap-x-4 gap-y-1 text-xs">
                  <span className="tabular text-fg-muted">
                    {formatProbability(scorecard.actionableRecord.winRate)} win
                  </span>
                  <span
                    className={cn(
                      'tabular inline-flex items-center gap-1 font-semibold',
                      scorecard.actionableRecord.averageRealizedNetR > 0 ? 'text-mint-400' : 'text-rose-400',
                    )}
                  >
                    <span>{formatR(scorecard.actionableRecord.averageRealizedNetR)} avg</span>
                    {simple ? <InfoTip term="risk units (R)" label={R_UNIT_HINT} /> : null}
                  </span>
                  <span className="tabular text-fg-muted">
                    {formatR(scorecard.actionableRecord.totalRealizedNetR)} total
                  </span>
                  <span className="tabular text-fg-subtle">
                    {simple
                      ? `winners cover losers ${scorecard.actionableRecord.profitFactor.toFixed(2)}×`
                      : `PF ${scorecard.actionableRecord.profitFactor.toFixed(2)}`}
                  </span>
                  {scorecard.actionableRecord.brierScore > 0 && !simple ? (
                    <span className="tabular text-fg-subtle">
                      Brier {scorecard.actionableRecord.brierScore.toFixed(3)}
                    </span>
                  ) : null}
                </div>
                <p className="mt-1.5 type-caption text-fg-faint">
                  {simple
                    ? 'These are the picks the desk told you to take. The big numbers below count every pick, including the ones it told you to skip.'
                    : 'Computed over EdgeVerdict ≠ WATCH_ONLY only. The headline KPIs below include WATCH_ONLY rows, which are negative-expectancy by construction and therefore cannot measure the desk’s actionable record.'}
                </p>
                {scorecard.actionableRecord.distinctResolvedTickerSessions ? (
                  <p className="mt-1 type-caption text-fg-faint">
                    {simple
                      ? `${formatInteger(scorecard.actionableRecord.distinctResolvedTickerSessions)} separate trade idea(s): the same share printed twice, or printed in several lists, is one idea.`
                      : `${formatInteger(scorecard.actionableRecord.distinctResolvedTickerSessions)} independent bet(s) — distinct ticker-session(s) — from ${formatInteger(scorecard.actionableRecord.resolvedCount)} graded row(s), so repeated names and repeated sessions are not read as a wider sample.`}
                  </p>
                ) : null}
                {scorecard.pricingRuleVersion || scorecard.legacyPricingPickCount ? (
                  <p className="mt-1 type-caption text-fg-faint">
                    {scorecard.legacyPricingPickCount
                      ? simple
                        ? `${formatInteger(scorecard.legacyPricingPickCount)} older pick(s) were priced by earlier rules. They still show in the record above but are history, not evidence for today’s rules.`
                        : `Pricing rule ${scorecard.pricingRuleVersion ?? 'unknown'}. ${formatInteger(scorecard.legacyPricingPickCount)} stored pick(s) predate that rule set and are excluded from this record — they remain in the all-picks headline and in the database.`
                      : `Priced by rule ${scorecard.pricingRuleVersion ?? 'unknown'}; every stored pick was stamped by it.`}
                  </p>
                ) : null}
              </div>
            ) : null}

            {!scorecard.actionableRecord && (scorecard.legacyPricingPickCount ?? 0) > 0 ? (
              <p className="mt-4 rounded-xl border border-line/70 bg-ink-850/60 px-4 py-3 type-body measure text-fg-muted">
                {simple
                  ? `The ${formatInteger(scorecard.legacyPricingPickCount ?? 0)} pick(s) on this page were priced by earlier rules. They still count as results, but the desk only treats picks from its current rules as proof — so there is nothing graded for how it prices today yet.`
                  : `All ${formatInteger(scorecard.legacyPricingPickCount ?? 0)} stored pick(s) in this book predate pricing rule ${scorecard.pricingRuleVersion ?? 'unknown'}, so none of them enter the endorsed record: an old pick's result cannot be attributed to today's stop/target geometry, EV noise floor or bear-tape gate. The rows stay in the ledger and in the headline KPIs; the first run stamped ${scorecard.pricingRuleVersion ?? 'unknown'} starts the current record.`}
              </p>
            ) : null}

            <dl
              className={cn(
                'mt-4 grid grid-cols-2 gap-2 xs:grid-cols-3',
                simple ? 'lg:grid-cols-4' : 'lg:grid-cols-5',
              )}
            >
              <KpiTile
                label={labels.graded}
                value={`${formatInteger(scorecard.resolvedCount)} / ${formatInteger(scorecard.totalPicks)}`}
                detail={`${formatInteger(scorecard.openCount)} still open`}
                hint={
                  simple
                    ? 'Every pick is graded once its holding period finishes. Open picks have not had time to finish yet.'
                    : undefined
                }
              />
              <KpiTile
                label={labels.winRate}
                value={graded ? formatProbability(scorecard.winRate) : '—'}
                detail={simple ? 'hit target or ended higher' : 'target hit or positive expiry'}
                tone={graded ? (scorecard.winRate >= 0.5 ? 'text-mint-400' : 'text-amber-400') : 'text-fg-subtle'}
                hint={
                  simple
                    ? 'Out of every 100 picks, how many made money. Anything above half is decent; the desk still needs the winners to be bigger than the losers.'
                    : undefined
                }
              />
              <KpiTile
                label={labels.expectancy}
                value={graded ? formatR(scorecard.expectancyR) : '—'}
                detail={
                  simple
                    ? `average per trade ${graded ? formatR(scorecard.averageRealizedNetR) : '—'} after fees`
                    : `avg ${graded ? formatR(scorecard.averageRealizedNetR) : '—'} after fees`
                }
                tone={graded && scorecard.expectancyR > 0 ? 'text-mint-400' : 'text-rose-400'}
                hint={
                  simple
                    ? 'The typical result of one trade in risk units (1R = distance from buy price to cut-loss; +1.0R = 1× risked, −1.0R = cut-loss hit). Positive means the plan is expected to make money over many trades.'
                    : 'Mean realized R per graded pick; positive expectancy is required before any edge claim is made.'
                }
              />
              <KpiTile
                label={labels.profitFactor}
                value={graded ? scorecard.profitFactor.toFixed(2) : '—'}
                detail={simple ? 'wins vs losses · above 1.00 is good' : 'win R ÷ loss R'}
                hint={
                  simple
                    ? 'Total profit from winners divided by total losses. Above 1.00 means the winners covered every losing trade after broker fees.'
                    : 'Total realized R from winners divided by total realized R from losers. Above 1.00 means the book paid for its losses after the 0.690% round trip.'
                }
              />
              {/* Forecast accuracy is a calibration diagnostic: a raw 0.213 tells a first-time
                  reader nothing, and the drawer below grades it properly. Simple keeps four KPIs. */}
              {simple ? null : (
                <KpiTile
                  label={labels.brier}
                  value={calibrated ? scorecard.brierScore.toFixed(3) : '—'}
                  detail={
                    calibrated
                      ? `lower is better · n=${formatInteger(calibrationSamples)}`
                      : 'no forecasted pick graded yet'
                  }
                  tone={calibrated && scorecard.brierScore < 0.25 ? 'text-mint-400' : 'text-fg'}
                  hint="Mean squared error of the published win probability against the event it names — the pick ended profitable after fees, not “the target was touched”. 0.25 is the score of a permanent 50/50 guess; below that the calibration is adding information. Picks stored before the odds migration carry no probability and are excluded."
                />
              )}
            </dl>

            {simple ? (
              <p className="mt-2 type-caption text-fg-subtle">
                Short version: the hit rate says how often the desk was right, the average result says how much it
                made per trade after fees, and the profit factor says whether the winners outweighed the losers. All
                three are measured on what the price actually did afterwards — never on what the model claims.
              </p>
            ) : null}

            {!graded ? (
              <p className="mt-4 rounded-xl border border-line/70 bg-ink-850/60 px-4 py-3 type-body measure text-fg-muted">
                {simple
                  ? `Nothing has finished yet for this list. A pick is only graded once its ${meta.holding} holding window has passed, so this page fills in over time — nothing is back-filled or simulated.`
                  : `No ${meta.label.toLowerCase()} pick has been graded yet. The resolver waits for the horizon window to elapse, so this table fills in as the store accumulates sessions. Nothing is back-filled or simulated.`}
              </p>
            ) : null}
            {graded && !calibrated ? (
              <p className="mt-4 rounded-xl border border-line/70 bg-ink-850/60 px-4 py-3 type-body measure text-fg-muted">
                {simple
                  ? 'These results are older than the desk’s current scoring, so the prices and outcomes count but the chance-it-gives figure does not. Newer picks will start filling that part in.'
                  : 'The graded picks here were stored before the odds migration, so they carry no forecast: their realized R counts, but they are excluded from the Brier score and the calibration buckets. The next forecasted run that resolves will start filling the table.'}
              </p>
            ) : null}
            <OptionalDisclosure
              enabled={simple}
              title={simple ? 'The maths behind these grades' : 'Calibration & verdict breakdown'}
            >
            <div className="mt-4 grid gap-4 lg:grid-cols-2">
              <section className="rounded-xl border border-line/70 bg-ink-850/60 p-3">
                <h3 className="type-eyebrow text-fg-subtle">
                  Calibration · predicted vs realized
                </h3>
                {scorecard.calibration.length === 0 ? (
                  <p className="mt-2 text-xs text-fg-subtle">
                    Calibration needs graded picks in at least one probability bucket. Picks stored
                    before the odds migration carry no probability and are excluded.
                  </p>
                ) : (
                  <div className="scroll-x mt-2">
                    <table className="w-full min-w-56 border-collapse text-left">
                    <thead>
                      <tr className="type-eyebrow text-fg-subtle">
                        <th className="py-1.5 font-medium">Bucket</th>
                        <th className="py-1.5 text-right font-medium">Predicted</th>
                        <th className="py-1.5 text-right font-medium">Realized</th>
                        <th className="py-1.5 text-right font-medium">95% band</th>
                        <th className="py-1.5 text-right font-medium">n</th>
                      </tr>
                    </thead>
                    <tbody>
                      {scorecard.calibration.map((bucket) => {
                        const drift = bucket.actualWinPct - bucket.predictedWinPct;

                        return (
                          <tr key={bucket.label} className="border-t border-line/50">
                            <td className="py-1.5 text-xs text-fg-muted">{bucket.label}</td>
                            <td className="tabular py-1.5 text-right text-xs text-fg-muted">
                              {bucket.predictedWinPct.toFixed(1)}%
                            </td>
                            <td
                              className={cn(
                                'tabular py-1.5 text-right text-xs font-medium',
                                Math.abs(drift) <= 10 ? 'text-mint-400' : 'text-amber-400',
                              )}
                            >
                              {bucket.actualWinPct.toFixed(1)}%
                            </td>
                            <td className="tabular py-1.5 text-right text-2xs text-fg-faint">
                              {bucket.lowerBoundPct != null && bucket.upperBoundPct != null
                                ? `${bucket.lowerBoundPct.toFixed(0)}–${bucket.upperBoundPct.toFixed(0)}%`
                                : '—'}
                            </td>
                            <td className="tabular py-1.5 text-right text-xs text-fg-subtle">
                              {formatInteger(bucket.sampleCount)}
                            </td>
                          </tr>
                        );
                      })}
                      </tbody>
                    </table>
                  </div>
                )}
                <p className="mt-2 type-caption text-fg-faint">
                  A bucket is on target when realized and predicted agree within ten points; the Brier score
                  above summarizes the whole table. The 95% band is the Wilson interval around the realized
                  rate — when it is wider than the gap you are reading, the gap is not yet evidence.
                </p>
                {scorecard.reliability ? (
                  <dl className="mt-3 grid grid-cols-2 gap-x-3 gap-y-1.5 border-t border-line/50 pt-2 text-2xs">
                    <div>
                      <dt className="type-eyebrow text-fg-subtle">Realized (95%)</dt>
                      <dd className="tabular text-fg-muted">
                        {formatProbability(scorecard.reliability.realizedWinRate)} ·{' '}
                        {scorecard.reliability.realizedWinRateLowerBoundPct.toFixed(0)}–
                        {scorecard.reliability.realizedWinRateUpperBoundPct.toFixed(0)}%
                      </dd>
                    </div>
                    <div>
                      <dt className="type-eyebrow text-fg-subtle">Calibration error</dt>
                      <dd className="tabular text-fg-muted">
                        {scorecard.reliability.expectedCalibrationErrorPct.toFixed(1)} pts
                      </dd>
                    </div>
                    <div>
                      <dt className="type-eyebrow text-fg-subtle">Target-hit Brier</dt>
                      <dd className="tabular text-fg-muted">
                        {scorecard.reliability.targetBrierScore != null
                          ? `${scorecard.reliability.targetBrierScore.toFixed(3)} · n=${formatInteger(scorecard.reliability.barrierResolvedCount)}`
                          : '— no barrier resolved'}
                      </dd>
                    </div>
                    <div>
                      <dt className="type-eyebrow text-fg-subtle">Managed exits</dt>
                      <dd className="tabular text-fg-muted">
                        {scorecard.reliability.managedExitSharePct.toFixed(0)}% of wins
                      </dd>
                    </div>
                  </dl>
                ) : null}
                {scorecard.reliability ? (
                  <p className="mt-2 type-caption text-fg-faint">
                    The published number is graded against “profitable after fees”, not “target touched”. The
                    target-hit Brier grades that same number against the narrower event on the picks a barrier
                    decided — the gap between the two is how much of the record is managed exits.
                  </p>
                ) : null}
              </section>

              <section className="rounded-xl border border-line/70 bg-ink-850/60 p-3">
                <h3 className="type-eyebrow text-fg-subtle">
                  Verdict breakdown · does TRADE beat WATCH?
                </h3>
                {scorecard.verdicts.length === 0 ? (
                  <p className="mt-2 text-xs text-fg-subtle">No verdicts recorded for this horizon yet.</p>
                ) : (
                  <ul className="mt-2 space-y-1.5">
                    {scorecard.verdicts.map((row) => (
                      <li
                        key={row.verdict}
                        className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-line/60 bg-ink-900/60 px-2.5 py-1.5"
                      >
                        <span className="flex items-center gap-2">
                          <VerdictBadge verdict={row.verdict} friendly={simple} />
                          <span className="tabular text-2xs text-fg-subtle">
                            {formatInteger(row.resolvedCount)} / {formatInteger(row.count)} graded
                          </span>
                        </span>
                        <span className="flex items-center gap-3 text-xs">
                          <span className="tabular text-fg-muted">
                            {row.resolvedCount > 0 ? formatProbability(row.winRate) : '—'} win
                          </span>
                          <span
                            className={cn(
                              'tabular font-semibold',
                              row.averageRealizedNetR > 0 ? 'text-mint-400' : 'text-rose-400',
                            )}
                          >
                            {row.resolvedCount > 0 ? formatR(row.averageRealizedNetR) : '—'} avg
                          </span>
                          <span className="tabular text-fg-subtle">{formatR(row.totalRealizedNetR)} total</span>
                          {row.brierScore > 0 ? (
                            <span className="tabular text-fg-subtle">{row.brierScore.toFixed(3)} Brier</span>
                          ) : null}
                        </span>
                      </li>
                    ))}
                  </ul>
                )}
                <p className="mt-2 type-caption text-fg-faint">
                  If TRADE does not beat WATCH_ONLY over a real sample, the verdict rule is wrong and must be
                  revised — that is the point of grading the desk.
                </p>
              </section>
            </div>

            {scorecard.outcomeCauses && scorecard.outcomeCauses.length > 0 ? (
              <section className="mt-4 rounded-xl border border-line/70 bg-ink-850/60 p-3">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <h3 className="type-eyebrow text-fg-subtle">
                    {simple ? 'What actually ends these picks?' : 'Outcome diagnosis · what ends the book'}
                  </h3>
                  <span className="tabular text-2xs text-fg-faint">
                    {formatInteger(
                      scorecard.outcomeCauses.reduce((total, row) => total + row.count, 0),
                    )}{' '}
                    graded
                  </span>
                </div>
                <ul className="mt-2 space-y-1.5">
                  {scorecard.outcomeCauses.map((row) => (
                    <li
                      key={row.cause}
                      className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-line/60 bg-ink-900/60 px-2.5 py-1.5 text-xs"
                    >
                      <Tooltip label={explainOutcomeCause(row.cause)}>
                        <span className="text-fg-muted" tabIndex={0}>
                          {describeOutcomeCause(row.cause)}
                        </span>
                      </Tooltip>
                      <span className="flex flex-wrap items-center gap-3">
                        <span className="tabular text-2xs text-fg-subtle">
                          {formatInteger(row.count)}×
                        </span>
                        <span
                          className={cn(
                            'tabular font-semibold',
                            row.totalRealizedNetR > 0 ? 'text-mint-400' : 'text-rose-400',
                          )}
                        >
                          {formatR(row.totalRealizedNetR)} {simple ? 'in total' : 'total'}
                        </span>
                        {simple ? null : (
                          <span className="tabular text-2xs text-fg-subtle">
                            {formatR(row.averageRealizedNetR)} avg
                          </span>
                        )}
                      </span>
                    </li>
                  ))}
                </ul>
                <p className="mt-2 type-caption text-fg-faint">
                  {simple
                    ? 'Every finished pick gets an explanation from the desk, never from the model: the price jumped past the cut-loss, the cut-loss sat too close to the day-to-day noise, a filing landed after the pick, the whole sector fell, or the plan simply ran out of time. The same reason repeating is a fault in the process, not bad luck.'
                    : 'Every graded pick is explained by the server, deterministically: a gap through the stop, a stop that sat inside its own ATR floor, a trap filed after entry, a sector-wide drop, and so on. A cause that keeps repeating is a defect in the process, not bad luck. Picks graded before the diagnosis existed carry no cause and are omitted.'}
                </p>
              </section>
            ) : null}

            <section className="mt-4 rounded-xl border border-line/70 bg-ink-850/60 p-3">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <h3 className="type-eyebrow text-fg-subtle">
                  {simple ? 'Did the AI beat the plain screen?' : 'LLM vs. Quant screen · ranking attribution'}
                </h3>
                {scorecard.rankingQuality?.meanSpearmanRho != null ? (
                  <Tooltip label="Spearman rank correlation between the LLM's order and the quant screen's order among the picks it made. 1.00 = identical order; 0 = independent.">
                    <span className="tabular text-2xs text-fg-muted" tabIndex={0}>
                      Spearman ρ {scorecard.rankingQuality.meanSpearmanRho.toFixed(2)} ·{' '}
                      {formatInteger(scorecard.rankingQuality.runsMeasured)} run(s)
                    </span>
                  </Tooltip>
                ) : null}
              </div>
              {!scorecard.rankingQuality ? (
                <p className="mt-2 text-xs text-fg-subtle">
                  No graded run carries quant-rank provenance yet. Once runs generated after the provenance
                  upgrade finish their holding window (or via POST /api/signals/eval-llm), this panel compares
                  the LLM Top 3 against the deterministic Quant Top 3.
                </p>
              ) : (
                <div className="mt-2 grid gap-2 sm:grid-cols-2">
                  <div className="rounded-lg border border-line/60 bg-ink-900/60 px-3 py-2">
                    <p className="type-eyebrow text-fg-subtle">LLM Top 3</p>
                    <p className="tabular mt-1 text-xs text-fg-muted">
                      {scorecard.rankingQuality.modelTop3Resolved > 0
                        ? `${formatProbability(scorecard.rankingQuality.modelTop3WinRate)} win · ${formatR(scorecard.rankingQuality.modelTop3AverageRealizedNetR)} avg · n=${formatInteger(scorecard.rankingQuality.modelTop3Resolved)}`
                        : 'No Top-3 picks resolved yet'}
                    </p>
                  </div>
                  <div className="rounded-lg border border-line/60 bg-ink-900/60 px-3 py-2">
                    <p className="type-eyebrow text-fg-subtle">Quant Screen Top 3</p>
                    <p className="tabular mt-1 text-xs text-fg-muted">
                      {scorecard.rankingQuality.quantTop3Resolved > 0
                        ? `${formatProbability(scorecard.rankingQuality.quantTop3WinRate)} win · ${formatR(scorecard.rankingQuality.quantTop3AverageRealizedNetR)} avg · n=${formatInteger(scorecard.rankingQuality.quantTop3Resolved)}`
                        : 'No Quant Top-3 picks resolved yet'}
                    </p>
                  </div>
                </div>
              )}
            </section>
            </OptionalDisclosure>

            <section className="mt-4 rounded-xl border border-line/70 bg-ink-850/60 p-3">
              <div className="flex items-center gap-1.5">
                <h3 className="type-eyebrow text-fg-subtle">{labels.recent}</h3>
                {simple ? <InfoTip term="risk units (R)" label={R_UNIT_HINT} /> : null}
              </div>
              {scorecard.recentResolved.length === 0 ? (
                <p className="mt-2 text-xs text-fg-subtle">Nothing has resolved yet.</p>
              ) : (
                <ul className="mt-2 space-y-1.5">
                  {scorecard.recentResolved.map((pick) => (
                    <li
                      key={`${pick.ticker}-${pick.runDate}`}
                      className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-line/60 bg-ink-900/60 px-2.5 py-1.5 text-xs"
                    >
                      <span className="flex items-center gap-2">
                        <span className="font-mono font-semibold tracking-wide text-fg">
                          {pick.ticker}
                        </span>
                        <VerdictBadge verdict={pick.edgeVerdict} friendly={simple} />
                        <span className="tabular text-fg-subtle">{formatDate(pick.runDate)}</span>
                      </span>
                      <span className="flex flex-wrap items-center gap-3">
                        <span className="tabular text-fg-subtle">
                          {formatPrice(pick.entryPrice)} →{' '}
                          {pick.outcomeExitPrice != null ? formatPrice(pick.outcomeExitPrice) : '—'}
                        </span>
                        <span
                          className={cn(
                            'tabular type-eyebrow',
                            outcomeTone(pick.outcomeStatus),
                          )}
                        >
                          {describeOutcomeStatus(pick.outcomeStatus)}
                        </span>
                        {pick.outcomeCause && pick.outcomeCause !== 'NONE' ? (
                          <span className="text-2xs text-fg-faint">
                            {describeOutcomeCause(pick.outcomeCause)}
                          </span>
                        ) : null}
                        <span
                          className={cn('tabular font-semibold', realizedTone(pick.realizedNetR))}
                        >
                          {formatR(pick.realizedNetR)}
                        </span>
                        <span className="tabular text-2xs text-fg-faint">
                          {pick.barsHeld != null ? `${pick.barsHeld} ${simple ? 'days' : 'bars'} held` : '—'} ·{' '}
                          {simple ? 'chance it gave' : 'P(win)'}{' '}
                          {pick.winProbability > 0 ? formatProbability(pick.winProbability) : '—'}
                        </span>
                      </span>
                    </li>
                  ))}
                </ul>
              )}
            </section>
          </>
        ) : null}
          </>
        ) : null}

        {view === 'funnel' ? <FunnelAuditPanel horizon={horizon} viewMode={viewMode} /> : null}
        {view === 'accuracy' ? <AccuracyBenchmarkPanel horizon={horizon} viewMode={viewMode} /> : null}
        {view === 'replay' ? <BacktestPanel horizon={horizon} viewMode={viewMode} /> : null}
        {view === 'trainer' ? <ModelTrainerPanel horizon={horizon} viewMode={viewMode} /> : null}
      </DialogContent>
    </Dialog>
  );
}
