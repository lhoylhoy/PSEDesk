import { useEffect, useState } from 'react';
import { signalsApi } from '../../api/signalsApi';
import type { FunnelCohortMetrics, FunnelHighlight, Horizon, SignalFunnelAudit } from '../../types/signals';
import { cn } from '../../lib/cn';
import { formatDate, formatInteger } from '../../lib/formatters';
import { horizonMeta } from '../../lib/horizons';
import {
  describeOutcomeStatus,
  describeScreenDisposition,
  explainScreenDisposition,
} from '../../lib/plainAdvice';
import { fetchQuery, getSnapshot, queryKeys, queryStaleTime } from '../../lib/queryCache';
import { formatProbability, formatR } from '../../lib/riskSizing';
import type { ViewMode } from '../../lib/viewMode';
import { OptionalDisclosure } from '../ui/TechnicalDisclosure';
import { Tooltip } from '../ui/Tooltip';

interface FunnelAuditPanelProps {
  horizon: Horizon;
  /** Simple mode renames the cohorts and folds the per-disposition table into friendlier copy. */
  viewMode?: ViewMode;
}

/**
 * The refused half of every screen, published.
 *
 * The scorecard can only grade what the desk bought, so on its own every filter — the PHP 5M
 * turnover floor, the hard-trap screen, the 25-name cap, the model's own ranking — is
 * unfalsifiable. This panel grades the names those filters refused with the same ATR ladder and
 * the same fee-paid R a pick is graded with, which turns "the floor seems sensible" into a number
 * that can be argued with.
 *
 * Nothing here is a track record and nothing here recomputes a figure: every count, rate and R
 * comes straight from `GET /api/signals/funnel`, and a refused name is never counted as a bet.
 */
export function FunnelAuditPanel({ horizon, viewMode = 'simple' }: FunnelAuditPanelProps) {
  const simple = viewMode === 'simple';
  const [audit, setAudit] = useState<SignalFunnelAudit | null>(null);
  const [status, setStatus] = useState<'idle' | 'loading' | 'ready' | 'error'>('idle');
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const key = queryKeys.funnel(horizon);
    const cached = getSnapshot<SignalFunnelAudit>(key);

    if (cached) {
      setAudit(cached);
      setStatus('ready');
    } else {
      setStatus('loading');
    }

    setError(null);

    // Same deferred-start rule as the scorecard: a StrictMode remount must not leave a 499 in the
    // API log for a request that did reach the server.
    const controller = new AbortController();
    const timer = window.setTimeout(() => {
      fetchQuery({
        key,
        staleTimeMs: queryStaleTime.funnel,
        signal: controller.signal,
        fetcher: (signal) => signalsApi.funnel(horizon, signal),
      })
        .then((result) => {
          if (controller.signal.aborted) {
            return;
          }

          setAudit(result);
          setStatus('ready');
        })
        .catch((caught: unknown) => {
          if (controller.signal.aborted) {
            return;
          }

          setError(caught instanceof Error ? caught.message : 'Could not load the screening funnel.');
          setStatus('error');
        });
    }, 0);

    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [horizon]);

  const meta = horizonMeta[horizon];

  if (status === 'loading') {
    return (
      <p className="mt-4 text-xs text-fg-subtle">
        {simple ? 'Reading what the desk passed on…' : 'Reading the refused half of the screen…'}
      </p>
    );
  }

  if (status === 'error') {
    return (
      <p className="mt-4 text-xs text-rose-400">
        {error ?? (simple ? 'Could not load what the desk passed on.' : 'Could not load the screening funnel.')}
      </p>
    );
  }

  if (!audit) {
    return null;
  }

  const refusedCount =
    audit.candidateNotPickedCohort.evaluatedCount + audit.excludedCohort.evaluatedCount;
  const gradedRefused =
    audit.candidateNotPickedCohort.gradedCount + audit.excludedCohort.gradedCount;

  // No stored funnel rows means no screening run has executed since the audit table was added — the
  // books on the ledger predate it. Saying that beats rendering four empty tables and a 0-of-0 sentence.
  if (audit.totalEvaluated === 0) {
    return (
      <p className="mt-4 rounded-xl border border-line/70 bg-ink-850/60 px-4 py-3 type-body measure text-fg-muted">
        {simple
          ? `No names have been recorded yet for the ${meta.friendlyTab.toLowerCase()} list. The desk writes one row per name it looked at, from the next screening run onwards — the books already stored predate that audit.`
          : `No funnel rows stored for the ${meta.label.toLowerCase()} horizon. Rows are written by the next screening run; runs persisted before the funnel table existed have none, so this page fills in from the first fresh book rather than back-filling history.`}
      </p>
    );
  }

  return (
    <div className="mt-4 space-y-4">
      <section className="rounded-xl border border-line/70 bg-ink-850/60 px-4 py-3">
        <div className="flex flex-wrap items-baseline justify-between gap-2">
          <h3 className="type-eyebrow text-fg-subtle">
            {simple ? 'What the screen looked at' : 'Screening funnel · the refused control group'}
          </h3>
          <span className="tabular text-2xs text-fg-subtle">
            {formatInteger(audit.totalEvaluated)} name(s) over {formatInteger(audit.runCount)} run(s)
          </span>
        </div>
        <p className="mt-1.5 max-w-2xl type-body measure text-fg-muted">
          {simple
            ? `Out of ${formatInteger(audit.totalEvaluated)} names the desk looked at for the ${meta.friendlyTab.toLowerCase()} list, it bought ${formatInteger(audit.pickedCohort.evaluatedCount)} and passed on ${formatInteger(refusedCount)}. Those ${formatInteger(gradedRefused)} passed names are graded too, with the same stop and target a real pick gets — so you can see whether the filter earns its keep.`
            : `Every evaluated name is graded in R on its own reference ATR plan, not just the ${formatInteger(audit.pickedCohort.evaluatedCount)} the desk bought. A refused name is a control group: it never enters the scorecard, the Brier score, the calibration offset or the verdict counts.`}
        </p>
      </section>

      <section className="rounded-xl border border-line/70 bg-ink-850/60 p-3">
        <h3 className="type-eyebrow text-fg-subtle">
          {simple ? 'The three groups' : 'Cohort read · picked vs. passed vs. refused'}
        </h3>
        <div className="scroll-x mt-2">
          <table className="w-full min-w-72 border-collapse text-left">
            <thead>
              <tr className="type-eyebrow text-fg-subtle">
                <th className="py-1.5 font-medium">Group</th>
                <th className="py-1.5 text-right font-medium">{simple ? 'Looked at' : 'Screened'}</th>
                <th className="py-1.5 text-right font-medium">{simple ? 'Checked' : 'Graded'}</th>
                <th className="py-1.5 text-right font-medium">{simple ? 'Never bought' : 'Unfilled'}</th>
                <th className="py-1.5 text-right font-medium">{simple ? 'Made money' : 'Win rate'}</th>
                <th className="py-1.5 text-right font-medium">{simple ? 'Typical result' : 'Avg R'}</th>
                <th className="py-1.5 text-right font-medium">{simple ? 'All together' : 'Total R'}</th>
              </tr>
            </thead>
            <tbody>
              <CohortRow
                label={simple ? 'Bought' : 'Picked'}
                metrics={audit.pickedCohort}
              />
              <CohortRow
                label={simple ? 'Seen but not bought' : 'Ranked, not picked'}
                metrics={audit.candidateNotPickedCohort}
              />
              <CohortRow
                label={simple ? 'Screened out' : 'Excluded by the screen'}
                metrics={audit.excludedCohort}
              />
            </tbody>
          </table>
        </div>
        <p className="mt-2 type-caption text-fg-faint">
          {simple
            ? 'A name that never filled its buy price is counted separately: no position was ever held, so it is neither a win nor a loss.'
            : 'Unfilled limits are counted but never scored — no position was held. If the screened-out cohort resolves better than the picked one over a real sample, the filter is costing the desk money rather than saving it.'}
        </p>
      </section>

      {/* Simple keeps the two friendly reads above; the mechanical tables (which disposition
          every name landed in, and how each turnover band resolved) are depth, so they move one
          drawer down instead of teaching a first-time investor what "min(average, median)" means. */}
      <OptionalDisclosure enabled={simple} title="How the screen graded them">
        <section className="rounded-xl border border-line/70 bg-ink-850/60 p-3">
          <h3 className="type-eyebrow text-fg-subtle">
            {simple ? 'Why names were passed over' : 'Disposition breakdown · where every name went'}
          </h3>
          {audit.byDisposition.length === 0 ? (
            <p className="mt-2 text-xs text-fg-subtle">
              No funnel rows stored for this horizon yet. Rows are written by the next screening run.
            </p>
          ) : (
            <ul className="mt-2 space-y-1.5">
              {audit.byDisposition.map((row) => (
                <li
                  key={row.disposition}
                  className="rounded-lg border border-line/60 bg-ink-900/60 px-2.5 py-1.5 text-xs"
                >
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <Tooltip label={explainScreenDisposition(row.disposition)}>
                      <span className="text-fg-muted" tabIndex={0}>
                        {describeScreenDisposition(row.disposition)}
                      </span>
                    </Tooltip>
                    <span className="flex flex-wrap items-center gap-3">
                      <span className="tabular text-2xs text-fg-subtle">
                        {formatInteger(row.evaluatedCount)} name(s)
                      </span>
                      <span className="tabular text-2xs text-fg-subtle">
                        {formatInteger(row.gradedCount)} {simple ? 'checked' : 'graded'}
                        {row.openCount > 0 ? ` · ${formatInteger(row.openCount)} open` : ''}
                        {row.unfilledCount > 0
                          ? ` · ${formatInteger(row.unfilledCount)} ${simple ? 'never bought' : 'unfilled'}`
                          : ''}
                      </span>
                      <span className="tabular text-fg-muted">
                        {row.gradedCount > 0 ? formatProbability(row.winRate) : '—'} {simple ? 'made money' : 'win'}
                      </span>
                      <span
                        className={cn(
                          'tabular font-semibold',
                          row.gradedCount === 0
                            ? 'text-fg-subtle'
                            : row.averageRealizedNetR > 0
                              ? 'text-mint-400'
                              : 'text-rose-400',
                        )}
                      >
                        {row.gradedCount > 0 ? formatR(row.averageRealizedNetR) : '—'} {simple ? 'typical' : 'avg'}
                      </span>
                      {simple ? null : (
                        <span className="tabular text-2xs text-fg-faint">
                          avg screen score {row.avgPreScore.toFixed(1)}
                        </span>
                      )}
                    </span>
                  </div>
                  {row.topReasons.length > 0 ? (
                    <p className="mt-1 type-caption text-fg-faint">{row.topReasons.join(' · ')}</p>
                  ) : null}
                </li>
              ))}
            </ul>
          )}
          <p className="mt-2 type-caption text-fg-faint">
            Reasons are written by the server from the figures the filter actually applied, so the same
            refusal reads the same way twice and the commonest ones can be counted.
          </p>
        </section>


        <section className="rounded-xl border border-line/70 bg-ink-850/60 p-3">
          <div className="flex flex-wrap items-baseline justify-between gap-2">
            <h3 className="type-eyebrow text-fg-subtle">
              {simple ? 'Is the ₱5,000,000 floor right?' : 'Liquidity floor sensitivity · ₱5M threshold'}
            </h3>
            <span className="tabular text-2xs text-fg-faint">
              {formatInteger(audit.liquidityFloorSensitivity.reduce((total, bucket) => total + bucket.gradedCount, 0))}{' '}
              {simple ? 'checked' : 'graded'}
            </span>
          </div>
          <div className="scroll-x mt-2">
            <table className="w-full min-w-64 border-collapse text-left">
              <thead>
                <tr className="type-eyebrow text-fg-subtle">
                  <th className="py-1.5 font-medium">20-day turnover</th>
                  <th className="py-1.5 text-right font-medium">{simple ? 'Looked at' : 'Screened'}</th>
                  <th className="py-1.5 text-right font-medium">{simple ? 'Checked' : 'Graded'}</th>
                  <th className="py-1.5 text-right font-medium">{simple ? 'Made money' : 'Win rate'}</th>
                  <th className="py-1.5 text-right font-medium">{simple ? 'Typical result' : 'Avg R'}</th>
                </tr>
              </thead>
              <tbody>
                {audit.liquidityFloorSensitivity.map((bucket) => (
                  <tr key={bucket.bucketLabel} className="border-t border-line/50">
                    <td className="tabular py-1.5 text-xs text-fg-muted">{bucket.bucketLabel}</td>
                    <td className="tabular py-1.5 text-right text-xs text-fg-muted">
                      {formatInteger(bucket.evaluatedCount)}
                    </td>
                    <td className="tabular py-1.5 text-right text-xs text-fg-subtle">
                      {formatInteger(bucket.gradedCount)}
                    </td>
                    <td className="tabular py-1.5 text-right text-xs text-fg-muted">
                      {bucket.gradedCount > 0 ? formatProbability(bucket.winRate) : '—'}
                    </td>
                    <td
                      className={cn(
                        'tabular py-1.5 text-right text-xs font-medium',
                        bucket.gradedCount === 0
                          ? 'text-fg-subtle'
                          : bucket.averageRealizedNetR > 0
                            ? 'text-mint-400'
                            : 'text-rose-400',
                      )}
                    >
                      {bucket.gradedCount > 0 ? formatR(bucket.averageRealizedNetR) : '—'}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="mt-2 type-caption text-fg-faint">
            {simple
              ? 'A name is placed by the weaker of its average and median turnover, because the desk requires both to clear the floor. If the band just under ₱5M makes as much money as the band above it, the floor is refusing trade the desk could take.'
              : 'A name is banded by min(average, median) turnover, matching the floor rule that demands both clear PHP 5,000,000 and that at least 16 of the last 20 sessions traded. A near-floor band that resolves as well as the liquid band argues for lowering the threshold; a worse one argues the floor is earning its keep.'}
          </p>
        </section>
      </OptionalDisclosure>

      <div className="grid gap-4 lg:grid-cols-2">
        <HighlightList
          title={simple ? 'Losses the filter saved you' : 'Biggest avoided losses'}
          hint={
            simple
              ? 'Names the desk passed on that would have hit their cut-loss. Nothing was actually bought, so this is money the filter avoided risking — not profit it made.'
              : 'Refused names whose reference plan hit its stop. A refused name is not a position the desk held, so this is the cost the filter avoided — never a P&L it booked.'
          }
          rows={audit.biggestAvoidedLosses}
          tone="text-rose-400"
          emptyLabel={simple ? 'Nothing the desk passed on has lost money yet.' : 'No refused name has resolved at a loss yet.'}
        />
        <HighlightList
          title={simple ? 'Winners the filter cost you' : 'Biggest missed winners'}
          hint={
            simple
              ? 'Names the desk passed on that would have reached their target. The desk never owned them, so this is what the filter cost, not advice it gave.'
              : "Refused names whose reference plan reached its target, measured with the same ladder. This is the filter's opportunity cost — not a claim that the desk would have taken them."
          }
          rows={audit.biggestMissedWinners}
          tone="text-mint-400"
          emptyLabel={simple ? 'Nothing the desk passed on has reached its target yet.' : 'No refused name has resolved at a profit yet.'}
        />
      </div>

      <p className="type-caption text-fg-faint">
        {simple
          ? 'This page is about the filter, not about money you made. A name the desk passed on was never a position anyone held, so grading it can only answer one question: was the filter right to say no?'
          : 'This page measures the screen, not the book: no figure here is part of the scorecard’s KPIs, its Brier score, its calibration offset or its verdict counts. A refused name was never a bet, so grading it can only ever tell you whether the filter was right.'}
      </p>
    </div>
  );
}

/** One cohort of the funnel as a table row. An unfilled limit is counted, never scored. */
function CohortRow({ label, metrics }: { label: string; metrics: FunnelCohortMetrics }) {
  const graded = metrics.gradedCount > 0;

  return (
    <tr className="border-t border-line/50">
      <td className="py-1.5 text-xs text-fg-muted">{label}</td>
      <td className="tabular py-1.5 text-right text-xs text-fg-muted">
        {formatInteger(metrics.evaluatedCount)}
      </td>
      <td className="tabular py-1.5 text-right text-xs text-fg-subtle">
        {formatInteger(metrics.gradedCount)}
      </td>
      <td className="tabular py-1.5 text-right text-xs text-fg-subtle">
        {formatInteger(metrics.unfilledCount)}
      </td>
      <td className="tabular py-1.5 text-right text-xs text-fg-muted">
        {graded ? formatProbability(metrics.winRate) : '—'}
      </td>
      <td
        className={cn(
          'tabular py-1.5 text-right text-xs font-medium',
          !graded ? 'text-fg-subtle' : metrics.averageRealizedNetR > 0 ? 'text-mint-400' : 'text-rose-400',
        )}
      >
        {graded ? formatR(metrics.averageRealizedNetR) : '—'}
      </td>
      <td className="tabular py-1.5 text-right text-xs text-fg-subtle">
        {formatR(metrics.totalRealizedNetR)}
      </td>
    </tr>
  );
}

/** The refused names a filter either spared the desk or cost it, worst/best first. */
function HighlightList({
  title,
  hint,
  rows,
  tone,
  emptyLabel,
}: {
  title: string;
  hint: string;
  rows: FunnelHighlight[];
  tone: string;
  emptyLabel: string;
}) {
  return (
    <section className="rounded-xl border border-line/70 bg-ink-850/60 p-3">
      <Tooltip label={hint}>
        <h3 className="type-eyebrow text-fg-subtle" tabIndex={0}>
          {title}
        </h3>
      </Tooltip>
      {rows.length === 0 ? (
        <p className="mt-2 text-xs text-fg-subtle">{emptyLabel}</p>
      ) : (
        <ul className="mt-2 space-y-1.5">
          {rows.map((row) => (
            <li
              key={`${row.ticker}-${row.runDate}-${row.disposition}`}
              className="rounded-lg border border-line/60 bg-ink-900/60 px-2.5 py-1.5 text-xs"
            >
              <div className="flex flex-wrap items-center justify-between gap-2">
                <span className="flex items-center gap-2">
                  <span className="font-mono font-semibold tracking-wide text-fg">{row.ticker}</span>
                  <span className="tabular text-fg-subtle">{formatDate(row.runDate)}</span>
                  <Tooltip label={explainScreenDisposition(row.disposition)}>
                    <span className="text-2xs text-fg-faint" tabIndex={0}>
                      {describeScreenDisposition(row.disposition)}
                    </span>
                  </Tooltip>
                </span>
                <span className="flex items-center gap-3">
                  <span className="tabular text-2xs text-fg-subtle">
                    {describeOutcomeStatus(row.outcomeStatus)}
                  </span>
                  <span className={cn('tabular font-semibold', tone)}>{formatR(row.realizedNetR)}</span>
                </span>
              </div>
              <p className="mt-0.5 type-caption text-fg-faint">{row.reason}</p>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

