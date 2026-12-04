import { useCallback, useEffect, useMemo, useState } from 'react';
import { ApiError, researchApi } from '../../api/signalsApi';
import type { Horizon, ScreenerUniverseResponse, SectorMedianComps } from '../../types/signals';
import { cn } from '../../lib/cn';
import {
  formatCompactPeso,
  formatDate,
  formatDeltaPercent,
  formatPercent,
  formatPrice,
} from '../../lib/formatters';
import { horizonMeta } from '../../lib/horizons';
import { fetchQuery, getSnapshot, queryKeys, queryStaleTime } from '../../lib/queryCache';
import {
  DEFAULT_SCREENER_FILTER,
  SCREENER_PRESETS,
  filterAndSortScreenerRows,
  formatRelativeDeltaPct,
  type ScreenerFilterState,
  type ScreenerSortKey,
} from '../../lib/screenerFilters';
import type { ViewMode } from '../../lib/viewMode';
import { Button } from '../ui/Button';
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogStickyHeader,
  DialogTitle,
} from '../ui/Dialog';
import { Select } from '../ui/Select';

interface CompsScreenerDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  horizon: Horizon;
  viewMode?: ViewMode;
  onResearchTicker: (ticker: string) => void;
}

function fmtMultiple(value: number | null | undefined, digits = 1): string {
  return value != null && Number.isFinite(value) ? `${value.toFixed(digits)}×` : '—';
}

function valuationTagClass(tag: string): string {
  if (tag === 'DISCOUNT') {
    return 'text-mint-400';
  }
  if (tag === 'PREMIUM') {
    return 'text-amber-400';
  }
  return 'text-fg-subtle';
}

function quadrantBadgeClass(quadrant: string | null | undefined): string {
  switch (quadrant) {
    case 'LEADING':
      return 'border-mint-400/40 bg-mint-400/10 text-mint-400';
    case 'IMPROVING':
      return 'border-sky-400/40 bg-sky-400/10 text-sky-300';
    case 'WEAKENING':
      return 'border-amber-400/40 bg-amber-400/10 text-amber-400';
    case 'LAGGING':
      return 'border-rose-400/40 bg-rose-400/10 text-rose-400';
    default:
      return 'border-line/70 bg-ink-900/60 text-fg-subtle';
  }
}

function SortableHeader({
  label,
  sortKey,
  activeKey,
  sortDir,
  onSort,
  align = 'right',
}: {
  label: string;
  sortKey: ScreenerSortKey;
  activeKey: ScreenerSortKey;
  sortDir: 'asc' | 'desc';
  onSort: (key: ScreenerSortKey) => void;
  align?: 'left' | 'right';
}) {
  const active = activeKey === sortKey;
  return (
    <th
      className={cn(
        'whitespace-nowrap px-2.5 py-2 type-eyebrow text-fg-subtle',
        align === 'left' ? 'text-left' : 'text-right',
      )}
    >
      <button
        type="button"
        onClick={() => onSort(sortKey)}
        className={cn(
          'inline-flex items-center gap-1 transition hover:text-fg',
          active && 'text-mint-400',
        )}
      >
        <span>{label}</span>
        {active ? <span aria-hidden>{sortDir === 'asc' ? '▲' : '▼'}</span> : null}
      </button>
    </th>
  );
}

/**
 * Tier 2 interactive Valuation & Factor Comps Screener comparing PSE equities against
 * server-computed sector medians (P/E, P/B, ROE, Div Yield, RS63d) alongside Form 13-1
 * insiders, DQR foreign streaks, and Ticker Research Vault notes.
 */
export function CompsScreenerDialog({
  open,
  onOpenChange,
  horizon,
  viewMode = 'simple',
  onResearchTicker,
}: CompsScreenerDialogProps) {
  const simple = viewMode === 'simple';
  const [selectedDate, setSelectedDate] = useState<string | null>(null);
  const [universe, setUniverse] = useState<ScreenerUniverseResponse | null>(null);
  const [status, setStatus] = useState<'idle' | 'loading' | 'ready' | 'error'>('idle');
  const [error, setError] = useState<string | null>(null);
  const [filter, setFilter] = useState<ScreenerFilterState>(DEFAULT_SCREENER_FILTER);

  const load = useCallback(
    async (signal?: AbortSignal, force = false) => {
      const key = queryKeys.screener(selectedDate, horizon);
      const cached = getSnapshot<ScreenerUniverseResponse>(key);

      if (cached && !force) {
        setUniverse(cached);
        setStatus('ready');
      } else if (!cached) {
        setStatus('loading');
      }

      setError(null);

      try {
        const result = await fetchQuery({
          key,
          staleTimeMs: queryStaleTime.screener,
          force,
          signal,
          fetcher: (next) => researchApi.screener(horizon, selectedDate, next),
        });
        if (!signal?.aborted) {
          setUniverse(result);
          setStatus('ready');
        }
      } catch (caught) {
        if (signal?.aborted) {
          return;
        }
        const message =
          caught instanceof ApiError
            ? caught.title
              ? `${caught.title}: ${caught.message}`
              : caught.message
            : caught instanceof Error
              ? caught.message
              : 'Could not load the comps screener.';
        setError(message);
        setStatus(cached ? 'ready' : 'error');
      }
    },
    [horizon, selectedDate],
  );

  useEffect(() => {
    if (!open) {
      return;
    }

    const controller = new AbortController();
    const timer = window.setTimeout(() => void load(controller.signal), 0);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [open, load]);

  const toggleSort = useCallback((key: ScreenerSortKey) => {
    setFilter((current) => {
      if (current.sortKey === key) {
        return { ...current, sortDir: current.sortDir === 'asc' ? 'desc' : 'asc' };
      }

      const defaultAsc = key === 'latestRank' || key === 'ticker' || key === 'sector' || key === 'peRatio' || key === 'pbRatio';
      return { ...current, sortKey: key, sortDir: defaultAsc ? 'asc' : 'desc' };
    });
  }, []);

  const filteredRows = useMemo(
    () => (universe ? filterAndSortScreenerRows(universe.rows, filter) : []),
    [universe, filter],
  );

  const visibleSectorMedians = useMemo<SectorMedianComps[]>(() => {
    if (!universe) {
      return [];
    }

    if (filter.sector !== 'ALL') {
      return universe.sectorMedians.filter((m) => m.sector.toLowerCase() === filter.sector.toLowerCase());
    }

    return universe.sectorMedians;
  }, [universe, filter.sector]);

  const dateOptions = useMemo(
    () =>
      (universe?.availableDates ?? []).map((date) => ({
        value: date,
        label: formatDate(date),
      })),
    [universe?.availableDates],
  );

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent size="xl">
        <DialogStickyHeader>
          <div className="min-w-0 flex-1">
            <DialogTitle className="text-lg font-semibold text-fg">
              {simple ? 'Compare PSE Stocks · Valuation & Activity' : 'Valuation & Factor Comps Screener'}
            </DialogTitle>
            <DialogDescription className="mt-1 max-w-3xl type-body measure text-fg-muted">
              {simple
                ? 'Filter active Philippine stocks by value versus sector peers, dividend yield, director buying, and foreign inflows.'
                : `Cross-sectional PSE comps vs sector medians · ${horizonMeta[horizon].label} rank overlay · PSE Edge fundamentals, Form 13-1 insiders, DQR 5D streaks & Vault notes.`}
            </DialogDescription>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            {dateOptions.length > 0 ? (
              <Select
                ariaLabel="Session"
                value={selectedDate ?? universe?.asOfDate ?? dateOptions[0].value}
                options={dateOptions}
                onChange={(next) => setSelectedDate(next)}
              />
            ) : null}
            <Button
              variant="secondary"
              type="button"
              onClick={() => void load(undefined, true)}
              disabled={status === 'loading'}
            >
              Refresh
            </Button>
            <DialogClose asChild>
              <Button variant="ghost">Close</Button>
            </DialogClose>
          </div>
        </DialogStickyHeader>

        {error ? (
          <p className="mt-3 rounded-xl border border-rose-400/40 bg-rose-400/5 px-3 py-2 text-xs text-rose-400">
            {error}
          </p>
        ) : null}

        {status === 'loading' && !universe ? (
          <p className="mt-4 text-xs text-fg-subtle">Loading comps universe and sector medians…</p>
        ) : null}

        {universe && universe.asOfDate === null ? (
          <div className="mt-4 rounded-xl border border-line/60 bg-ink-850/60 p-4 text-xs text-fg-muted">
            No stored trading session exists yet. Press <span className="font-semibold text-fg">Run screen</span> once to populate market prices, sector medians, and PSE Edge fundamentals.
          </div>
        ) : null}

        {universe && universe.asOfDate !== null ? (
          <>
            <div className="mt-3 flex flex-wrap items-center gap-1.5">
              {SCREENER_PRESETS.map((preset) => {
                const active = filter.preset === preset.id;
                return (
                  <button
                    key={preset.id}
                    type="button"
                    title={preset.hint}
                    aria-pressed={active}
                    onClick={() => setFilter((c) => ({ ...c, preset: preset.id }))}
                    className={cn(
                      'rounded-lg border px-2.5 py-1 text-xs font-medium transition',
                      active
                        ? 'border-mint-400/40 bg-mint-400/10 text-mint-400'
                        : 'border-line/70 bg-ink-850/60 text-fg-subtle hover:text-fg',
                    )}
                  >
                    {simple ? preset.friendlyLabel : preset.label}
                  </button>
                );
              })}
            </div>

            <div className="mt-3 flex flex-wrap items-center gap-2.5 rounded-xl border border-line/70 bg-ink-850/60 p-2.5">
              <input
                type="search"
                value={filter.search}
                onChange={(e) => setFilter((c) => ({ ...c, search: e.target.value }))}
                placeholder="Search ticker, company, or sector…"
                className="min-w-48 flex-1 rounded-lg border border-line/80 bg-ink-900/80 px-2.5 py-1.5 text-xs text-fg outline-none placeholder:text-fg-faint focus:border-mint-400/50"
              />
              <select
                aria-label="Filter by sector"
                value={filter.sector}
                onChange={(e) => setFilter((c) => ({ ...c, sector: e.target.value }))}
                className="rounded-lg border border-line/80 bg-ink-900/80 px-2.5 py-1.5 text-xs text-fg outline-none focus:border-mint-400/50"
              >
                <option value="ALL">All sectors ({universe.sectors.length})</option>
                {universe.sectors.map((sector) => (
                  <option key={sector} value={sector}>
                    {sector}
                  </option>
                ))}
              </select>
              <label className="inline-flex cursor-pointer items-center gap-1.5 text-xs text-fg-muted">
                <input
                  type="checkbox"
                  checked={filter.liquidOnly}
                  onChange={(e) => setFilter((c) => ({ ...c, liquidOnly: e.target.checked }))}
                  className="size-3.5 accent-mint-400"
                />
                <span>Liquid only</span>
              </label>
              <label className="inline-flex cursor-pointer items-center gap-1.5 text-xs text-fg-muted">
                <input
                  type="checkbox"
                  checked={filter.hideTraps}
                  onChange={(e) => setFilter((c) => ({ ...c, hideTraps: e.target.checked }))}
                  className="size-3.5 accent-mint-400"
                />
                <span>Hide traps</span>
              </label>
              <label className="inline-flex cursor-pointer items-center gap-1.5 text-xs text-fg-muted">
                <input
                  type="checkbox"
                  checked={filter.notesOnly}
                  onChange={(e) => setFilter((c) => ({ ...c, notesOnly: e.target.checked }))}
                  className="size-3.5 accent-mint-400"
                />
                <span>Has vault notes</span>
              </label>
              <span className="ml-auto tabular type-caption text-fg-subtle">
                {filteredRows.length} / {universe.rows.length} names · {formatDate(universe.asOfDate)}
              </span>
            </div>

            {visibleSectorMedians.length > 0 ? (
              <section className="mt-3">
                <p className="type-eyebrow text-fg-faint">Sector peer medians</p>
                <div className="mt-1.5 grid gap-2 sm:grid-cols-2 lg:grid-cols-4">
                  {visibleSectorMedians.slice(0, filter.sector === 'ALL' ? 8 : 4).map((med) => (
                    <button
                      key={med.sector}
                      type="button"
                      onClick={() =>
                        setFilter((c) => ({
                          ...c,
                          sector: c.sector === med.sector ? 'ALL' : med.sector,
                        }))
                      }
                      className={cn(
                        'rounded-lg border px-2.5 py-2 text-left transition',
                        filter.sector === med.sector
                          ? 'border-mint-400/50 bg-mint-400/10'
                          : 'border-line/60 bg-ink-850/50 hover:border-line',
                      )}
                    >
                      <div className="flex items-center justify-between gap-2">
                        <span className="truncate text-xs font-semibold text-fg">{med.sector}</span>
                        {med.sectorQuadrant ? (
                          <span className={cn('rounded border px-1 py-0.5 type-badge', quadrantBadgeClass(med.sectorQuadrant))}>
                            {med.sectorQuadrant}
                          </span>
                        ) : null}
                      </div>
                      <p className="mt-1 tabular text-2xs text-fg-muted">
                        P/E {fmtMultiple(med.medianPeRatio)} · P/B {fmtMultiple(med.medianPbRatio, 2)} · ROE{' '}
                        {formatPercent(med.medianRoePct, 1, false)}
                      </p>
                      <p className="tabular text-2xs text-fg-faint">
                        {med.stockCount} stocks · Div {formatPercent(med.medianDividendYieldPct, 1, false)} · RS{' '}
                        {formatPercent(med.medianRs63dPct, 1)}
                      </p>
                    </button>
                  ))}
                </div>
              </section>
            ) : null}

            <div className="scroll-x mt-3 rounded-xl border border-line/70 bg-ink-850/40">
              <table className="w-full border-collapse text-xs">
                <thead className="border-b border-line/70 bg-ink-900/70">
                  <tr>
                    <SortableHeader label="Ticker" sortKey="ticker" activeKey={filter.sortKey} sortDir={filter.sortDir} onSort={toggleSort} align="left" />
                    <SortableHeader label="Sector" sortKey="sector" activeKey={filter.sortKey} sortDir={filter.sortDir} onSort={toggleSort} align="left" />
                    <SortableHeader label="Close / Chg" sortKey="closePrice" activeKey={filter.sortKey} sortDir={filter.sortDir} onSort={toggleSort} />
                    <SortableHeader label="P/E (TTM)" sortKey="peRatio" activeKey={filter.sortKey} sortDir={filter.sortDir} onSort={toggleSort} />
                    <SortableHeader label="P/B" sortKey="pbRatio" activeKey={filter.sortKey} sortDir={filter.sortDir} onSort={toggleSort} />
                    <SortableHeader label="ROE" sortKey="roePct" activeKey={filter.sortKey} sortDir={filter.sortDir} onSort={toggleSort} />
                    <SortableHeader label="Div Yld" sortKey="trailingDividendYieldPct" activeKey={filter.sortKey} sortDir={filter.sortDir} onSort={toggleSort} />
                    <SortableHeader label="RS 63D" sortKey="relativeStrength63d" activeKey={filter.sortKey} sortDir={filter.sortDir} onSort={toggleSort} />
                    <SortableHeader label="Insiders 30D" sortKey="insiderNetValue30dPhp" activeKey={filter.sortKey} sortDir={filter.sortDir} onSort={toggleSort} />
                    <SortableHeader label="Foreign 5D" sortKey="foreignNet5dPhp" activeKey={filter.sortKey} sortDir={filter.sortDir} onSort={toggleSort} />
                    <SortableHeader label="Turnover 20D" sortKey="avgTurnover20dPhp" activeKey={filter.sortKey} sortDir={filter.sortDir} onSort={toggleSort} />
                    <th className="px-2.5 py-2 text-right type-eyebrow text-fg-subtle">Action</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-line/50">
                  {filteredRows.length === 0 ? (
                    <tr>
                      <td colSpan={12} className="px-4 py-6 text-center text-xs text-fg-subtle">
                        No PSE names match the active filters on this session.
                      </td>
                    </tr>
                  ) : (
                    filteredRows.map((row) => (
                      <tr key={row.ticker} className="transition hover:bg-ink-850/70">
                        <td className="px-2.5 py-2 align-top">
                          <div className="flex flex-wrap items-center gap-1.5">
                            <span className="font-mono font-semibold text-fg">{row.ticker}</span>
                            {row.latestRank != null ? (
                              <span className="rounded border border-mint-400/40 bg-mint-400/10 px-1 py-0.5 type-badge text-mint-400">
                                #{row.latestRank}
                              </span>
                            ) : null}
                            {row.researchNoteCount > 0 ? (
                              <span className="rounded border border-sky-400/40 bg-sky-400/10 px-1 py-0.5 type-badge text-sky-300">
                                {row.researchNoteCount} note{row.researchNoteCount === 1 ? '' : 's'}
                              </span>
                            ) : null}
                            {row.trapFlags.length > 0 ? (
                              <span
                                title={row.trapFlags.join(', ')}
                                className="rounded border border-amber-400/40 bg-amber-400/10 px-1 py-0.5 type-badge text-amber-400"
                              >
                                TRAP
                              </span>
                            ) : null}
                          </div>
                          <p className="max-w-44 truncate text-2xs text-fg-subtle">{row.companyName}</p>
                        </td>
                        <td className="px-2.5 py-2 align-top text-fg-muted">
                          <span className="block max-w-28 truncate">{row.sector}</span>
                          {row.weinsteinStage ? (
                            <span className="text-2xs text-fg-faint">
                              {row.weinsteinStage.replace('STAGE_', 'S').replaceAll('_', ' ')}
                            </span>
                          ) : null}
                        </td>
                        <td className="tabular px-2.5 py-2 text-right align-top">
                          <span className="font-medium text-fg">{formatPrice(row.closePrice)}</span>
                          <span
                            className={cn(
                              'block text-2xs',
                              row.changePct >= 0 ? 'text-mint-400' : 'text-rose-400',
                            )}
                          >
                            {formatDeltaPercent(row.changePct, 2)}
                          </span>
                        </td>
                        <td className="tabular px-2.5 py-2 text-right align-top">
                          <span className="text-fg">{fmtMultiple(row.peRatio)}</span>
                          {row.peVsSectorMedianPct != null ? (
                            <span className={cn('block text-2xs', valuationTagClass(row.relativeValuationTag))}>
                              {formatRelativeDeltaPct(row.peVsSectorMedianPct)}
                            </span>
                          ) : null}
                        </td>
                        <td className="tabular px-2.5 py-2 text-right align-top">
                          <span className="text-fg">{fmtMultiple(row.pbRatio, 2)}</span>
                          {row.pbVsSectorMedianPct != null ? (
                            <span className="block text-2xs text-fg-faint">
                              {formatRelativeDeltaPct(row.pbVsSectorMedianPct)}
                            </span>
                          ) : null}
                        </td>
                        <td className="tabular px-2.5 py-2 text-right align-top text-fg-muted">
                          {formatPercent(row.roePct, 1, false)}
                        </td>
                        <td className="tabular px-2.5 py-2 text-right align-top text-fg-muted">
                          {formatPercent(row.trailingDividendYieldPct, 2, false)}
                        </td>
                        <td
                          className={cn(
                            'tabular px-2.5 py-2 text-right align-top',
                            (row.relativeStrength63d ?? 0) >= 0 ? 'text-mint-400' : 'text-rose-400',
                          )}
                        >
                          {formatPercent(row.relativeStrength63d, 1)}
                        </td>
                        <td className="tabular px-2.5 py-2 text-right align-top">
                          {row.insiderSignal !== 'NONE' && row.insiderNetValue30dPhp != null ? (
                            <span
                              className={cn(
                                row.insiderSignal === 'NET_BUYING'
                                  ? 'text-mint-400'
                                  : row.insiderSignal === 'NET_SELLING'
                                    ? 'text-rose-400'
                                    : 'text-amber-400',
                              )}
                            >
                              {formatCompactPeso(row.insiderNetValue30dPhp)}
                            </span>
                          ) : (
                            <span className="text-fg-faint">—</span>
                          )}
                        </td>
                        <td className="tabular px-2.5 py-2 text-right align-top">
                          {row.foreignNet5dPhp != null ? (
                            <div>
                              <span className={row.foreignNet5dPhp >= 0 ? 'text-mint-400' : 'text-rose-400'}>
                                {formatCompactPeso(row.foreignNet5dPhp)}
                              </span>
                              {row.foreignConsecutiveDays != null && row.foreignConsecutiveDays !== 0 ? (
                                <span className="block text-2xs text-fg-faint">
                                  {row.foreignConsecutiveDays > 0
                                    ? `${row.foreignConsecutiveDays}d buy`
                                    : `${Math.abs(row.foreignConsecutiveDays)}d sell`}
                                </span>
                              ) : null}
                            </div>
                          ) : (
                            <span className="text-fg-faint">—</span>
                          )}
                        </td>
                        <td className="tabular px-2.5 py-2 text-right align-top text-fg-subtle">
                          {formatCompactPeso(row.avgTurnover20dPhp)}
                        </td>
                        <td className="px-2.5 py-2 text-right align-top">
                          <Button
                            type="button"
                            variant="secondary"
                            className="h-7 px-2 text-2xs"
                            onClick={() => onResearchTicker(row.ticker)}
                          >
                            Research
                          </Button>
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          </>
        ) : null}
      </DialogContent>
    </Dialog>
  );
}
