import type { DropCategory, SignalDrop } from '../../types/signals';
import { cn } from '../../lib/cn';
import { companyLabel } from '../../lib/pseNicknames';

const categoryStyles: Record<DropCategory, { label: string; friendlyLabel: string; className: string }> = {
  INVALIDATED: {
    label: 'Stop breached',
    friendlyLabel: 'Cut-loss hit',
    className: 'border-rose-400/40 bg-rose-400/10 text-rose-400',
  },
  TARGET_HIT: {
    label: 'Target hit',
    friendlyLabel: 'Target reached',
    className: 'border-mint-400/40 bg-mint-400/10 text-mint-400',
  },
  DISPLACED: {
    label: 'Displaced',
    friendlyLabel: 'Replaced by a stronger pick',
    className: 'border-amber-400/40 bg-amber-400/10 text-amber-400',
  },
};

interface DropPanelProps {
  drops: SignalDrop[];
  /** Simple mode: everyday wording instead of the desk's exit codes. */
  friendly?: boolean;
  /** Opens on-demand research for a dropped ticker. */
  onInspectTicker?: (ticker: string) => void;
}

export function DropPanel({ drops, friendly = false, onInspectTicker }: DropPanelProps) {
  // Simple mode shows nothing at all when nothing changed: an empty big card is noise on a
  // calm day. One quiet line is enough to reassure the reader the desk checked.
  if (friendly && drops.length === 0) {
    return (
      <section className="panel px-4 py-4 sm:px-5">
        <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1">
          <p className="type-body font-semibold text-fg-muted">Nothing changed on yesterday’s picks</p>
          <p className="type-caption text-fg-subtle">The same names are still in play — no action needed.</p>
        </div>
      </section>
    );
  }

  return (
    <section className="panel @container p-4 sm:p-5">
      <header className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-2">
        <div>
          <h2 className="type-title text-fg">
            {friendly ? "Updates on Yesterday's Picks" : 'Dropped from yesterday'}
          </h2>
          <p className="type-caption measure mt-1.5 text-fg-subtle">
            {friendly
              ? 'These names left the list versus the previous session and why the model dropped them.'
              : 'Every exit is reconciled server-side: stop breached, target achieved, or displaced by a stronger setup.'}
          </p>
        </div>
        <span className="tabular type-badge rounded-full border border-line/80 bg-ink-850 px-2.5 py-1 text-fg-muted">
          {drops.length} {friendly ? 'update' : 'exit'}
          {drops.length === 1 ? '' : 's'}
        </span>
      </header>

      {drops.length === 0 ? (
        <p className="type-body measure measure-tight mx-auto mt-4 rounded-xl border border-dashed border-line/80 bg-ink-950/40 px-5 py-8 text-center text-fg-subtle">
          {friendly
            ? 'Nothing changed versus the last list — the same names are still in play.'
            : 'No names left the ranked list versus the previous session.'}
        </p>
      ) : (
        /* Container-driven, not viewport-driven: the same panel is a full-width section in
           Simple mode and a 22rem sidebar next to the Pro table on an ultra-wide monitor. */
        <ul className="mt-4 grid gap-3 @2xl:grid-cols-2 @5xl:grid-cols-3">
          {drops.map((drop) => {
            const style = categoryStyles[drop.dropCategory];

            return (
              <li
                key={`${drop.ticker}-${drop.previousRank ?? 'x'}`}
                className="flex flex-col gap-2.5 rounded-xl border border-line/70 bg-ink-850/70 px-3.5 py-3"
              >
                <div className="flex items-start justify-between gap-3">
                  <div className="min-w-0">
                    <p
                      className={cn(
                        'type-lead font-semibold text-fg',
                        friendly ? null : 'font-mono',
                      )}
                    >
                      {friendly ? companyLabel(drop.ticker, drop.companyName) : drop.ticker}
                    </p>
                    <p className="type-caption mt-0.5 truncate text-fg-subtle">
                      {friendly ? `${drop.ticker} · ${drop.companyName}` : drop.companyName}
                    </p>
                  </div>
                  <span className="tabular type-caption shrink-0 rounded-md border border-line/70 bg-ink-900 px-1.5 py-0.5 text-fg-muted">
                    {drop.previousRank != null ? `was #${drop.previousRank}` : 'unranked'}
                  </span>
                </div>

                <span
                  className={cn(
                    'type-badge inline-flex w-fit items-center rounded-full border px-2 py-0.5',
                    style.className,
                  )}
                >
                  {friendly ? style.friendlyLabel : style.label}
                </span>

                <p className="type-caption measure text-fg-muted">{drop.reason}</p>
                {onInspectTicker ? (
                  <div className="mt-auto flex justify-end pt-1">
                    <button
                      type="button"
                      onClick={() => onInspectTicker(drop.ticker)}
                      className="type-caption font-semibold text-mint-400 underline decoration-line underline-offset-2 transition hover:text-fg"
                    >
                      {friendly ? 'Check stock ▸' : 'Research ▸'}
                    </button>
                  </div>
                ) : null}
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}
