import type { EdgeVerdict, SignalItem } from '../types/signals.ts';

export type VerdictFilter = 'ALL' | EdgeVerdict;

export type SignalSortKey =
  | 'rank'
  | 'conviction'
  | 'winProbability'
  | 'expectedValueR'
  | 'netRiskRewardRatio'
  | 'turnover'
  | 'rsi';

export interface SignalTableState {
  verdict: VerdictFilter;
  sortKey: SignalSortKey;
  sortDir: 'asc' | 'desc';
}

export const DEFAULT_SIGNAL_TABLE_STATE: SignalTableState = {
  verdict: 'ALL',
  sortKey: 'rank',
  sortDir: 'asc',
};

/** Server rank sorts ascending (1 first); numeric edge/liquidity dials sort descending by default. */
export function defaultDirectionForSignalSort(key: SignalSortKey): 'asc' | 'desc' {
  return key === 'rank' ? 'asc' : 'desc';
}

function getSignalSortValue(item: SignalItem, key: SignalSortKey): number | null {
  switch (key) {
    case 'rank':
      return Number.isFinite(item.rank) ? item.rank : null;
    case 'conviction':
      return Number.isFinite(item.convictionScore) ? item.convictionScore : null;
    case 'winProbability':
      return Number.isFinite(item.winProbability) ? item.winProbability : null;
    case 'expectedValueR':
      return Number.isFinite(item.expectedValueR) ? item.expectedValueR : null;
    case 'netRiskRewardRatio':
      return Number.isFinite(item.netRiskRewardRatio) ? item.netRiskRewardRatio : null;
    case 'turnover': {
      const value = item.metrics?.avgTurnover20dPhp;
      return typeof value === 'number' && Number.isFinite(value) ? value : null;
    }
    case 'rsi': {
      const value = item.metrics?.rsi14;
      return typeof value === 'number' && Number.isFinite(value) ? value : null;
    }
  }
}

/**
 * Pure filter + sort over the server-ranked signal list. Null metrics always sink to the bottom,
 * and ties preserve the server's deterministic rank order.
 */
export function filterAndSortSignals(items: SignalItem[], state: SignalTableState): SignalItem[] {
  const filtered =
    state.verdict === 'ALL'
      ? items
      : items.filter((item) => item.edgeVerdict === state.verdict);

  const dir = state.sortDir === 'asc' ? 1 : -1;

  return [...filtered].sort((left, right) => {
    const leftVal = getSignalSortValue(left, state.sortKey);
    const rightVal = getSignalSortValue(right, state.sortKey);

    if (leftVal === null && rightVal === null) {
      return left.rank - right.rank;
    }
    if (leftVal === null) {
      return 1;
    }
    if (rightVal === null) {
      return -1;
    }

    if (leftVal !== rightVal) {
      return (leftVal - rightVal) * dir;
    }

    return left.rank - right.rank;
  });
}
