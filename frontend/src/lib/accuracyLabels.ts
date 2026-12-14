import type { PromptEvalHistoryItem } from '../types/signals';

/**
 * Plain-language copy for the readiness report.
 *
 * The report is the one screen whose whole job is to say "not proven yet" without sounding like a
 * failure and "failing" without sounding like a rounding error. These helpers keep that wording in
 * one tested place instead of scattering it through JSX, and they are deliberately total: an
 * unknown gate, status or verdict falls back to the server's own string rather than inventing copy.
 */

/** Simple-mode name for each readiness gate. */
export function describeGate(gate: string): string {
  switch (gate) {
    case 'SAMPLE_SIZE':
      return 'Enough trades to judge';
    case 'POSITIVE_EXPECTANCY':
      return 'Makes money after fees';
    case 'CALIBRATION_HONEST':
      return 'The odds mean what they say';
    case 'LLM_BEATS_QUANT':
      return 'The AI beats the plain screen';
    case 'HOLDOUT_EDGE':
      return 'The learned model earns its place';
    default:
      return gate;
  }
}

/** One sentence on what the gate is testing, for a tooltip or a sub-line. */
export function explainGate(gate: string): string {
  switch (gate) {
    case 'SAMPLE_SIZE':
      return 'At least 30 endorsed picks — TRADE or SMALL_SIZE — must be graded before a win rate is evidence rather than noise. The same name republished in several books or sessions is a correlated row, not an independent bet.';
    case 'POSITIVE_EXPECTANCY':
      return 'The average endorsed pick must make money after the round-trip fees. A high hit rate with negative expectancy still loses.';
    case 'CALIBRATION_HONEST':
      return 'The published probability must be honest on the picks the desk asked you to take: profit Brier at or below 0.25 and calibration error at or below 10 points, both measured on the endorsed set.';
    case 'LLM_BEATS_QUANT':
      return 'The model must match or beat the deterministic Quant screen on top-three win rate and mean realized R, measured on a stored benchmark or the live ledger.';
    case 'HOLDOUT_EDGE':
      return 'A model fitted on five years of the desk’s own history must beat the neutral prior on a held-out slice before its weights are allowed to price a pick.';
    default:
      return gate;
  }
}

/** PASS / FAIL / PENDING as a reader-facing phrase. */
export function describeGateStatus(status: string): string {
  switch (status) {
    case 'PASS':
      return 'Passed';
    case 'FAIL':
      return 'Failed';
    case 'PENDING':
      return 'Not measured yet';
    default:
      return status;
  }
}

/**
 * Tone classes for a gate badge. PENDING is intentionally muted: it is neither good news nor bad
 * news, and painting it amber would read as a warning the evidence does not support yet.
 */
export function gateStatusTone(status: string): string {
  switch (status) {
    case 'PASS':
      return 'text-mint-400';
    case 'FAIL':
      return 'text-rose-400';
    default:
      return 'text-fg-subtle';
  }
}

/** The report's headline verdict in plain words. */
export function describeVerdict(verdict: string): string {
  switch (verdict) {
    case 'PROVEN':
      return 'Proven';
    case 'FAILING':
      return 'Failing';
    case 'UNPROVEN':
      return 'Not proven yet';
    default:
      return verdict;
  }
}

/** Why the verdict is what it is, in one sentence, without softening a real failure. */
export function explainVerdict(verdict: string): string {
  switch (verdict) {
    case 'PROVEN':
      return 'Every readiness gate passed on real evidence: the sample is large enough, the book pays after fees, the odds are calibrated, the model beat the screen and the holdout model was promoted.';
    case 'FAILING':
      return 'At least one gate failed on evidence the desk already has. That is a real finding, not a small sample: the book, the odds or the model has to change.';
    case 'UNPROVEN':
      return 'Nothing has failed yet, but not every gate has the evidence it needs. The desk is still collecting the trades that would prove or break the claim.';
    default:
      return verdict;
  }
}

/** `RIDE_THE_WAVE`, `BE_SELECTIVE`, `STAY_IN_CASH` as the reader saw them on the dashboard. */
export function describeMarketCall(call: string): string {
  switch (call) {
    case 'RIDE_THE_WAVE':
      return 'Ride the wave';
    case 'BE_SELECTIVE':
      return 'Be selective';
    case 'STAY_IN_CASH':
      return 'Stay in cash';
    default:
      return call;
  }
}

/**
 * Whether the market call could be graded at all. A score of 0% means two opposite things — "we were
 * wrong every time" and "nothing has been measured" — so this label is what tells them apart.
 */
export function describeMarketMeasurement(status: string): string {
  switch (status) {
    case 'MEASURED':
      return 'graded';
    case 'UNMEASURABLE':
      return 'not measurable yet';
    default:
      return status;
  }
}

/** Why the market-direction score is what it is, in the reader's own words. */
export function explainMarketMeasurement(
  status: string,
  sessionsWithBenchmarkReturn: number,
  totalSnapshots: number,
): string {
  if (status === 'MEASURED') {
    return `Graded on the benchmark’s own session returns, compounded across the window. ${sessionsWithBenchmarkReturn} of ${totalSnapshots} stored session(s) carry one.`;
  }

  return `No stored session carries a benchmark return to grade against yet, so the calls are unmeasured rather than wrong. ${sessionsWithBenchmarkReturn} of ${totalSnapshots} stored session(s) report one.`;
}

/**
 * Whether the model beat the deterministic screen on one stored benchmark. The gate uses the same
 * two conditions, so the sentence next to a run can never disagree with the badge above it.
 */
export function describeBenchmarkOutcome(item: PromptEvalHistoryItem): string {
  if (item.sessionsEvaluated === 0) {
    return 'No session could be graded, so this run proves nothing either way.';
  }

  const beatScreen =
    item.deltaMeanRealizedNetR >= 0 &&
    item.llmSummary.top3WinRate >= item.quantBaselineSummary.top3WinRate;

  return beatScreen
    ? 'The AI matched or beat the plain screen on realized R and top-three hit rate.'
    : 'The plain screen matched or beat the AI here; the model’s ranking is not yet earning its cost.';
}

/**
 * One sentence on whether the model's refusals were right, for the veto card.
 *
 * The veto arm keeps the screen's own order and only removes the names the model refused, so its
 * value is the losses it avoided minus the winners it threw away. A run that struck off nothing is
 * simply the plain screen again, and a refusal that has not resolved is unmeasured rather than
 * wrong — returning null for a pre-veto run lets the panel omit the line instead of inventing one.
 */
export function describeVetoOutcome(item: PromptEvalHistoryItem): string | null {
  const diagnostics = item.vetoDiagnostics;
  if (diagnostics === null) {
    return null;
  }

  if (diagnostics.vetoedCount === 0) {
    return 'The model refused nothing the screen wanted, so the veto test is the plain screen again.';
  }

  if (diagnostics.vetoPrecisionPct === null) {
    return `The model struck off ${diagnostics.vetoedCount} name(s); none has resolved yet, so whether the refusals were right is not measured.`;
  }

  const precision = Math.round(diagnostics.vetoPrecisionPct);

  return precision >= 50
    ? `The model struck off ${diagnostics.vetoedCount} name(s) the screen wanted; ${precision}% of the graded refusals went on to lose money, so the veto earned its place on this run.`
    : `The model struck off ${diagnostics.vetoedCount} name(s) the screen wanted; only ${precision}% of the graded refusals lost money, so the veto cost more than it saved on this run.`;
}
