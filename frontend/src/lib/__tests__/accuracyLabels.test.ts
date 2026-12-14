#!/usr/bin/env node
// The readiness report's copy is load-bearing: it is the difference between "not proven yet" and
// "failing", and between "not measured" and "passed". These cases pin the wording rules and the
// fallbacks, so an unknown server value can never be silently relabelled as a pass. Run `npm test`.
import assert from 'node:assert/strict';
import test from 'node:test';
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
} from '../accuracyLabels.ts';
import type { PromptEvalHistoryItem } from '../../types/signals.ts';

function historyItem(overrides: Partial<PromptEvalHistoryItem> = {}): PromptEvalHistoryItem {
  return {
    id: 1,
    evaluatedAtUtc: '2026-11-24T08:00:00Z',
    horizon: 'WEEK',
    engine: 'Ollama Cloud',
    model: 'test-model',
    lookbackDays: 900,
    sessionsRequested: 5,
    sessionsEvaluated: 5,
    llmSummary: {
      totalPicks: 15,
      filledPicks: 12,
      unfilledPicks: 3,
      fillRate: 80,
      winRate: 50,
      meanRealizedNetR: 0.4,
      profitFactor: 1.5,
      brierScore: 0.22,
      top3Resolved: 12,
      top3WinRate: 0.66,
      top3MeanRealizedNetR: 0.6,
    },
    quantBaselineSummary: {
      totalPicks: 15,
      filledPicks: 12,
      unfilledPicks: 3,
      fillRate: 80,
      winRate: 40,
      meanRealizedNetR: 0.1,
      profitFactor: 1.2,
      brierScore: 0.25,
      top3Resolved: 12,
      top3WinRate: 0.45,
      top3MeanRealizedNetR: 0.2,
    },
    meanSpearmanRho: 0.35,
    deltaWinRatePct: 10,
    deltaMeanRealizedNetR: 0.2,
    deltaBrierScore: -0.03,
    totalPromptTokens: 500,
    totalCompletionTokens: 250,
    totalLatencyMs: 1200,
    sessions: [],
    vetoSummary: null,
    vetoDiagnostics: null,
    ...overrides,
  };
}

test('every readiness gate has a plain name and an explanation in both modes', () => {
  const gates = [
    'SAMPLE_SIZE',
    'POSITIVE_EXPECTANCY',
    'CALIBRATION_HONEST',
    'LLM_BEATS_QUANT',
    'HOLDOUT_EDGE',
  ];

  for (const gate of gates) {
    assert.notEqual(describeGate(gate), gate);
    assert.notEqual(explainGate(gate), gate);
    assert.ok(explainGate(gate).length > 40);
  }

  // An unknown gate is a server contract change, not a licence to invent copy.
  assert.equal(describeGate('NEW_GATE'), 'NEW_GATE');
  assert.equal(explainGate('NEW_GATE'), 'NEW_GATE');
});

test('a PENDING gate never reads as a pass', () => {
  assert.equal(describeGateStatus('PASS'), 'Passed');
  assert.equal(describeGateStatus('FAIL'), 'Failed');
  assert.equal(describeGateStatus('PENDING'), 'Not measured yet');
  assert.notEqual(describeGateStatus('PENDING'), describeGateStatus('PASS'));
  assert.match(describeGateStatus('PENDING'), /not measured/i);

  assert.equal(gateStatusTone('PASS'), 'text-mint-400');
  assert.equal(gateStatusTone('FAIL'), 'text-rose-400');
  // Muted, not amber: nothing has gone wrong, nothing has been proven either.
  assert.equal(gateStatusTone('PENDING'), 'text-fg-subtle');
  assert.equal(gateStatusTone('WHATEVER'), 'text-fg-subtle');
});

test('the verdict distinguishes unproven from failing', () => {
  assert.equal(describeVerdict('PROVEN'), 'Proven');
  assert.equal(describeVerdict('UNPROVEN'), 'Not proven yet');
  assert.equal(describeVerdict('FAILING'), 'Failing');

  assert.match(explainVerdict('UNPROVEN'), /still collecting/i);
  assert.match(explainVerdict('FAILING'), /failed on evidence/i);
  assert.match(explainVerdict('PROVEN'), /Every readiness gate passed/i);
  assert.notEqual(explainVerdict('UNPROVEN'), explainVerdict('FAILING'));
});

test('a market call reads the way the dashboard printed it', () => {
  assert.equal(describeMarketCall('RIDE_THE_WAVE'), 'Ride the wave');
  assert.equal(describeMarketCall('BE_SELECTIVE'), 'Be selective');
  assert.equal(describeMarketCall('STAY_IN_CASH'), 'Stay in cash');
  assert.equal(describeMarketCall('SOMETHING_ELSE'), 'SOMETHING_ELSE');
});

test('an ungraded market call never reads as a score of zero', () => {
  assert.equal(describeMarketMeasurement('MEASURED'), 'graded');
  assert.equal(describeMarketMeasurement('UNMEASURABLE'), 'not measurable yet');
  assert.notEqual(describeMarketMeasurement('UNMEASURABLE'), describeMarketMeasurement('MEASURED'));
  assert.match(describeMarketMeasurement('UNMEASURABLE'), /not measurable/i);

  // The reason names the missing measurement (the benchmark return), not a wrong call.
  const unmeasured = explainMarketMeasurement('UNMEASURABLE', 0, 14);
  assert.match(unmeasured, /unmeasured rather than wrong/i);
  assert.match(unmeasured, /0 of 14/);

  const measured = explainMarketMeasurement('MEASURED', 14, 14);
  assert.match(measured, /session returns/i);
  assert.doesNotMatch(measured, /unmeasured/i);
});

test('the benchmark sentence agrees with the gate conditions', () => {
  // Delta R >= 0 and top-three hit rate >= the screen's: the model earned its cost.
  assert.match(describeBenchmarkOutcome(historyItem()), /matched or beat/i);

  // One better R but a worse hit rate is not a win: the gate needs both.
  assert.match(
    describeBenchmarkOutcome(
      historyItem({ llmSummary: { ...historyItem().llmSummary, top3WinRate: 0.40 } }),
    ),
    /plain screen matched or beat the AI/i,
  );

  // Negative delta R with a better hit rate is also not a win.
  assert.match(
    describeBenchmarkOutcome(historyItem({ deltaMeanRealizedNetR: -0.1 })),
    /plain screen matched or beat the AI/i,
  );

  // A run that graded nothing proves nothing, in either direction.
  assert.match(
    describeBenchmarkOutcome(historyItem({ sessionsEvaluated: 0 })),
    /proves nothing/i,
  );
});

test('the veto sentence never turns an unmeasured refusal into a pass or a failure', () => {
  // A run stored before the veto arm existed has no sentence at all — the panel omits the line.
  assert.equal(describeVetoOutcome(historyItem()), null);

  // Refusing nothing is the plain screen again, not a silent win.
  assert.match(
    describeVetoOutcome(
      historyItem({
        vetoSummary: historyItem().quantBaselineSummary,
        vetoDiagnostics: {
          vetoedCount: 0,
          vetoedResolvedCount: 0,
          vetoedWinRate: null,
          vetoedMeanRealizedNetR: null,
          vetoPrecisionPct: null,
        },
      }),
    ) ?? '',
    /refused nothing/i,
  );

  // Refusals that have not resolved are unmeasured, never "100% correct".
  const pending = describeVetoOutcome(
    historyItem({
      vetoSummary: historyItem().quantBaselineSummary,
      vetoDiagnostics: {
        vetoedCount: 3,
        vetoedResolvedCount: 0,
        vetoedWinRate: null,
        vetoedMeanRealizedNetR: null,
        vetoPrecisionPct: null,
      },
    }),
  );
  assert.match(pending ?? '', /not measured/i);
  assert.doesNotMatch(pending ?? '', /correct|earned/i);

  // A majority of resolved refusals losing money reads as the veto earning its place…
  assert.match(
    describeVetoOutcome(
      historyItem({
        vetoSummary: historyItem().quantBaselineSummary,
        vetoDiagnostics: {
          vetoedCount: 4,
          vetoedResolvedCount: 4,
          vetoedWinRate: 0.25,
          vetoedMeanRealizedNetR: -0.8,
          vetoPrecisionPct: 75,
        },
      }),
    ) ?? '',
    /earned its place/i,
  );

  // …and a minority reads as a cost, so the wording cannot only flatter the model.
  assert.match(
    describeVetoOutcome(
      historyItem({
        vetoSummary: historyItem().quantBaselineSummary,
        vetoDiagnostics: {
          vetoedCount: 4,
          vetoedResolvedCount: 4,
          vetoedWinRate: 0.75,
          vetoedMeanRealizedNetR: 0.6,
          vetoPrecisionPct: 25,
        },
      }),
    ) ?? '',
    /cost more than it saved/i,
  );
});
