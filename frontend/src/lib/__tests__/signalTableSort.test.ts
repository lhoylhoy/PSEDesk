#!/usr/bin/env node
import assert from 'node:assert/strict';
import test from 'node:test';
import type { SignalItem } from '../../types/signals.ts';
import {
  DEFAULT_SIGNAL_TABLE_STATE,
  defaultDirectionForSignalSort,
  filterAndSortSignals,
} from '../signalTableSort.ts';

function signalFixture(overrides: Partial<SignalItem> & { ticker: string; rank: number }): SignalItem {
  return {
    id: overrides.rank,
    companyName: `${overrides.ticker} Corp.`,
    sector: 'Services',
    edgeVerdict: 'TRADE',
    convictionScore: 70,
    entryPrice: 10,
    stopLoss: 9,
    targetPrice: 12,
    riskRewardRatio: 2,
    netRiskRewardRatio: 1.8,
    boardLotSize: 100,
    boardLotShares: 1000,
    winProbability: 0.55,
    breakEvenWinRate: 0.38,
    expectedValueR: 0.45,
    quarterKellyFraction: 0.02,
    driftStatus: 'NEW',
    previousRank: null,
    thesis: 'Clear thesis.',
    bearCase: 'Close below stop.',
    outcomeStatus: 'OPEN',
    outcomeDate: null,
    outcomeExitPrice: null,
    realizedNetR: null,
    barsHeld: null,
    disclosures: [],
    citations: [],
    ...overrides,
  };
}

const FIXTURE_LIST: SignalItem[] = [
  signalFixture({
    ticker: 'AAA',
    rank: 1,
    edgeVerdict: 'TRADE',
    convictionScore: 82,
    winProbability: 0.52,
    expectedValueR: 0.4,
    netRiskRewardRatio: 2.1,
    metrics: {
      closePrice: 10,
      changePct: 1,
      rsi14: 58,
      atr14: 0.3,
      ema20: 9.8,
      sma50: 9.5,
      sma150: 9.2,
      sma200: 9,
      week52High: 11,
      supportLevel: 9.2,
      resistanceLevel: 11,
      volumeRatioVs20d: 1.2,
      avgTurnover20dPhp: 25_000_000,
      netForeignTodayPhp: null,
      relativeStrength63d: 5,
      atrPct: 3,
      trailingDividendPerShare: 0,
      trailingDividendYieldPct: 0,
      lastExDividendDate: null,
      quantPreScore: 65,
    },
  }),
  signalFixture({
    ticker: 'BBB',
    rank: 2,
    edgeVerdict: 'SMALL_SIZE',
    convictionScore: 91,
    winProbability: 0.64,
    expectedValueR: 0.72,
    netRiskRewardRatio: 1.6,
    metrics: {
      closePrice: 20,
      changePct: -0.5,
      rsi14: 44,
      atr14: 0.5,
      ema20: 19.8,
      sma50: 19,
      sma150: 18.5,
      sma200: 18,
      week52High: 22,
      supportLevel: 18.5,
      resistanceLevel: 21.5,
      volumeRatioVs20d: 1.1,
      avgTurnover20dPhp: 80_000_000,
      netForeignTodayPhp: null,
      relativeStrength63d: 8,
      atrPct: 2.5,
      trailingDividendPerShare: 0,
      trailingDividendYieldPct: 0,
      lastExDividendDate: null,
      quantPreScore: 70,
    },
  }),
  signalFixture({
    ticker: 'CCC',
    rank: 3,
    edgeVerdict: 'WATCH_ONLY',
    convictionScore: 60,
    winProbability: 0.31,
    expectedValueR: -0.15,
    netRiskRewardRatio: 1.1,
    metrics: null,
  }),
];

test('default filter keeps server rank order without mutating input', () => {
  const snapshot = [...FIXTURE_LIST].reverse();
  const copyBefore = snapshot.map((item) => item.ticker);
  const result = filterAndSortSignals(snapshot, DEFAULT_SIGNAL_TABLE_STATE);

  assert.deepEqual(
    result.map((item) => item.ticker),
    ['AAA', 'BBB', 'CCC'],
  );
  assert.deepEqual(
    snapshot.map((item) => item.ticker),
    copyBefore,
  );
});

test('verdict filter isolates TRADE, SMALL_SIZE, and WATCH_ONLY rows', () => {
  assert.deepEqual(
    filterAndSortSignals(FIXTURE_LIST, { ...DEFAULT_SIGNAL_TABLE_STATE, verdict: 'TRADE' }).map((i) => i.ticker),
    ['AAA'],
  );
  assert.deepEqual(
    filterAndSortSignals(FIXTURE_LIST, { ...DEFAULT_SIGNAL_TABLE_STATE, verdict: 'SMALL_SIZE' }).map((i) => i.ticker),
    ['BBB'],
  );
  assert.deepEqual(
    filterAndSortSignals(FIXTURE_LIST, { ...DEFAULT_SIGNAL_TABLE_STATE, verdict: 'WATCH_ONLY' }).map((i) => i.ticker),
    ['CCC'],
  );
});

test('numeric sort keys sort cleanly and keep null metrics last in either direction', () => {
  assert.equal(defaultDirectionForSignalSort('rank'), 'asc');
  assert.equal(defaultDirectionForSignalSort('expectedValueR'), 'desc');

  const byEvDesc = filterAndSortSignals(FIXTURE_LIST, {
    verdict: 'ALL',
    sortKey: 'expectedValueR',
    sortDir: 'desc',
  });
  assert.deepEqual(
    byEvDesc.map((i) => i.ticker),
    ['BBB', 'AAA', 'CCC'],
  );

  const byRsiAsc = filterAndSortSignals(FIXTURE_LIST, {
    verdict: 'ALL',
    sortKey: 'rsi',
    sortDir: 'asc',
  });
  assert.deepEqual(
    byRsiAsc.map((i) => i.ticker),
    ['BBB', 'AAA', 'CCC'],
  );

  const byTurnoverDesc = filterAndSortSignals(FIXTURE_LIST, {
    verdict: 'ALL',
    sortKey: 'turnover',
    sortDir: 'desc',
  });
  assert.deepEqual(
    byTurnoverDesc.map((i) => i.ticker),
    ['BBB', 'AAA', 'CCC'],
  );
});
