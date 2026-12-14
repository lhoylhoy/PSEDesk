import { useEffect, useState } from 'react';
import { signalsApi } from '../../api/signalsApi';
import type {
  AccuracyReport,
  Horizon,
  HorizonAccuracyRow,
  PromptEvalHistoryItem,
  ReadinessGate,
} from '../../types/signals';
import { cn } from '../../lib/cn';
import { formatDate, formatInteger, formatTimestamp } from '../../lib/formatters';
import { horizonMeta } from '../../lib/horizons';
import {
  describeBenchmarkOutcome,
  describeGate,
  describeGateStatus,
  describeMarketCall,
  describeMarketMeasurement,
  describeVerdict,
  describeVetoOutcome,
  explainGate,
  explainMarketMeasurement,
  explainVerdict,
  gateStatusTone,
} from '../../lib/accuracyLabels';
import {
  fetchQuery,
  getSnapshot,
  invalidateQueries,
  queryKeys,
  queryStaleTime,
} from '../../lib/queryCache';
import { formatProbability, formatR } from '../../lib/riskSizing';
import type { ViewMode } from '../../lib/viewMode';
import { Button } from '../ui/Button';
import { OptionalDisclosure } from '../ui/TechnicalDisclosure';
import { Tooltip } from '../ui/Tooltip';

interface AccuracyBenchmarkPanelProps {
  horizon: Horizon;
  /** Simple mode explains each gate in plain words and folds the history table into a drawer. */
  viewMode?: ViewMode;
}

/** PROVEN is good news, FAILING is bad news, and UNPROVEN is neither — so it stays amber. */
function verdictTone(verdict: string): string {
  if (verdict === 'PROVEN') {
    return 'text-mint-400';
  }

  if (verdict === 'FAILING') {
    return 'text-rose-400';
  }

  return 'text-amber-400';
}

function GateRow({ gate, simple }: { gate: ReadinessGate; simple: boolean }) {
  return (
    <li className="flex flex-wrap items-start justify-between gap-2 rounded-lg border border-line/60 bg-ink-900/60 px-2.5 py-2">
      <Tooltip label={explainGate(gate.gate)}>
        <span className="text-xs text-fg-muted" tabIndex={0}>
          {describeGate(gate.gate)}
        </span>
      </Tooltip>
      <span className="flex flex-col items-end gap-0.5">
        <span className={cn('tabular type-eyebrow', gateStatusTone(gate.status))}>
          {describeGateStatus(gate.status)}
        </span>
        {simple ? null : (
          <span className="tabular max-w-md text-right text-2xs text-fg-faint">{gate.detail}</span>
        )}
      </span>
    </li>
  );
}

function HorizonTableRow({
  row,
  horizon,
  simple,
}: {
  row: HorizonAccuracyRow;
  horizon: Horizon;
  simple: boolean;
}) {
  const current = row.horizon === horizon;
  const endorsed = row.endorsed;

  return (
    <tr className={cn('border-t border-line/50', current ? 'bg-mint-400/5' : undefined)}>
      <td className="py-1.5 text-xs font-semibold text-fg-muted">
        {simple ? (horizonMeta[row.horizon as Horizon]?.friendlyTab ?? row.horizon) : row.horizon}
        {current ? <span className="ml-1 text-2xs text-mint-400">· this list</span> : null}
      </td>
      <td className="tabular py-1.5 text-right text-xs text-fg-muted">
        {endorsed ? `${formatInteger(endorsed.resolvedCount)} / ${formatInteger(endorsed.picks)}` : '—'}
        {endorsed && endorsed.distinctResolvedTickers != null &&
        endorsed.distinctResolvedTickers > 0 &&
        endorsed.distinctResolvedTickers < endorsed.resolvedCount ? (
          <span
            className="ml-1 type-eyebrow text-fg-subtle"
            title={`${formatInteger(endorsed.distinctResolvedTickers)} distinct name(s) behind those graded rows — a name republished in another book or session is a correlated row, not another bet.`}
          >
            · {formatInteger(endorsed.distinctResolvedTickers)} name
            {endorsed.distinctResolvedTickers === 1 ? '' : 's'}
          </span>
        ) : null}
      </td>
      <td className="tabular py-1.5 text-right text-xs text-fg-muted">
        {endorsed && endorsed.resolvedCount > 0 ? formatProbability(endorsed.winRate) : '—'}
      </td>
      <td
        className={cn(
          'tabular py-1.5 text-right text-xs font-semibold',
          endorsed && endorsed.resolvedCount > 0
            ? endorsed.averageRealizedNetR > 0
              ? 'text-mint-400'
              : 'text-rose-400'
            : 'text-fg-subtle',
        )}
      >
        {endorsed && endorsed.resolvedCount > 0 ? formatR(endorsed.averageRealizedNetR) : '—'}
      </td>
      <td className={cn('tabular py-1.5 text-right type-eyebrow', verdictTone(row.verdict))}>
        {simple ? describeVerdict(row.verdict) : row.verdict}
      </td>
    </tr>
  );
}

/**
 * The desk's accuracy and readiness report, plus the paid AI-versus-screen test.
 *
 * The scorecard grades one book's picks and the funnel grades what the screen refused; this tab is
 * the only place that puts all four books, the market-direction call and the persisted
 * LLM-versus-Quant benchmark side by side and answers the single question a reader actually has:
 * can any of this be trusted yet? Every figure comes from `GET /api/signals/accuracy` — the panel
 * never recomputes a number, and a gate with no evidence stays `PENDING` rather than being
 * flattered into a pass.
 */
export function AccuracyBenchmarkPanel({
  horizon,
  viewMode = 'simple',
}: AccuracyBenchmarkPanelProps) {
  const simple = viewMode === 'simple';
  const [report, setReport] = useState<AccuracyReport | null>(null);
  const [history, setHistory] = useState<PromptEvalHistoryItem[] | null>(null);
  const [status, setStatus] = useState<'idle' | 'loading' | 'ready' | 'error'>('idle');
  const [error, setError] = useState<string | null>(null);
  const [running, setRunning] = useState(false);
  const [runError, setRunError] = useState<string | null>(null);
  const [runNote, setRunNote] = useState<string | null>(null);
  const [refreshToken, setRefreshToken] = useState(0);

  useEffect(() => {
    const accuracyKey = queryKeys.accuracy;
    const historyKey = queryKeys.evalHistory(horizon);
    const cachedReport = getSnapshot<AccuracyReport>(accuracyKey);
    const cachedHistory = getSnapshot<PromptEvalHistoryItem[]>(historyKey);

    if (cachedReport && cachedHistory) {
      setReport(cachedReport);
      setHistory(cachedHistory);
      setStatus('ready');
    } else {
      setStatus('loading');
    }

    setError(null);

    // Same deferred-start rule as the other panels: a StrictMode remount must not leave a 499 in
    // the API log for a request that already reached the server.
    const controller = new AbortController();
    const timer = window.setTimeout(() => {
      Promise.all([
        fetchQuery({
          key: accuracyKey,
          staleTimeMs: queryStaleTime.accuracy,
          signal: controller.signal,
          fetcher: (signal) => signalsApi.accuracy(signal),
        }),
        fetchQuery({
          key: historyKey,
          staleTimeMs: queryStaleTime.evalHistory,
          signal: controller.signal,
          fetcher: (signal) => signalsApi.evalLlmHistory(horizon, 10, signal),
        }),
      ])
        .then(([nextReport, nextHistory]) => {
          if (controller.signal.aborted) {
            return;
          }

          setReport(nextReport);
          setHistory(nextHistory);
          setStatus('ready');
        })
        .catch((caught: unknown) => {
          if (controller.signal.aborted) {
            return;
          }

          setError(
            caught instanceof Error ? caught.message : 'Could not load the accuracy report.',
          );
          setStatus('error');
        });
    }, 0);

    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [horizon, refreshToken]);

  const runBenchmark = () => {
    if (running) {
      return;
    }

    setRunning(true);
    setRunError(null);
    setRunNote(null);

    // Five sessions is the server default: enough to grade, small enough to stay one paid call.
    signalsApi
      .evalLlm(horizon, 5)
      .then((result) => {
        setRunNote(
          `Graded ${formatInteger(result.sessionsEvaluated)} session(s) with ${result.model}: ` +
            `AI top-three ${formatProbability(result.llmSummary.top3WinRate)} vs ` +
            `screen ${formatProbability(result.quantBaselineSummary.top3WinRate)}; ` +
            `the model struck ${formatInteger(result.vetoDiagnostics?.vetoedCount ?? 0)} screen pick(s) off.`,
        );
        // The run is stored server-side, so both the report and this book's history changed.
        invalidateQueries(queryKeys.accuracy);
        invalidateQueries(queryKeys.evalHistory(horizon));
        setRefreshToken((token) => token + 1);
      })
      .catch((caught: unknown) => {
        setRunError(caught instanceof Error ? caught.message : 'The benchmark could not be run.');
      })
      .finally(() => setRunning(false));
  };

  if (status === 'loading') {
    return (
      <p className="mt-4 text-xs text-fg-subtle">
        {simple
          ? 'Checking whether any of this can be trusted yet…'
          : 'Building the readiness report…'}
      </p>
    );
  }

  if (status === 'error') {
    return (
      <p className="mt-4 text-xs text-rose-400">{error ?? 'Could not load the accuracy report.'}</p>
    );
  }

  if (!report) {
    return null;
  }

  const meta = horizonMeta[horizon];
  const currentRow = report.horizons.find((row) => row.horizon === horizon) ?? null;
  const latestBenchmark = history?.[0] ?? null;

  return (
    <div className="mt-4 space-y-4">
      <section className="rounded-xl border border-line/70 bg-ink-850/60 px-4 py-3">
        <div className="flex flex-wrap items-baseline justify-between gap-2">
          <h3 className="type-eyebrow text-fg-subtle">
            {simple ? 'Can you trust this desk?' : 'Readiness verdict · all four books'}
          </h3>
          <span className="tabular text-2xs text-fg-faint">
            as of {formatDate(report.asOfDate)} · built {formatTimestamp(report.generatedAtUtc)}
          </span>
        </div>
        <p className={cn('mt-1 text-lg font-semibold', verdictTone(report.overallVerdict))}>
          {describeVerdict(report.overallVerdict)}
        </p>
        <p className="mt-1 type-body measure text-fg-muted">{explainVerdict(report.overallVerdict)}</p>
      </section>

      <section className="rounded-xl border border-line/70 bg-ink-850/60 p-3">
        <h3 className="type-eyebrow text-fg-subtle">
          {simple ? 'The five checks' : 'Readiness gates · PASS earned, PENDING unmeasured'}
        </h3>
        <ul className="mt-2 space-y-1.5">
          {report.overallGates.map((gate) => (
            <GateRow key={gate.gate} gate={gate} simple={simple} />
          ))}
        </ul>
        <p className="mt-2 type-caption text-fg-faint">
          {simple
            ? '“Not measured yet” is neither a pass nor a failure — it means the desk has not collected the trades or the test that would settle it. A failure is real evidence going the wrong way.'
            : 'A gate passes only on evidence that exists. PENDING means the measurement is missing, not that the desk declined to run it; FAIL means the evidence exists and is negative. The report never fills a gap with a zero.'}
        </p>
      </section>

      <section className="rounded-xl border border-line/70 bg-ink-850/60 p-3">
        <div className="flex flex-wrap items-baseline justify-between gap-2">
          <h3 className="type-eyebrow text-fg-subtle">
            {simple ? 'Did the desk call the market right?' : 'Market-direction grading'}
          </h3>
          <span className="tabular text-2xs text-fg-muted">
            {report.marketDirection.resolvedCalls > 0
              ? `${report.marketDirection.accuracyPct.toFixed(1)}% over ${formatInteger(report.marketDirection.resolvedCalls)} call(s)`
              : describeMarketMeasurement(report.marketDirection.measurementStatus)}
          </span>
        </div>
        {report.marketDirection.calls.every((call) => call.calls === 0) ? (
          <p className="mt-2 text-xs text-fg-subtle">
            {simple
              ? 'No stored sessions yet, so there is no market call to grade.'
              : `No stored market snapshot carries a benchmark return, so nothing can be graded against the ${report.marketDirection.forwardWindowSessions}-session window.`}
          </p>
        ) : (
          <div className="scroll-x mt-2">
            <table className="w-full min-w-72 border-collapse text-left">
              <thead>
                <tr className="type-eyebrow text-fg-subtle">
                  <th className="py-1.5 font-medium">Call</th>
                  <th className="py-1.5 text-right font-medium">Graded</th>
                  <th className="py-1.5 text-right font-medium">Hit rate</th>
                  <th className="py-1.5 text-right font-medium">Avg PSEi move</th>
                  <th className="py-1.5 text-right font-medium">Up sessions</th>
                </tr>
              </thead>
              <tbody>
                {report.marketDirection.calls.map((call) => (
                  <tr key={call.call} className="border-t border-line/50">
                    <td className="py-1.5 text-xs text-fg-muted">{describeMarketCall(call.call)}</td>
                    <td className="tabular py-1.5 text-right text-xs text-fg-muted">
                      {formatInteger(call.resolvedCalls)} / {formatInteger(call.calls)}
                    </td>
                    <td className="tabular py-1.5 text-right text-xs text-fg-muted">
                      {call.isNeutral || call.resolvedCalls === 0
                        ? '—'
                        : `${call.accuracyPct.toFixed(1)}%`}
                    </td>
                    <td className="tabular py-1.5 text-right text-xs text-fg-muted">
                      {call.resolvedCalls === 0
                        ? '—'
                        : `${call.averageForwardReturnPct > 0 ? '+' : ''}${call.averageForwardReturnPct.toFixed(2)}%`}
                    </td>
                    <td className="tabular py-1.5 text-right text-xs text-fg-muted">
                      {call.resolvedCalls === 0 ? '—' : `${call.positiveForwardReturnPct.toFixed(0)}%`}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        {report.marketDirection.resolvedCalls === 0 &&
        report.marketDirection.calls.some((call) => call.calls > 0) ? (
          <p className="mt-2 text-xs text-amber-400">
            {simple
              ? explainMarketMeasurement(
                  report.marketDirection.measurementStatus,
                  report.marketDirection.sessionsWithBenchmarkReturn,
                  report.marketDirection.totalSnapshots,
                )
              : report.marketDirection.measurementNote}
          </p>
        ) : null}
        <p className="mt-2 type-caption text-fg-faint">
          {simple
            ? `A call is graded against how the market moved over the ${report.marketDirection.forwardWindowSessions} sessions that followed it. “Ride the wave” is right when the market rose; “stay in cash” is right when it fell; “be selective” is a do-less call, so it is reported but not scored.`
            : `Each stored session is re-evaluated by the current deterministic rules and graded on the benchmark’s own session returns, compounded over the ${report.marketDirection.forwardWindowSessions} sessions that follow. BE_SELECTIVE is neutral by construction and excluded from the accuracy headline. A session whose benchmark return is unreported stays unresolved — the old level-based grading read 0.0% over 0 calls whenever the PSEi history feed was dark, which is a missing measurement printed as a failing score.`}
        </p>
      </section>

      <section className="rounded-xl border border-line/70 bg-ink-850/60 p-3">
        <h3 className="type-eyebrow text-fg-subtle">
          {simple ? 'One table, all four lists' : 'All four books · endorsed record only'}
        </h3>
        <div className="scroll-x mt-2">
          <table className="w-full min-w-80 border-collapse text-left">
            <thead>
              <tr className="type-eyebrow text-fg-subtle">
                <th className="py-1.5 font-medium">Book</th>
                <th className="py-1.5 text-right font-medium">Graded</th>
                <th className="py-1.5 text-right font-medium">Hit rate</th>
                <th className="py-1.5 text-right font-medium">Avg result</th>
                <th className="py-1.5 text-right font-medium">Verdict</th>
              </tr>
            </thead>
            <tbody>
              {report.horizons.map((row) => (
                <HorizonTableRow key={row.horizon} row={row} horizon={horizon} simple={simple} />
              ))}
            </tbody>
          </table>
        </div>
        <p className="mt-2 type-caption text-fg-faint">
          {simple
            ? 'Only the picks the desk told you to take are counted here — the trade and small-size names, never the ones it only told you to watch. “Graded” means the holding window has finished.'
            : 'TRADE + SMALL_SIZE only. The all-picks headline on the scorecard also counts WATCH_ONLY rows, which are negative-expectancy by construction and cannot measure the actionable record.'}
        </p>
      </section>

      <section className="rounded-xl border border-line/70 bg-ink-850/60 p-3">
        <div className="flex flex-wrap items-baseline justify-between gap-2">
          <h3 className="type-eyebrow text-fg-subtle">
            {simple ? 'Test the AI against the plain screen' : 'LLM-vs-Quant benchmark · stored history'}
          </h3>
          <Button variant="secondary" busy={running} onClick={runBenchmark}>
            {running ? 'Running…' : simple ? 'Run the test (1 AI call)' : 'Run 5 sessions'}
          </Button>
        </div>
        <p className="mt-1 type-caption text-fg-faint">
          {simple
            ? `Replays five past sessions for the ${meta.friendlyTab.toLowerCase()} list and asks both the AI and the plain screen to pick — and then a third time with the screen in charge and the AI only allowed to strike names off. The result is saved, so it can be compared with earlier runs. This spends one paid model call.`
            : `Walk-forward replay over five historical ${meta.label.toLowerCase()} sessions: the LLM ranker, the deterministic Quant Top-10 and the veto arm (the screen's own order with the model's refusals removed) graded on real forward OHLC bars with strictly causal prefixes. The run is persisted; one paid model call.`}
        </p>

        {runError ? <p className="mt-2 text-xs text-rose-400">{runError}</p> : null}
        {runNote ? <p className="mt-2 text-xs text-mint-400">{runNote}</p> : null}

        {latestBenchmark === null ? (
          <p className="mt-3 rounded-lg border border-line/60 bg-ink-900/60 px-2.5 py-2 text-xs text-fg-subtle">
            {simple
              ? 'No test has been stored for this list yet, so the “does the AI beat the screen” check stays not measured until one runs.'
              : 'No persisted benchmark for this book. The LLM_BEATS_QUANT gate falls back to the live ranking read until one is run.'}
          </p>
        ) : (
          <div className="mt-3 space-y-2">
            {simple ? null : (
              <div className="flex flex-wrap items-baseline justify-between gap-2">
                <span className="tabular text-2xs text-fg-faint">
                  {formatTimestamp(latestBenchmark.evaluatedAtUtc)} · {latestBenchmark.model} ·{' '}
                  {formatInteger(latestBenchmark.sessionsEvaluated)} session(s)
                </span>
                <span className="tabular text-2xs text-fg-subtle">
                  ρ{' '}
                  {latestBenchmark.meanSpearmanRho === null
                    ? '—'
                    : latestBenchmark.meanSpearmanRho.toFixed(2)}{' '}
                  ·{' '}
                  {formatInteger(
                    latestBenchmark.totalPromptTokens + latestBenchmark.totalCompletionTokens,
                  )}{' '}
                  tokens · {(latestBenchmark.totalLatencyMs / 1000).toFixed(1)}s
                </span>
              </div>
            )}
            <div className="grid gap-2 sm:grid-cols-3">
              <div className="rounded-lg border border-line/60 bg-ink-900/60 px-3 py-2">
                <p className="type-eyebrow text-fg-subtle">AI ranker</p>
                <p className="tabular mt-1 text-xs text-fg-muted">
                  Top 3: {formatProbability(latestBenchmark.llmSummary.top3WinRate)} hit ·{' '}
                  {formatR(latestBenchmark.llmSummary.top3MeanRealizedNetR)} avg
                  {simple ? '' : ` · n=${formatInteger(latestBenchmark.llmSummary.top3Resolved)}`}
                </p>
                <p className="tabular mt-0.5 text-2xs text-fg-faint">
                  All picks: {formatProbability(latestBenchmark.llmSummary.winRate)} hit ·{' '}
                  {formatR(latestBenchmark.llmSummary.meanRealizedNetR)} avg
                </p>
              </div>
              <div className="rounded-lg border border-line/60 bg-ink-900/60 px-3 py-2">
                <p className="type-eyebrow text-fg-subtle">Plain screen</p>
                <p className="tabular mt-1 text-xs text-fg-muted">
                  Top 3: {formatProbability(latestBenchmark.quantBaselineSummary.top3WinRate)} hit ·{' '}
                  {formatR(latestBenchmark.quantBaselineSummary.top3MeanRealizedNetR)} avg
                  {simple ? '' : ` · n=${formatInteger(latestBenchmark.quantBaselineSummary.top3Resolved)}`}
                </p>
                <p className="tabular mt-0.5 text-2xs text-fg-faint">
                  All picks: {formatProbability(latestBenchmark.quantBaselineSummary.winRate)} hit ·{' '}
                  {formatR(latestBenchmark.quantBaselineSummary.meanRealizedNetR)} avg
                </p>
              </div>
              <div className="rounded-lg border border-line/60 bg-ink-900/60 px-3 py-2">
                <p className="type-eyebrow text-fg-subtle">Screen + AI veto</p>
                {latestBenchmark.vetoSummary === null ? (
                  <p className="tabular mt-1 text-xs text-fg-subtle">
                    Not measured on this run.
                  </p>
                ) : (
                  <>
                    <p className="tabular mt-1 text-xs text-fg-muted">
                      Top 3: {formatProbability(latestBenchmark.vetoSummary.top3WinRate)} hit ·{' '}
                      {formatR(latestBenchmark.vetoSummary.top3MeanRealizedNetR)} avg
                      {simple ? '' : ` · n=${formatInteger(latestBenchmark.vetoSummary.top3Resolved)}`}
                    </p>
                    <p className="tabular mt-0.5 text-2xs text-fg-faint">
                      All picks: {formatProbability(latestBenchmark.vetoSummary.winRate)} hit ·{' '}
                      {formatR(latestBenchmark.vetoSummary.meanRealizedNetR)} avg
                    </p>
                  </>
                )}
              </div>
            </div>
            <p className="type-caption text-fg-muted">{describeBenchmarkOutcome(latestBenchmark)}</p>
            {describeVetoOutcome(latestBenchmark) === null ? null : (
              <p className="type-caption text-fg-muted">{describeVetoOutcome(latestBenchmark)}</p>
            )}
          </div>
        )}
      </section>

      <OptionalDisclosure enabled={simple} title="Benchmark history & run details">
      {simple && latestBenchmark !== null ? (
        <div className="flex flex-wrap items-baseline justify-between gap-2 rounded-xl border border-line/70 bg-ink-850/60 px-3 py-2">
          <span className="tabular text-2xs text-fg-faint">
            {formatTimestamp(latestBenchmark.evaluatedAtUtc)} · {latestBenchmark.model} ·{' '}
            {formatInteger(latestBenchmark.sessionsEvaluated)} session(s)
          </span>
          <span className="tabular text-2xs text-fg-subtle">
            ρ{' '}
            {latestBenchmark.meanSpearmanRho === null
              ? '—'
              : latestBenchmark.meanSpearmanRho.toFixed(2)}{' '}
            ·{' '}
            {formatInteger(
              latestBenchmark.totalPromptTokens + latestBenchmark.totalCompletionTokens,
            )}{' '}
            tokens · {(latestBenchmark.totalLatencyMs / 1000).toFixed(1)}s
          </span>
        </div>
      ) : null}

      <section className="rounded-xl border border-line/70 bg-ink-850/60 p-3">
        <h3 className="type-eyebrow text-fg-subtle">
          {simple ? 'Earlier tests' : 'Stored benchmark history'}
        </h3>
        {history === null || history.length === 0 ? (
          <p className="mt-2 text-xs text-fg-subtle">No stored runs for this book yet.</p>
        ) : (
          <ul className="mt-2 space-y-1.5">
            {history.map((run) => (
              <li
                key={run.id}
                className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-line/60 bg-ink-900/60 px-2.5 py-1.5 text-xs"
              >
                <span className="tabular text-fg-subtle">
                  {formatTimestamp(run.evaluatedAtUtc)} · {run.model}
                </span>
                <span className="flex flex-wrap items-center gap-3">
                  <span className="tabular text-2xs text-fg-muted">
                    AI {formatProbability(run.llmSummary.top3WinRate)} · screen{' '}
                    {formatProbability(run.quantBaselineSummary.top3WinRate)}
                  </span>
                  <span
                    className={cn(
                      'tabular text-2xs font-semibold',
                      run.deltaMeanRealizedNetR >= 0 ? 'text-mint-400' : 'text-rose-400',
                    )}
                  >
                    Δ {formatR(run.deltaMeanRealizedNetR)}
                  </span>
                </span>
              </li>
            ))}
          </ul>
        )}
        <p className="mt-2 type-caption text-fg-faint">
          {simple
            ? 'Every test you run is kept. A newer test replaces nothing — the newest one decides whether the AI check passes, so an older good day cannot hide a newer bad one.'
            : `Newest run per book decides LLM_BEATS_QUANT. Deltas are model minus screen in mean realized R; top-three rates are fractions, so 0.33 reads as one in three. Showing the last ${formatInteger(history?.length ?? 0)} of up to 200.`}
        </p>
      </section>
      </OptionalDisclosure>

      {currentRow ? (
        <OptionalDisclosure
          enabled={simple}
          title={`Checks for ${meta.friendlyTab} only`}
        >
        <section className="rounded-xl border border-line/70 bg-ink-850/60 p-3">
          <h3 className="type-eyebrow text-fg-subtle">
            {simple ? `${meta.friendlyTab} checks` : `${currentRow.horizon} readiness detail`}
          </h3>
          <ul className="mt-2 space-y-1.5">
            {currentRow.gates.map((gate) => (
              <GateRow key={gate.gate} gate={gate} simple={simple} />
            ))}
          </ul>
          <OptionalDisclosure enabled={simple} title={simple ? 'The raw numbers' : 'Detail'}>
            <dl className="mt-2 grid gap-x-4 gap-y-1 text-xs sm:grid-cols-2">
              <div className="flex items-baseline justify-between gap-2">
                <dt className="text-fg-subtle">All picks graded</dt>
                <dd className="tabular text-fg-muted">
                  {formatInteger(currentRow.resolvedCount)} / {formatInteger(currentRow.totalPicks)}
                </dd>
              </div>
              <div className="flex items-baseline justify-between gap-2">
                <dt className="text-fg-subtle">All-picks hit rate</dt>
                <dd className="tabular text-fg-muted">{formatProbability(currentRow.winRate)}</dd>
              </div>
              <div className="flex items-baseline justify-between gap-2">
                <dt className="text-fg-subtle">All-picks expectancy</dt>
                <dd className="tabular text-fg-muted">{formatR(currentRow.expectancyR)}</dd>
              </div>
              <div className="flex items-baseline justify-between gap-2">
                <dt className="text-fg-subtle">Profit factor</dt>
                <dd className="tabular text-fg-muted">{currentRow.profitFactor.toFixed(2)}</dd>
              </div>
              <div className="flex items-baseline justify-between gap-2">
                <dt className="text-fg-subtle">Brier (lower is better)</dt>
                <dd className="tabular text-fg-muted">
                  {currentRow.forecastedCount === 0 ? '—' : currentRow.brierScore.toFixed(3)}
                </dd>
              </div>
              <div className="flex items-baseline justify-between gap-2">
                <dt className="text-fg-subtle">Calibration error</dt>
                <dd className="tabular text-fg-muted">
                  {currentRow.forecastedCount === 0
                    ? '—'
                    : `${currentRow.expectedCalibrationErrorPct.toFixed(1)} pts`}
                </dd>
              </div>
              <div className="flex items-baseline justify-between gap-2">
                <dt className="text-fg-subtle">Funnel lift vs model-skipped</dt>
                <dd className="tabular text-fg-muted">
                  {currentRow.funnelLift.winRateLiftVsModelSkippedPct.toFixed(1)} pts ·{' '}
                  {formatR(currentRow.funnelLift.averageRealizedRLiftVsModelSkipped)}
                </dd>
              </div>
              <div className="flex items-baseline justify-between gap-2">
                <dt className="text-fg-subtle">Holdout model</dt>
                <dd className="tabular text-fg-muted">
                  {currentRow.holdout.status} · {formatInteger(currentRow.holdout.validationSampleCount)}{' '}
                  held out
                </dd>
              </div>
            </dl>
          </OptionalDisclosure>
        </section>
        </OptionalDisclosure>
      ) : null}
    </div>
  );
}
