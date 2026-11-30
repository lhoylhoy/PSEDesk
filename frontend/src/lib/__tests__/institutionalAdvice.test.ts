import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import {
  describeForeignStreak,
  describeInsiderSignal,
  describeMacroEventCountdown,
  describeValuationSummary,
} from '../plainAdvice.ts';

describe('institutional plain-advice helpers', () => {
  it('formats valuation summary with period and USD conversion note', () => {
    const text = describeValuationSummary({
      asOfDate: '2026-11-27',
      marketCapPhp: 159_000_000_000,
      outstandingShares: 1_120_000_000,
      freeFloatPct: 45.65,
      foreignOwnershipLimitPct: 100,
      reportingCurrency: 'USD',
      annualPeriodEnd: '2025-12-31',
      quarterlyPeriodEnd: '2026-09-30',
      ttmEpsPhp: 28.5,
      bookValuePerSharePhp: 120,
      peRatio: 15.4,
      pbRatio: 3.65,
      roePct: 22.3,
      netMarginPct: 18.1,
      liabilitiesToEquity: 1.1,
      revenueGrowthYoYPct: 12.4,
      netIncomeGrowthYoYPct: 14.8,
    });

    assert.match(text, /P\/E 15\.4×/);
    assert.match(text, /P\/B 3\.65×/);
    assert.match(text, /ROE 22\.3%/);
    assert.match(text, /Earnings YoY \+14\.8%/);
    assert.match(text, /\(USD converted\)/);
  });

  it('describes insider buying, selling and empty state', () => {
    assert.equal(describeInsiderSignal(null).label, 'No Form 13-1 trades');

    const buy = describeInsiderSignal({
      netBuyPhp30d: 7_100_000,
      netBuyPhp90d: 7_100_000,
      buyCount30d: 1,
      sellCount30d: 0,
      distinctBuyers30d: 1,
      distinctSellers30d: 0,
      signal: 'NET_BUYING',
      recentTransactions: [],
    });
    assert.equal(buy.label, 'Net insider buying');
    assert.equal(buy.tone, 'text-mint-400');

    const sell = describeInsiderSignal({
      netBuyPhp30d: -4_500_000,
      netBuyPhp90d: -4_500_000,
      buyCount30d: 0,
      sellCount30d: 2,
      distinctBuyers30d: 0,
      distinctSellers30d: 1,
      signal: 'NET_SELLING',
      recentTransactions: [],
    });
    assert.equal(sell.label, 'Net insider selling');
    assert.equal(sell.tone, 'text-rose-400');
  });

  it('describes multi-day foreign flow streak and missing DQR', () => {
    assert.match(describeForeignStreak(null), /No official PSE DQR/);

    const buying = describeForeignStreak({
      todayPhp: 25_000_000,
      cumulative5dPhp: 120_000_000,
      cumulative20dPhp: 310_000_000,
      consecutiveDays: 4,
      sessionsReported20d: 18,
      flowPctOfTurnover20d: 6.42,
    });
    assert.match(buying, /4-day net buy streak/);
    assert.match(buying, /\+6\.42% of 20D turnover/);
  });

  it('formats macro event countdown for today, tomorrow and upcoming days', () => {
    assert.match(
      describeMacroEventCountdown({
        id: 1,
        eventDate: '2026-12-04',
        category: 'PH_CPI',
        title: 'PSA Philippine CPI',
        impact: 'HIGH',
        daysUntil: 0,
        notes: '',
        source: 'builtin',
      }),
      /today/,
    );
    assert.match(
      describeMacroEventCountdown({
        id: 2,
        eventDate: '2026-12-05',
        category: 'BSP_RATE',
        title: 'BSP Meeting',
        impact: 'HIGH',
        daysUntil: 1,
        notes: '',
        source: 'builtin',
      }),
      /tomorrow/,
    );
    assert.match(
      describeMacroEventCountdown({
        id: 3,
        eventDate: '2026-12-10',
        category: 'FED_FOMC',
        title: 'FOMC Rate Decision',
        impact: 'HIGH',
        daysUntil: 4,
        notes: '',
        source: 'builtin',
      }),
      /in 4d/,
    );
  });
});
