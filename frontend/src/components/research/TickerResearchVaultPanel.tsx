import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { ApiError, researchApi } from '../../api/signalsApi';
import type {
  ResearchNoteCategory,
  ResearchNoteConviction,
  TickerResearchNote,
  TickerResearchNoteSummary,
} from '../../types/signals';
import { cn } from '../../lib/cn';
import { formatDate } from '../../lib/formatters';
import { invalidateQueries } from '../../lib/queryCache';
import type { ViewMode } from '../../lib/viewMode';
import { Button } from '../ui/Button';

const CATEGORY_OPTIONS: { value: ResearchNoteCategory; label: string }[] = [
  { value: 'CHANNEL_CHECK', label: 'Channel Check' },
  { value: 'EARNINGS_QA', label: 'Earnings Q&A' },
  { value: 'MANAGEMENT_CALL', label: 'Mgmt Call' },
  { value: 'OPERATIONAL_KPI', label: 'Operational KPI' },
  { value: 'THESIS_MEMO', label: 'Thesis Memo' },
];

const CONVICTION_OPTIONS: { value: ResearchNoteConviction; label: string }[] = [
  { value: 'BULLISH', label: 'Bullish' },
  { value: 'NEUTRAL', label: 'Neutral' },
  { value: 'BEARISH', label: 'Bearish' },
];

const inputClass =
  'rounded-lg border border-line/80 bg-ink-900/80 px-2.5 py-1.5 text-xs normal-case tracking-normal text-fg outline-none placeholder:text-fg-faint focus:border-mint-400/50';

function todayIsoDate(): string {
  return new Date().toISOString().slice(0, 10);
}

function categoryLabel(category: string): string {
  return CATEGORY_OPTIONS.find((item) => item.value === category)?.label ?? category.replaceAll('_', ' ');
}

function convictionBadgeClass(conviction: string): string {
  if (conviction === 'BULLISH') {
    return 'border-mint-400/40 bg-mint-400/10 text-mint-400';
  }

  if (conviction === 'BEARISH') {
    return 'border-rose-400/40 bg-rose-400/10 text-rose-400';
  }

  return 'border-line/70 bg-ink-900/70 text-fg-subtle';
}

function describeVaultError(caught: unknown): string {
  if (caught instanceof ApiError) {
    return caught.title ? `${caught.title}: ${caught.message}` : caught.message;
  }

  return caught instanceof Error ? caught.message : 'Research vault request failed.';
}

interface TickerResearchVaultPanelProps {
  ticker: string;
  initialSummary?: TickerResearchNoteSummary | null;
  defaultDate?: string;
  viewMode?: ViewMode;
}

/**
 * Tier 3/4 point-in-time Ticker Research Vault rendered below InstitutionalSnapshotPanels inside
 * TickerDetailDialog and ResearchDialog. Stores channel checks, management calls, earnings Q&A,
 * and operational KPIs strictly dated up to the trade/research session date.
 */
export function TickerResearchVaultPanel({
  ticker,
  initialSummary,
  defaultDate,
  viewMode = 'pro',
}: TickerResearchVaultPanelProps) {
  const simple = viewMode === 'simple';
  const normalizedTicker = ticker.trim().toUpperCase();
  const [notes, setNotes] = useState<TickerResearchNote[]>(initialSummary?.recentNotes ?? []);
  const [loading, setLoading] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [composerOpen, setComposerOpen] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);

  const [asOfDate, setAsOfDate] = useState(defaultDate || todayIsoDate());
  const [category, setCategory] = useState<ResearchNoteCategory>('CHANNEL_CHECK');
  const [conviction, setConviction] = useState<ResearchNoteConviction>('BULLISH');
  const [title, setTitle] = useState('');
  const [body, setBody] = useState('');
  const [kpiSummary, setKpiSummary] = useState('');
  const [sourceAttribution, setSourceAttribution] = useState('');
  const [confirmNoMnpi, setConfirmNoMnpi] = useState(false);

  const resetForm = useCallback(() => {
    setEditingId(null);
    setAsOfDate(defaultDate || todayIsoDate());
    setCategory('CHANNEL_CHECK');
    setConviction('BULLISH');
    setTitle('');
    setBody('');
    setKpiSummary('');
    setSourceAttribution('');
    setConfirmNoMnpi(false);
  }, [defaultDate]);

  const reload = useCallback(
    async (signal?: AbortSignal) => {
      setLoading(true);
      setError(null);
      try {
        const list = await researchApi.listNotes(normalizedTicker, undefined, signal);
        if (!signal?.aborted) {
          setNotes(list);
        }
      } catch (caught) {
        if (!signal?.aborted) {
          setError(describeVaultError(caught));
        }
      } finally {
        if (!signal?.aborted) {
          setLoading(false);
        }
      }
    },
    [normalizedTicker],
  );

  useEffect(() => {
    setNotes(initialSummary?.recentNotes ?? []);
    resetForm();
    setComposerOpen(false);

    const controller = new AbortController();
    const timer = window.setTimeout(() => void reload(controller.signal), 0);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [normalizedTicker, initialSummary, reload, resetForm]);

  const invalidateRelatedCaches = useCallback(() => {
    invalidateQueries('research:screener:');
    invalidateQueries('research:item:');
    invalidateQueries('signals:');
  }, []);

  function startCreate() {
    resetForm();
    setError(null);
    setComposerOpen((prev) => !prev);
  }

  function startEdit(note: TickerResearchNote) {
    setEditingId(note.id);
    setAsOfDate(note.asOfDate);
    setCategory((note.category as ResearchNoteCategory) || 'CHANNEL_CHECK');
    setConviction((note.conviction as ResearchNoteConviction) || 'NEUTRAL');
    setTitle(note.title);
    setBody(note.body);
    setKpiSummary(note.kpiSummary ?? '');
    setSourceAttribution(note.sourceAttribution ?? '');
    setConfirmNoMnpi(true);
    setError(null);
    setComposerOpen(true);
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!title.trim() || !body.trim()) {
      setError('Title and note body are required.');
      return;
    }

    if (editingId === null && !confirmNoMnpi) {
      setError('Confirm that the note contains no material non-public or confidential information.');
      return;
    }

    setBusy(true);
    setError(null);
    try {
      if (editingId !== null) {
        await researchApi.updateNote(editingId, {
          asOfDate,
          category,
          conviction,
          title: title.trim(),
          body: body.trim(),
          kpiSummary: kpiSummary.trim() || null,
          sourceAttribution: sourceAttribution.trim() || null,
        });
      } else {
        await researchApi.createNote({
          ticker: normalizedTicker,
          asOfDate,
          category,
          conviction,
          title: title.trim(),
          body: body.trim(),
          kpiSummary: kpiSummary.trim() || null,
          sourceAttribution: sourceAttribution.trim() || null,
          confirmNoMnpi,
        });
      }

      invalidateRelatedCaches();
      resetForm();
      setComposerOpen(false);
      await reload();
    } catch (caught) {
      setError(describeVaultError(caught));
    } finally {
      setBusy(false);
    }
  }

  async function handleDelete(id: number) {
    setBusy(true);
    setError(null);
    try {
      await researchApi.deleteNote(id);
      invalidateRelatedCaches();
      await reload();
    } catch (caught) {
      setError(describeVaultError(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="mt-4 rounded-xl border border-line/70 bg-ink-850/60 p-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h3 className="type-eyebrow text-fg-subtle">
            {simple ? 'Personal Research Notes' : 'Ticker Research Vault · Channel Checks & KPIs'}
          </h3>
          <p className="mt-0.5 type-caption text-fg-faint">
            {simple
              ? 'Save your own observations, earnings takeaways, or reminders by date.'
              : 'Point-in-time field checks, management call takeaways, and operational KPIs indexed by session date.'}
          </p>
        </div>
        <Button
          variant="secondary"
          type="button"
          className="h-8 px-2.5 text-2xs"
          onClick={startCreate}
          disabled={busy}
        >
          {composerOpen && editingId === null ? 'Cancel' : '+ Add note'}
        </Button>
      </div>

      {error ? (
        <p className="mt-2 rounded-lg border border-rose-400/30 bg-rose-400/5 px-2.5 py-1.5 text-xs text-rose-400">
          {error}
        </p>
      ) : null}

      {composerOpen ? (
        <form onSubmit={(e) => void handleSubmit(e)} className="mt-3 rounded-lg border border-line/70 bg-ink-900/60 p-3">
          <div className="grid gap-2 sm:grid-cols-3">
            <label className="flex flex-col gap-1 type-caption text-fg-subtle">
              Category
              <select
                value={category}
                onChange={(e) => setCategory(e.target.value as ResearchNoteCategory)}
                className={inputClass}
              >
                {CATEGORY_OPTIONS.map((opt) => (
                  <option key={opt.value} value={opt.value}>
                    {opt.label}
                  </option>
                ))}
              </select>
            </label>
            <label className="flex flex-col gap-1 type-caption text-fg-subtle">
              Conviction
              <select
                value={conviction}
                onChange={(e) => setConviction(e.target.value as ResearchNoteConviction)}
                className={inputClass}
              >
                {CONVICTION_OPTIONS.map((opt) => (
                  <option key={opt.value} value={opt.value}>
                    {opt.label}
                  </option>
                ))}
              </select>
            </label>
            <label className="flex flex-col gap-1 type-caption text-fg-subtle">
              As-of date
              <input
                type="date"
                value={asOfDate}
                onChange={(e) => setAsOfDate(e.target.value)}
                className={inputClass}
              />
            </label>
          </div>

          <div className="mt-2 grid gap-2 sm:grid-cols-2">
            <label className="flex flex-col gap-1 type-caption text-fg-subtle">
              Headline
              <input
                type="text"
                value={title}
                maxLength={160}
                onChange={(e) => setTitle(e.target.value)}
                placeholder="e.g. MICT berth backlog &amp; vessel turnarounds"
                className={inputClass}
              />
            </label>
            <label className="flex flex-col gap-1 type-caption text-fg-subtle">
              Operational KPI / metric (optional)
              <input
                type="text"
                value={kpiSummary}
                maxLength={240}
                onChange={(e) => setKpiSummary(e.target.value)}
                placeholder="e.g. Q4 est. TEU volume +9% YoY"
                className={inputClass}
              />
            </label>
          </div>

          <label className="mt-2 flex flex-col gap-1 type-caption text-fg-subtle">
            Notes / channel observations
            <textarea
              rows={3}
              maxLength={4000}
              value={body}
              onChange={(e) => setBody(e.target.value)}
              placeholder="Summarize primary observations, distributor checks, or earnings Q&A shifts..."
              className={inputClass}
            />
          </label>

          <label className="mt-2 flex flex-col gap-1 type-caption text-fg-subtle">
            Source / attribution (optional)
            <input
              type="text"
              value={sourceAttribution}
              maxLength={160}
              onChange={(e) => setSourceAttribution(e.target.value)}
              placeholder="e.g. Q3 Earnings Call Q&A transcript / Freight check"
              className={inputClass}
            />
          </label>

          {editingId === null ? (
            <label className="mt-2.5 flex items-start gap-2 type-caption text-fg-muted">
              <input
                type="checkbox"
                checked={confirmNoMnpi}
                onChange={(e) => setConfirmNoMnpi(e.target.checked)}
                className="mt-0.5 size-3.5 shrink-0 accent-mint-400"
              />
              <span>
                I confirm this note records public/personal channel observations only and contains no material
                non-public or confidential information.
              </span>
            </label>
          ) : null}

          <div className="mt-3 flex flex-wrap justify-end gap-2">
            <Button
              type="button"
              variant="ghost"
              className="h-8 px-2.5 text-2xs"
              disabled={busy}
              onClick={() => {
                resetForm();
                setComposerOpen(false);
              }}
            >
              Cancel
            </Button>
            <Button type="submit" variant="primary" busy={busy} disabled={busy} className="h-8 px-3 text-xs">
              {editingId !== null ? 'Save changes' : 'Save to vault'}
            </Button>
          </div>
        </form>
      ) : null}

      {loading && notes.length === 0 ? (
        <p className="mt-2 text-xs text-fg-subtle">Loading research notes…</p>
      ) : null}

      {!loading && notes.length === 0 ? (
        <p className="mt-2 text-xs text-fg-subtle">
          No channel checks or operational KPI notes stored for {normalizedTicker} yet.
        </p>
      ) : null}

      {notes.length > 0 ? (
        <ul className="mt-2.5 space-y-2">
          {notes.map((note) => (
            <li
              key={note.id}
              className="rounded-lg border border-line/60 bg-ink-900/50 px-3 py-2"
            >
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="flex flex-wrap items-center gap-1.5">
                  <span className="tabular text-2xs text-fg-subtle">{formatDate(note.asOfDate)}</span>
                  <span className="rounded border border-line/70 px-1 py-0.5 type-badge text-fg-subtle">
                    {categoryLabel(note.category)}
                  </span>
                  <span className={cn('rounded border px-1 py-0.5 type-badge', convictionBadgeClass(note.conviction))}>
                    {note.conviction}
                  </span>
                  <span className="text-xs font-semibold text-fg">{note.title}</span>
                </div>
                <div className="flex items-center gap-1">
                  <button
                    type="button"
                    disabled={busy}
                    onClick={() => startEdit(note)}
                    className="rounded px-1.5 py-0.5 text-2xs text-fg-subtle transition hover:bg-ink-700 hover:text-fg"
                  >
                    Edit
                  </button>
                  <button
                    type="button"
                    disabled={busy}
                    onClick={() => void handleDelete(note.id)}
                    className="rounded px-1.5 py-0.5 text-2xs text-rose-400/80 transition hover:bg-rose-400/10 hover:text-rose-400"
                  >
                    Delete
                  </button>
                </div>
              </div>
              {note.kpiSummary ? (
                <p className="mt-1 inline-block rounded border border-sky-400/30 bg-sky-400/10 px-1.5 py-0.5 text-2xs text-sky-300">
                  KPI: {note.kpiSummary}
                </p>
              ) : null}
              <p className="mt-1 whitespace-pre-wrap text-xs leading-relaxed text-fg-muted">{note.body}</p>
              {note.sourceAttribution ? (
                <p className="mt-1 text-2xs text-fg-faint">Source: {note.sourceAttribution}</p>
              ) : null}
            </li>
          ))}
        </ul>
      ) : null}
    </section>
  );
}
