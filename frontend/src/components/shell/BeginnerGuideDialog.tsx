import { keysForAction } from '../../lib/shortcuts';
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
import { TechnicalDisclosure } from '../ui/TechnicalDisclosure';

interface BeginnerGuideDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  viewMode?: ViewMode;
}

const STEPS = [
  {
    title: '1 · Pick how long you want to hold',
    body: 'Quick (today), short-term (1–3 weeks), medium (1–3 months) or long-term (a year or more). Each choice gets its own list of stocks.',
  },
  {
    title: '2 · Read the three prices',
    body: 'Every card shows the most you should pay, the price to sell for a gain, and the price to sell and cut your loss. The desk never guesses these — it computes them from real market prices.',
  },
  {
    title: '3 · Practise before you risk real money',
    body: 'Press Practise This Trade to log the plan in your practice account. It tracks what you would have made or lost, fees included, without touching a real broker.',
  },
];

const GLOSSARY = [
  {
    term: 'Cut-loss',
    meaning:
      'The price where you sell to stop a losing trade getting worse. It is set before you buy, not after.',
  },
  {
    term: 'Target',
    meaning: 'The price where the desk expects to take the profit on a trade.',
  },
  {
    term: 'Break-even stop',
    meaning:
      'Moving the cut-loss up to your buy price (plus broker fees) once the trade is safely ahead, so a winning trade does not turn into a loss.',
  },
  {
    term: 'Trailing stop',
    meaning:
      'A cut-loss that rises behind a climbing price so you can stay in an uptrend while protecting gains already made.',
  },
  {
    term: 'Board lot',
    meaning:
      'The minimum number of shares you can buy in one order on the PSE. It changes with the share price, so the desk always rounds down.',
  },
  {
    term: 'Broker fees',
    meaning:
      'What your broker and the exchange charge to buy and sell. The desk subtracts them before it calls a trade worth taking.',
  },
  {
    term: 'Watch only',
    meaning:
      'A stock the desk is tracking for context, where the potential reward after fees is too thin to risk money today.',
  },
  {
    term: 'Chance it reaches the target',
    meaning:
      'An estimate from past price behaviour, not a promise. Even a good plan loses sometimes.',
  },
  {
    term: 'Practice account',
    meaning:
      'A pretend wallet used to test the plans. No money leaves your bank and no order reaches a broker.',
  },
];

const PRO_INVARIANTS = [
  {
    title: '1 · Liquidity & universe gate',
    body: 'Discovered live from the PSE Edge company directory. Names must clear the hard PHP 5M 20D average and median turnover floor (≥ 16 of 20 sessions traded). Hard-trap disclosures are disqualified server-side.',
  },
  {
    title: '2 · Pricing, ticks & statutory fees',
    body: 'Entry, stop, and target snap to the 15-tier PSE tick grid and board-lot table. The 0.690% round-trip fee (0.295% buy + 0.395% sell under CMEPA) plus minimum commission/VAT are deducted before net R:R and EV gates; DAY plans clamp inside the PSE static band.',
  },
  {
    title: '3 · Exit & management ladder',
    body: 'Stops respect the per-horizon ATR floor. Once filled, positions ratchet to fee-paid break-even at +1R and trail at +1.5R (EMA20 for DAY/WEEK, SMA50 for MONTH/YEAR) or resolve at time-stop expiry.',
  },
  {
    title: '4 · Sizing & pod-shop governance',
    body: 'Server-computed Quarter-Kelly scaled by the edge tier, volatility/drawdown governor (NORMAL/DEFENSIVE/HALTED), 63D return-correlation haircut, and sector/heat caps.',
  },
];

/** The "how does this work" / "desk reference" sheet, reachable from the header on every screen. */
export function BeginnerGuideDialog({
  open,
  onOpenChange,
  viewMode = 'simple',
}: BeginnerGuideDialogProps) {
  const pro = viewMode === 'pro';

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      {/* Prose sheet: it stays a single readable measure even on a 2560px monitor, so it
          opts out of the ultra-wide width step the tile-heavy dialogs get. */}
      <DialogContent className="sm:w-[min(46rem,94vw)] 3xl:w-[min(54rem,88vw)]">
        <DialogStickyHeader>
          <div className="min-w-0">
            <DialogTitle className="text-lg font-semibold text-fg">
              {pro ? 'Desk reference & invariants' : 'How the PSE Signal Desk works'}
            </DialogTitle>
            <DialogDescription className="mt-1 type-body measure text-fg-muted">
              {pro
                ? 'Live-only Philippine equity research desk. The LLM ranks candidates and writes the thesis/pre-mortem; the server owns universe discovery, ticks, fees, odds, order tickets, drift, and outcome grading.'
                : 'A stock-research notebook for Philippine shares. For each name it reports the entry it would size, the target, and where its cut-loss would sit — in pesos, with broker fees already counted. It is not an adviser and does not place orders.'}
            </DialogDescription>
          </div>
          <DialogClose asChild>
            <Button variant="ghost">Close</Button>
          </DialogClose>
        </DialogStickyHeader>

        <ol className="mt-4 space-y-2">
          {(pro ? PRO_INVARIANTS : STEPS).map((step) => (
            <li key={step.title} className="rounded-xl border border-line/70 bg-ink-850/60 px-3 py-2.5">
              <p className="type-body font-semibold text-fg">{step.title}</p>
              <p className="mt-1 type-body measure text-fg-muted">{step.body}</p>
            </li>
          ))}
        </ol>

        {/* The guide teaches the map without duplicating it: the keys come from the same list the
            shortcut sheet renders, so this sentence cannot drift out of date. */}
        <p className="mt-3 type-body text-fg-muted">
          On a keyboard, <kbd className="kbd">{keysForAction('horizon-day')[0]}</kbd>–
          <kbd className="kbd">{keysForAction('horizon-year')[0]}</kbd> switch{' '}
          {pro ? 'books' : 'how long you want to hold'} and{' '}
          <kbd className="kbd">{keysForAction('run')[0]}</kbd> runs the screen. Press{' '}
          <kbd className="kbd">{keysForAction('help')[0]}</kbd> for the whole map — every shortcut also
          has a button on screen, so nothing here requires a keyboard.
        </p>

        {pro ? (
          <TechnicalDisclosure title="Plain-English glossary" className="mt-4">
            <dl className="grid gap-2 sm:grid-cols-2">
              {GLOSSARY.map((entry) => (
                <div key={entry.term}>
                  <dt className="type-body font-semibold text-mint-400">{entry.term}</dt>
                  <dd className="mt-0.5 type-body measure text-fg-muted">{entry.meaning}</dd>
                </div>
              ))}
            </dl>
          </TechnicalDisclosure>
        ) : (
          <section className="mt-4 rounded-xl border border-line/70 bg-ink-900/60 p-3">
            <h3 className="type-body font-semibold text-fg">Words you will see</h3>
            <dl className="mt-2 grid gap-2 sm:grid-cols-2">
              {GLOSSARY.map((entry) => (
                <div key={entry.term}>
                  <dt className="type-body font-semibold text-mint-400">{entry.term}</dt>
                  <dd className="mt-0.5 type-body measure text-fg-muted">{entry.meaning}</dd>
                </div>
              ))}
            </dl>
          </section>
        )}

        <section className="mt-4 rounded-xl border border-amber-400/30 bg-amber-400/5 p-3">
          <h3 className="type-body font-semibold text-amber-400">What it will not do</h3>
          <ul className="mt-1.5 space-y-1 type-body measure text-fg-muted">
            <li>· It cannot promise a profit. Every plan can lose money.</li>
            <li>· It never places an order with your broker. You stay in control.</li>
            <li>· It does not use your real savings — only the {pro ? 'paper equity' : 'practice amount'} you set.</li>
          </ul>
        </section>

        <div className="mt-4 flex flex-wrap items-center justify-between gap-2">
          <p className="text-2xs leading-relaxed text-fg-faint">
            Research tooling only, not investment advice. Prices and company filings come from live
            PSE/Yahoo Finance feeds.
          </p>
          <DialogClose asChild>
            <Button variant="primary">Got it</Button>
          </DialogClose>
        </div>
      </DialogContent>
    </Dialog>
  );
}
