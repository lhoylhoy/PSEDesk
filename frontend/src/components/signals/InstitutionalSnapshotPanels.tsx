import type { ReactNode } from 'react';
import type { ForeignFlowStreak, InsiderActivitySummary, StockFundamentals } from '../../types/signals';
import { cn } from '../../lib/cn';
import { formatCompactPeso, formatDate, formatInteger, formatPercent, formatPrice } from '../../lib/formatters';
import { describeForeignStreak, describeInsiderSignal, describeValuationSummary } from '../../lib/plainAdvice';
import type { ViewMode } from '../../lib/viewMode';
import { InfoTip } from '../ui/InfoTip';

function FactRow({ label, value, tone, hint }: { label: string; value: string; tone?: string; hint?: ReactNode }) {
  return (
    <div className="flex items-baseline justify-between gap-2 border-b border-line/50 py-1.5 last:border-0">
      <span className="inline-flex items-center gap-1 text-xs text-fg-subtle">
        <span>{label}</span>
        {hint}
      </span>
      <span className={cn('tabular text-xs font-medium text-fg', tone)}>{value}</span>
    </div>
  );
}

function fmtMultiple(value: number | null | undefined, digits = 2): string {
  return value != null && Number.isFinite(value) ? `${value.toFixed(digits)}×` : '—';
}

function fmtRatio(value: number | null | undefined): string {
  return value != null && Number.isFinite(value) ? `${value.toFixed(2)}×` : '—';
}

interface InstitutionalSnapshotPanelsProps {
  fundamentals?: StockFundamentals | null;
  insiders?: InsiderActivitySummary | null;
  foreignFlowStreak?: ForeignFlowStreak | null;
  sector?: string;
  viewMode?: ViewMode;
}

/**
 * Shared Tier 1 + Tier 5 institutional panel rendered in both TickerDetailDialog and
 * ResearchDialog so fundamentals, Form 13-1 insider activity and 5D/20D foreign-flow streaks
 * never drift between the two views.
 */
export function InstitutionalSnapshotPanels({
  fundamentals,
  insiders,
  foreignFlowStreak,
  sector,
  viewMode = 'pro',
}: InstitutionalSnapshotPanelsProps) {
  const simple = viewMode === 'simple';
  const insiderMeta = describeInsiderSignal(insiders);
  const isBankOrFinancial = (sector ?? '').toLowerCase().includes('bank') ||
    (sector ?? '').toLowerCase().includes('financial');

  return (
    <div className="mt-4 grid gap-4 lg:grid-cols-2">
      <section className="rounded-xl border border-line/70 bg-ink-850/60 p-3">
        <div className="flex flex-wrap items-baseline justify-between gap-2">
          <h3 className="type-eyebrow text-fg-subtle">
            {simple ? 'Company financials · PSE Edge' : 'Fundamentals · PSE Edge'}
          </h3>
          {fundamentals?.reportingCurrency === 'USD' ? (
            <span className="rounded border border-sky-400/40 bg-sky-400/10 px-1.5 py-0.5 type-badge text-sky-300">
              USD converted
            </span>
          ) : null}
        </div>
        {fundamentals ? (
          <>
            <p className="mt-1.5 type-caption text-fg-muted">{describeValuationSummary(fundamentals)}</p>
            <div className="mt-2">
              <FactRow
                label="P/E (TTM)"
                value={fmtMultiple(fundamentals.peRatio, 1)}
                hint={simple ? <InfoTip term="P/E ratio" label="Price divided by last 12 months' earnings per share. Lower than sector peers often suggests cheaper valuation." /> : undefined}
              />
              <FactRow
                label="P/B"
                value={fmtMultiple(fundamentals.pbRatio, 2)}
                hint={simple ? <InfoTip term="P/B ratio" label="Share price divided by net asset (book) value per share." /> : undefined}
              />
              <FactRow label="TTM EPS" value={fundamentals.ttmEpsPhp != null ? formatPrice(fundamentals.ttmEpsPhp) : '—'} />
              <FactRow label="Book value / share" value={fundamentals.bookValuePerSharePhp != null ? formatPrice(fundamentals.bookValuePerSharePhp) : '—'} />
              <FactRow
                label="ROE"
                value={formatPercent(fundamentals.roePct, 1, false)}
                hint={simple ? <InfoTip term="Return on equity" label="Profit generated per peso of shareholders' equity. Higher generally signals a more profitable business." /> : undefined}
              />
              <FactRow label="Net margin" value={formatPercent(fundamentals.netMarginPct, 1, false)} />
              <FactRow label="Revenue YoY" value={formatPercent(fundamentals.revenueGrowthYoYPct, 1)} />
              <FactRow label="Net income YoY" value={formatPercent(fundamentals.netIncomeGrowthYoYPct, 1)} />
              <FactRow
                label={isBankOrFinancial ? 'Liabilities / equity (bank)' : 'Liabilities / equity'}
                value={fmtRatio(fundamentals.liabilitiesToEquity)}
              />
              <FactRow label="Market cap" value={formatCompactPeso(fundamentals.marketCapPhp)} />
              <FactRow label="Free float" value={formatPercent(fundamentals.freeFloatPct, 1, false)} />
              <FactRow label="Foreign ownership cap" value={formatPercent(fundamentals.foreignOwnershipLimitPct, 0, false)} />
              <FactRow
                label="Latest report"
                value={
                  fundamentals.quarterlyPeriodEnd
                    ? `Qtr ${formatDate(fundamentals.quarterlyPeriodEnd)}`
                    : fundamentals.annualPeriodEnd
                      ? `Ann ${formatDate(fundamentals.annualPeriodEnd)}`
                      : '—'
                }
              />
            </div>
          </>
        ) : (
          <p className="mt-2 text-xs text-fg-subtle">
            No PSE Edge financial report snapshot stored for this ticker yet.
          </p>
        )}
      </section>

      <section className="rounded-xl border border-line/70 bg-ink-850/60 p-3">
        <div className="flex flex-wrap items-baseline justify-between gap-2">
          <h3 className="type-eyebrow text-fg-subtle">Insiders &amp; Foreign Streak</h3>
          <span className={cn('type-caption font-semibold', insiderMeta.tone)}>{insiderMeta.label}</span>
        </div>

        <div className="mt-2 space-y-2">
          <div className="rounded-lg border border-line/60 bg-ink-900/50 px-2.5 py-2">
            <p className="type-eyebrow text-fg-subtle">Foreign flow · DQR</p>
            <p className="mt-1 type-caption text-fg-muted">{describeForeignStreak(foreignFlowStreak)}</p>
          </div>

          <div className="rounded-lg border border-line/60 bg-ink-900/50 px-2.5 py-2">
            <p className="type-eyebrow text-fg-subtle">
              {simple ? 'Company directors & officers (Form 13-1)' : 'Form 13-1 insiders (common)'}
            </p>
            <p className="mt-1 type-caption text-fg-muted">{insiderMeta.detail}</p>
            {insiders && insiders.recentTransactions.length > 0 ? (
              <ul className="mt-2 space-y-1.5 border-t border-line/50 pt-2">
                {insiders.recentTransactions.map((tx, idx) => (
                  <li
                    key={`${tx.announcedDate}-${tx.insiderName}-${idx}`}
                    className="flex flex-wrap items-baseline justify-between gap-2 text-xs text-fg-muted"
                  >
                    <span className="truncate">
                      <span
                        className={cn(
                          'mr-1.5 font-semibold',
                          tx.direction === 'ACQUIRED' ? 'text-mint-400' : 'text-rose-400',
                        )}
                      >
                        {tx.direction === 'ACQUIRED' ? 'BUY' : 'SELL'}
                      </span>
                      <span className="text-fg">{tx.insiderName || 'Director/Officer'}</span>
                      {tx.insiderRole ? <span className="text-fg-faint"> · {tx.insiderRole}</span> : null}
                    </span>
                    <span className="tabular shrink-0 text-fg-subtle">
                      {formatInteger(tx.shares)} sh
                      {tx.pricePerSharePhp != null ? ` @ ${formatPrice(tx.pricePerSharePhp)}` : ''}
                      {tx.totalValuePhp != null ? ` (${formatCompactPeso(tx.totalValuePhp)})` : ''}
                      {' · '}
                      {formatDate(tx.announcedDate)}
                    </span>
                  </li>
                ))}
              </ul>
            ) : null}
          </div>
        </div>
      </section>
    </div>
  );
}
