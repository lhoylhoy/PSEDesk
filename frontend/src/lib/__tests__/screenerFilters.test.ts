#!/usr/bin/env node
import assert from 'node:assert/strict';
import test from 'node:test';
import type { ScreenerStockRow } from '../../types/signals.ts';
import {
  DEFAULT_SCREENER_FILTER,
  filterAndSortScreenerRows,
  formatRelativeDeltaPct,
  matchesScreenerPreset,
} from '../screenerFilters.ts';

function buildRow(overrides: Partial<ScreenerStockRow>): ScreenerStockRow {
  return {
    ticker: 'ICT',
    companyName: 'International Container Terminal Services, Inc.',
    sector: 'Industrial',
    sectorQuadrant: 'LEADING',
    closePrice: 430,
    changePct: 1.5,
    avgTurnover20dPhp: 250_000_000,
    passesLiquidityFloor: true,
    latestRank: 1,
    peRatio: 22.0,
    pbRatio: 9.0,
    peVsSectorMedianPct: 45.0,
    pbVsSectorMedianPct: 120.0,
    relativeValuationTag: 'PREMIUM',
    roePct: 48.0,
    netMarginPct: 30.0,
    revenueGrowthYoYPct: 15.0,
    netIncomeGrowthYoYPct: 20.0,
    liabilitiesToEquity: 2.1,
    marketCapPhp: 850_000_000_000,
    freeFloatPct: 50.0,
    trailingDividendYieldPct: 2.1,
    reportingCurrency: 'USD',
    relativeStrength63d: 8.5,
    weinsteinStage: 'STAGE_2_ADVANCE',
    rsi14: 60.0,
    volatilityContractionRatio: 0.72,
    chaikinMoneyFlow20d: 0.14,
    upDownVolumeRatio20d: 1.4,
    beta252d: 1.1,
    maxDrawdown252dPct: -14.0,
    insiderNetValue30dPhp: null,
    insiderNetValue90dPhp: null,
    insiderSignal: 'NONE',
    foreignNet5dPhp: 80_000_000,
    foreignNet20dPhp: 220_000_000,
    foreignConsecutiveDays: 4,
    researchNoteCount: 0,
    latestNoteConviction: null,
    trapFlags: [],
    ...overrides,
  };
}

test('matchesScreenerPreset filters quality value, insider buying, foreign accum, high yield, and stage 2 leaders', () => {
  const bdo = buildRow({
    ticker: 'BDO',
    sector: 'Financials',
    relativeValuationTag: 'DISCOUNT',
    roePct: 14.5,
    netIncomeGrowthYoYPct: 11.0,
    insiderSignal: 'NET_BUYING',
    insiderNetValue30dPhp: 12_500_000,
    trailingDividendYieldPct: 2.8,
    foreignConsecutiveDays: 1,
    weinsteinStage: 'STAGE_1_BASING',
    relativeStrength63d: -1.5,
  });

  const dmc = buildRow({
    ticker: 'DMC',
    relativeValuationTag: 'DISCOUNT',
    roePct: 18.0,
    netIncomeGrowthYoYPct: 5.0,
    trailingDividendYieldPct: 8.4,
    foreignConsecutiveDays: 3,
    foreignNet5dPhp: 15_000_000,
    weinsteinStage: 'STAGE_2_ADVANCE',
    relativeStrength63d: 4.2,
  });

  assert.equal(matchesScreenerPreset(bdo, 'quality_value'), true);
  assert.equal(matchesScreenerPreset(bdo, 'insider_buying'), true);
  assert.equal(matchesScreenerPreset(bdo, 'foreign_accum'), false);
  assert.equal(matchesScreenerPreset(dmc, 'high_yield'), true);
  assert.equal(matchesScreenerPreset(dmc, 'momentum_leaders'), true);
  assert.equal(matchesScreenerPreset(dmc, 'insider_buying'), false);
});

test('filterAndSortScreenerRows keeps nulls last regardless of sort order and honors search and notes toggles', () => {
  const rows = [
    buildRow({ ticker: 'BDO', latestRank: 2, peRatio: 7.4, researchNoteCount: 1, latestNoteConviction: 'BULLISH' }),
    buildRow({ ticker: 'ICT', latestRank: 1, peRatio: 22.4, researchNoteCount: 0 }),
    buildRow({ ticker: 'JFC', latestRank: null, peRatio: null, researchNoteCount: 2, latestNoteConviction: 'NEUTRAL' }),
  ];

  const byPeAsc = filterAndSortScreenerRows(rows, {
    ...DEFAULT_SCREENER_FILTER,
    sortKey: 'peRatio',
    sortDir: 'asc',
  });
  assert.deepEqual(
    byPeAsc.map((r) => r.ticker),
    ['BDO', 'ICT', 'JFC'],
  );

  const byPeDesc = filterAndSortScreenerRows(rows, {
    ...DEFAULT_SCREENER_FILTER,
    sortKey: 'peRatio',
    sortDir: 'desc',
  });
  assert.deepEqual(
    byPeDesc.map((r) => r.ticker),
    ['ICT', 'BDO', 'JFC'],
  );

  const notesOnly = filterAndSortScreenerRows(rows, {
    ...DEFAULT_SCREENER_FILTER,
    notesOnly: true,
    search: 'bdo',
  });
  assert.deepEqual(
    notesOnly.map((r) => r.ticker),
    ['BDO'],
  );
});

test('formatRelativeDeltaPct renders signed comparison labels cleanly', () => {
  assert.equal(formatRelativeDeltaPct(-18.4), '-18% vs med');
  assert.equal(formatRelativeDeltaPct(22.6), '+23% vs med');
  assert.equal(formatRelativeDeltaPct(null), '');
});
