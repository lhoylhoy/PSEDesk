import type { ScreenerStockRow } from '../types/signals.ts';

export type ScreenerPresetId =
  | 'all_liquid'
  | 'quality_value'
  | 'insider_buying'
  | 'foreign_accum'
  | 'high_yield'
  | 'momentum_leaders';

export type ScreenerSortKey =
  | 'latestRank'
  | 'ticker'
  | 'sector'
  | 'closePrice'
  | 'peRatio'
  | 'pbRatio'
  | 'roePct'
  | 'trailingDividendYieldPct'
  | 'relativeStrength63d'
  | 'insiderNetValue30dPhp'
  | 'foreignNet5dPhp'
  | 'avgTurnover20dPhp'
  | 'researchNoteCount';

export interface ScreenerFilterState {
  preset: ScreenerPresetId;
  sector: string;
  search: string;
  liquidOnly: boolean;
  hideTraps: boolean;
  notesOnly: boolean;
  sortKey: ScreenerSortKey;
  sortDir: 'asc' | 'desc';
}

export interface ScreenerPresetMeta {
  id: ScreenerPresetId;
  label: string;
  friendlyLabel: string;
  hint: string;
}

export const SCREENER_PRESETS: ScreenerPresetMeta[] = [
  {
    id: 'all_liquid',
    label: 'Liquid Universe',
    friendlyLabel: 'Active Stocks',
    hint: 'All stocks clearing the PHP 5M 20D turnover floor.',
  },
  {
    id: 'quality_value',
    label: 'Quality at Discount',
    friendlyLabel: 'Quality Value',
    hint: 'Trading at a discount or in-line vs sector P/E or P/B with ROE >= 12% and positive YoY profit growth.',
  },
  {
    id: 'insider_buying',
    label: 'Insider Buying',
    friendlyLabel: 'Insiders Buying',
    hint: 'Director or officer Form 13-1 net buying signal over the last 30/90 days.',
  },
  {
    id: 'foreign_accum',
    label: 'Foreign Accumulation',
    friendlyLabel: 'Foreign Buying',
    hint: 'Consecutive DQR net foreign inflow days (>= 2d) and positive 5D cumulative flow.',
  },
  {
    id: 'high_yield',
    label: 'Dividend Yield >= 4%',
    friendlyLabel: 'Dividend Payers',
    hint: 'Trailing 12-month dividend yield >= 4.0% on liquid names.',
  },
  {
    id: 'momentum_leaders',
    label: 'Stage 2 Leaders',
    friendlyLabel: 'Uptrend Leaders',
    hint: 'Weinstein Stage 2 stocks with positive 63D relative strength vs PSEi and rising sector leadership.',
  },
];

export const DEFAULT_SCREENER_FILTER: ScreenerFilterState = {
  preset: 'all_liquid',
  sector: 'ALL',
  search: '',
  liquidOnly: true,
  hideTraps: false,
  notesOnly: false,
  sortKey: 'latestRank',
  sortDir: 'asc',
};

export function matchesScreenerPreset(row: ScreenerStockRow, preset: ScreenerPresetId): boolean {
  switch (preset) {
    case 'all_liquid':
      return true;
    case 'quality_value':
      return (
        (row.relativeValuationTag === 'DISCOUNT' || row.relativeValuationTag === 'INLINE') &&
        row.roePct != null &&
        row.roePct >= 12 &&
        (row.netIncomeGrowthYoYPct == null || row.netIncomeGrowthYoYPct >= 0)
      );
    case 'insider_buying':
      return row.insiderSignal === 'NET_BUYING' || (row.insiderNetValue30dPhp ?? 0) > 0;
    case 'foreign_accum':
      return (row.foreignConsecutiveDays ?? 0) >= 2 && (row.foreignNet5dPhp ?? 0) > 0;
    case 'high_yield':
      return row.trailingDividendYieldPct != null && row.trailingDividendYieldPct >= 4.0;
    case 'momentum_leaders':
      return (
        (row.weinsteinStage?.includes('STAGE_2') ?? false) &&
        row.relativeStrength63d != null &&
        row.relativeStrength63d > 0
      );
  }
}

function getNumericSortValue(row: ScreenerStockRow, key: ScreenerSortKey): number | null {
  switch (key) {
    case 'latestRank':
      return row.latestRank;
    case 'closePrice':
      return row.closePrice;
    case 'peRatio':
      return row.peRatio;
    case 'pbRatio':
      return row.pbRatio;
    case 'roePct':
      return row.roePct;
    case 'trailingDividendYieldPct':
      return row.trailingDividendYieldPct;
    case 'relativeStrength63d':
      return row.relativeStrength63d;
    case 'insiderNetValue30dPhp':
      return row.insiderNetValue30dPhp;
    case 'foreignNet5dPhp':
      return row.foreignNet5dPhp;
    case 'avgTurnover20dPhp':
      return row.avgTurnover20dPhp;
    case 'researchNoteCount':
      return row.researchNoteCount;
    default:
      return null;
  }
}

export function filterAndSortScreenerRows(
  rows: ScreenerStockRow[],
  state: ScreenerFilterState,
): ScreenerStockRow[] {
  const needle = state.search.trim().toLowerCase();

  const filtered = rows.filter((row) => {
    if (state.liquidOnly && !row.passesLiquidityFloor) {
      return false;
    }

    if (state.hideTraps && row.trapFlags.length > 0) {
      return false;
    }

    if (state.notesOnly && row.researchNoteCount <= 0) {
      return false;
    }

    if (state.sector !== 'ALL' && row.sector.toLowerCase() !== state.sector.toLowerCase()) {
      return false;
    }

    if (needle.length > 0) {
      const hay = `${row.ticker} ${row.companyName} ${row.sector}`.toLowerCase();
      if (!hay.includes(needle)) {
        return false;
      }
    }

    return matchesScreenerPreset(row, state.preset);
  });

  const dir = state.sortDir === 'asc' ? 1 : -1;

  return [...filtered].sort((left, right) => {
    if (state.sortKey === 'ticker') {
      return left.ticker.localeCompare(right.ticker) * dir;
    }

    if (state.sortKey === 'sector') {
      const cmp = left.sector.localeCompare(right.sector) * dir;
      return cmp !== 0 ? cmp : left.ticker.localeCompare(right.ticker);
    }

    const leftVal = getNumericSortValue(left, state.sortKey);
    const rightVal = getNumericSortValue(right, state.sortKey);

    // Nulls always sink to the bottom regardless of sort direction.
    if (leftVal === null && rightVal === null) {
      return left.ticker.localeCompare(right.ticker);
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

    return left.ticker.localeCompare(right.ticker);
  });
}

export function formatRelativeDeltaPct(delta: number | null | undefined): string {
  if (delta == null || !Number.isFinite(delta)) {
    return '';
  }

  const rounded = Math.round(delta);
  const sign = rounded > 0 ? '+' : '';
  return `${sign}${rounded}% vs med`;
}
