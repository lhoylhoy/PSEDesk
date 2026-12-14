export type DriftStatus = 'NEW' | 'HELD' | 'UPGRADED' | 'DOWNGRADED';

export type DropCategory = 'INVALIDATED' | 'TARGET_HIT' | 'DISPLACED';

export type MarketRegime = 'BULLISH' | 'NEUTRAL' | 'BEARISH';

export type Horizon = 'DAY' | 'WEEK' | 'MONTH' | 'YEAR';

/**
 * Weinstein stage analysis on the 30-week (150D) average. STAGE_2 is the only
 * long-only zone; the desk uses the label to weight the YEAR horizon.
 */
export type WeinsteinStage = 'STAGE_1' | 'STAGE_2' | 'STAGE_3' | 'STAGE_4';

/**
 * Sector rotation quadrant computed from breadth, Weinstein stage, relative strength and
 * up/down volume. The desk only sizes long trades in LEADING / IMPROVING sectors.
 */
export type SectorQuadrant = 'LEADING' | 'IMPROVING' | 'WEAKENING' | 'LAGGING';

/** One sector's rotation card: the inputs behind the composite score, published per run. */
export interface SectorRotation {
  sector: string;
  stockCount: number;
  /** Mean 63D relative strength versus the PSEi, in percentage points. */
  avgRelativeStrength63d: number | null;
  /** Share of the sector trading above its 50D average. */
  aboveSma50Pct: number | null;
  /** Share of the sector in a Weinstein Stage 2 uptrend. */
  stage2Pct: number | null;
  /** Median up/down volume ratio; above 1.0 is accumulation. */
  avgUpDownVolumeRatio: number | null;
  /** 0–100 composite, renormalised over the inputs the sector actually reports. */
  compositeScore: number;
  quadrant: SectorQuadrant;
}

/** Trap taxonomy produced by the PSE disclosure classifier. */
export type PseTrapFlag =
  | 'NONE'
  | 'SRO_DILUTION'
  | 'TENDER_OFFER_PIN'
  | 'TRADING_HALT_RISK'
  | 'FOO_PLACEMENT_OVERHANG'
  | 'EX_DIVIDEND_DROP'
  | 'GOVERNANCE_RISK'
  | 'EARNINGS_REVERSAL';

/**
 * Server-owned actionability verdict. The desk — never the model — decides this from the
 * fee-adjusted net R:R, the calibrated win probability and the tape. WATCH_ONLY picks are
 * NO-BET research context and carry no risk-sized shares.
 */
export type EdgeVerdict = 'TRADE' | 'SMALL_SIZE' | 'WATCH_ONLY';

/** Forward-outcome ledger state graded against the OHLC sessions after a pick's run date. */
export type SignalOutcomeStatus =
  | 'OPEN'
  | 'WIN_TARGET'
  | 'LOSS_STOP'
  | 'EXPIRED_WIN'
  | 'EXPIRED_LOSS'
  /** The entry price never traded inside the horizon window: nothing was bought or sold. */
  | 'UNFILLED';

/**
 * The server-owned diagnosis of *why* a graded pick ended the way it did. It is computed
 * deterministically at resolution time, so it can be read as a lesson rather than a guess.
 * `"NONE"` means either the pick is still open or it was graded before the diagnosis existed.
 */
export type SignalOutcomeCause =
  | 'NONE'
  /** The target was touched first — the plan worked as written. */
  | 'TARGET_HIT'
  /** A ratcheted stop exited above the fee-paid break-even before the horizon. */
  | 'TRAIL_EXIT_PROFIT'
  /** The horizon closed with the position in profit; the target was never reached. */
  | 'EXPIRY_PROFIT'
  /** The stop was hit at its own price — an ordinary loss, not a tail and not a sizing error. */
  | 'STOP_BREACH'
  /** The session opened through the stop, so the fill was worse than the plan's risk. */
  | 'GAP_THROUGH_STOP'
  /** The published stop sat inside the horizon's ATR floor: noise could take it out. */
  | 'STOP_TOO_TIGHT'
  /** A rights offer / halt / tender pin was filed *after* entry — a screening miss. */
  | 'TRAP_FILED_AFTER_ENTRY'
  /** The whole sector fell over the holding window; a cluster bet rather than a broken thesis. */
  | 'SECTOR_DRAWDOWN'
  /** The horizon closed below the fee-paid break-even. */
  | 'EXPIRY_LOSS'
  /** The limit entry never traded; no position was ever held. */
  | 'UNFILLED';

/**
 * What the screen did with one name on one book's run date. Published by the funnel audit so a
 * filter can be argued with evidence: only `PICKED` rows ever become a bet.
 */
export type ScreenDisposition =
  /** Inside the candidate cap handed to the model; only survives a failed run. */
  | 'CANDIDATE'
  /** Ranked, cleared every gate, and in the published book. */
  | 'PICKED'
  /** Inside the cap, but the model did not rank it — the model's own rejection. */
  | 'CANDIDATE_NOT_PICKED'
  /** Ranked without a thesis, so the desk discarded it. */
  | 'MODEL_DISCARDED_NO_THESIS'
  /** Ranked, but the fee-adjusted reward-to-risk failed the horizon's gate. */
  | 'MODEL_DISCARDED_NET_RR'
  /** A prior plan on the same name had already touched its stop or target. */
  | 'EXCLUDED_ALREADY_RESOLVED'
  /** Below the turnover floor. */
  | 'EXCLUDED_LIQUIDITY'
  /** Carries a hard trap: rights offering, tender offer, halt risk. */
  | 'EXCLUDED_HARD_TRAP'
  /** Liquid and trap-clean, but scored outside the candidate cap the model saw. */
  | 'EXCLUDED_RANK_CAP'
  /** This book stopped the name out inside its own entry window, so re-entry waits. */
  | 'EXCLUDED_STOP_OUT_COOLDOWN';

/** Participation breadth computed across the screened universe, not the Top 10. */
export interface MarketBreadth {
  /** Null when the breadth pass had no eligible names to measure. */
  aboveSma50Pct: number | null;
  aboveSma200Pct: number | null;
  stage2Count: number;
  evaluatedStockCount: number;
}

export interface TechnicalMetrics {
  closePrice: number;
  changePct: number;
  avgTurnover20dPhp: number;
  volumeRatioVs20d: number;
  rsi14: number;
  ema20: number;
  sma50: number;
  sma200: number;
  atr14: number;
  supportLevel: number;
  resistanceLevel: number;
  /** Null when the live feed does not publish foreign-flow figures for the session. */
  netForeignTodayPhp: number | null;
  quantPreScore: number;
  /** 150D (30-week) average — Weinstein's Stage Analysis baseline. */
  sma150?: number | null;
  /** Highest close of the trailing 52 weeks. */
  week52High?: number | null;
  weinsteinStage?: WeinsteinStage | null;
  /** Session OHLC of the signal day, stored for the forward-outcome resolver. */
  openPrice?: number | null;
  highPrice?: number | null;
  lowPrice?: number | null;
  /** 63D return minus the PSEi's, in percentage points. Null without an index series. */
  relativeStrength63d?: number | null;
  /** ATR14 as a percentage of the close — the barrier geometry input. */
  atrPct?: number | null;
  /** Recent six-bar range over the 30-bar base range; below ~0.85 is a volatility coil. */
  volatilityContractionRatio?: number | null;
  /** Shrunk historical hit rate of the ATR-shaped barriers; null under 60 bars. */
  empiricalWinRate?: number | null;
  /** Cash dividends whose ex-date fell inside the trailing 365 days, per share. */
  trailingDividendPerShare?: number | null;
  /** Trailing cash yield on the close, e.g. 4.12 for 4.12%. Null when unreported. */
  trailingDividendYieldPct?: number | null;
  /** Latest ex-dividend date inside the trailing window. */
  lastExDividendDate?: string | null;
  // Institutional factor sleeve. Null means "unreported" — never zero — so the client
  // can render an em dash instead of a fake figure on older runs.
  /** Shrunk DAY-horizon hit rate of the ATR barriers. */
  empiricalWinRateDay?: number | null;
  /** Shrunk WEEK-horizon hit rate of the ATR barriers. */
  empiricalWinRateMonth?: number | null;
  /** Shrunk MONTH-horizon hit rate of the ATR barriers. */
  empiricalWinRateYear?: number | null;
  /** 20D up-volume over down-volume; above 1.0 is accumulation. */
  upDownVolumeRatio20d?: number | null;
  /** Chaikin money flow, −100…100. Positive is accumulation. */
  chaikinMoneyFlow20d?: number | null;
  /** Net 63D move over the summed absolute daily moves; 1.0 is a perfect trend. */
  trendEfficiency63d?: number | null;
  /** Beta against the PSEi over 252 sessions; > 1.2 draws a volatility budget cut. */
  beta252d?: number | null;
  /** Peak-to-trough close drawdown over 252 sessions, as a positive percentage. */
  maxDrawdown252dPct?: number | null;
  /** Half-spread as a percentage of the close, from the PSE tick table. */
  tickSpreadRatePct?: number | null;
}

/**
 * Server-computed order ticket: whole board lots the desk's own risk budget funds against
 * the current account equity, the all-in buy outlay including the PSE buy-leg fees, the
 * fee-paid peso risk/reward and the break-even stop tick. The browser only renders these.
 */
export interface OrderTicket {
  boardLotSize: number;
  shares: number;
  lots: number;
  buyOutlayPhp: number;
  netRiskPhp: number;
  netRewardPhp: number;
  breakEvenStopPrice: number;
  riskBudgetPhp: number;
  liquidityCapped: boolean;
  warnings: string[];
  // Pod-shop governor and transaction-cost analysis. Server-owned: the browser renders
  // the numbers, the desk decides them.
  /** Risk percentage actually used after the governor's multipliers. */
  effectiveRiskPct: number;
  /** 'NORMAL' | 'DEFENSIVE' | 'HALTED' | 'BLOCKED'. HALTED funds no new risk. */
  riskGovernor: string;
  /** Book drawdown at sizing time; soft/hard thresholds cut or halt the budget. */
  drawdownPct: number;
  /** Edge-tier multiplier applied to the base risk (e.g. SMALL_SIZE < 1). */
  edgeMultiplier: number;
  /** Beta/volatility multiplier applied to the base risk. */
  volatilityMultiplier: number;
  /** Drawdown multiplier applied to the base risk (soft threshold only). */
  drawdownMultiplier: number;
  /** Round-trip slippage assumption as a percentage of the price. */
  slippageRatePct: number;
  estimatedSlippagePhp: number;
  /** Net risk with both entry and exit slippage paid. */
  netRiskAfterSlippagePhp: number;
  /** Net reward with both entry and exit slippage paid. */
  netRewardAfterSlippagePhp: number;
  /** Order size as a percentage of the 20D average daily value traded. */
  advParticipationPct: number;
  /** 'LIQUID_MARKETABLE' | 'THIN_LIMIT_ONLY' | ... — how to work the order. */
  executionGuidance: string;
}

export interface StockDisclosure {
  date: string;
  headline: string;
  category: string;
  source: string;
  /** Disclosure/trap classification; hard traps disqualify a name server-side. */
  trapFlag?: PseTrapFlag | string;
}

/** Traffic-light call the desk computes from five deterministic pillars. */
export type MarketCall = 'RIDE_THE_WAVE' | 'BE_SELECTIVE' | 'STAY_IN_CASH';

/** Direction read behind the call: the 10–90 score's own label. */
export type MarketDirection = 'UPTREND' | 'SIDEWAYS' | 'DOWNTREND';

/** How many pillars reported and agreed. Never a model's self-assessment. */
export type MarketConfidence = 'HIGH' | 'MODERATE' | 'CAUTIOUS';

/** The plain-language market hero: call, score, reasons and the rotation behind it. */
export interface MarketDirectionForecast {
  call: MarketCall | string;
  direction: MarketDirection | string;
  /** 10 (deeply bearish) to 90 (strongly bullish); 50 is neutral. */
  bullishScore: number;
  confidence: MarketConfidence | string;
  headline: string;
  actionSummary: string;
  /** Plain reasons, at most four. Unreported dials are omitted, never shown as 0. */
  reasons: string[];
  leadingSectors: string[];
  laggingSectors: string[];
}

/** Where the mark sits versus the plan's own entry band. */
export type EntryTimingStatus =
  | 'READY_NOW'
  | 'NEAR_ENTRY'
  | 'EXTENDED_WAIT_PULLBACK'
  | 'BROKEN_BELOW_STOP'
  | 'WAIT_WATCH_ONLY';

/** The four-step exit roadmap for one pick, every price a tradeable PSE tick. */
export interface WaveTradePlan {
  idealBuyPrice: number;
  cutLossPrice: number;
  breakEvenStopPrice: number;
  targetPrice: number;
  maxChasePrice: number;
  lockBreakEvenTriggerPrice: number;
  trailWaveTriggerPrice: number;
  /** Tick-floored EMA20 when it protects a gain; null when no trail applies. */
  trailStopPrice: number | null;
  entryStatus: EntryTimingStatus | string;
  maxHoldTradingDays: number;
}

/** The desk's own graded record for this horizon. */
export interface TrustPulse {
  horizon: Horizon | string;
  totalPicks: number;
  resolvedCount: number;
  openCount: number;
  winRate: number;
  expectancyR: number;
  profitFactor: number;
  isCalibrated: boolean;
}

export interface StockFundamentals {
  asOfDate: string;
  marketCapPhp: number | null;
  outstandingShares: number | null;
  freeFloatPct: number | null;
  foreignOwnershipLimitPct: number | null;
  reportingCurrency: string;
  annualPeriodEnd: string | null;
  quarterlyPeriodEnd: string | null;
  ttmEpsPhp: number | null;
  bookValuePerSharePhp: number | null;
  peRatio: number | null;
  pbRatio: number | null;
  roePct: number | null;
  netMarginPct: number | null;
  liabilitiesToEquity: number | null;
  revenueGrowthYoYPct: number | null;
  netIncomeGrowthYoYPct: number | null;
}

export interface InsiderTransactionItem {
  announcedDate: string;
  transactionDate: string | null;
  insiderName: string;
  insiderRole: string;
  direction: 'ACQUIRED' | 'DISPOSED' | string;
  shares: number;
  pricePerSharePhp: number | null;
  totalValuePhp: number | null;
  ownershipForm: string;
}

export interface InsiderActivitySummary {
  netBuyPhp30d: number;
  netBuyPhp90d: number;
  buyCount30d: number;
  sellCount30d: number;
  distinctBuyers30d: number;
  distinctSellers30d: number;
  signal: 'NET_BUYING' | 'NET_SELLING' | 'MIXED' | 'NONE' | string;
  recentTransactions: InsiderTransactionItem[];
}

export interface ForeignFlowStreak {
  todayPhp: number | null;
  cumulative5dPhp: number;
  cumulative20dPhp: number;
  consecutiveDays: number;
  sessionsReported20d: number;
  flowPctOfTurnover20d: number | null;
}

export interface MacroCalendarEvent {
  id: number;
  eventDate: string;
  category: string;
  title: string;
  impact: 'HIGH' | 'MEDIUM' | string;
  daysUntil: number;
  notes: string;
  source: string;
}

export interface CreateMacroCalendarEventRequest {
  eventDate: string;
  category: string;
  title: string;
  impact: 'HIGH' | 'MEDIUM';
  notes?: string;
}

export interface SignalItem {
  rank: number;
  ticker: string;
  companyName: string;
  sector: string;
  driftStatus: DriftStatus;
  previousRank: number | null;
  convictionScore: number;
  entryPrice: number;
  stopLoss: number;
  targetPrice: number;
  riskRewardRatio: number;
  thesis: string;
  deviationReason: string;
  metrics: TechnicalMetrics | null;
  disclosures: StockDisclosure[];
  /** PSE board lot for the entry price band (15-tier table). */
  boardLotSize?: number;
  /** Board lots the position budget actually funds, rounded down. */
  boardLotShares?: number;
  /** Knowledge-base references the model cited, verified server-side. */
  citations?: string[];
  /** Deduped, non-NONE trap flags across this session's disclosures. */
  trapFlags?: string[];
  /** Fee-adjusted reward-to-risk: a gross 2.00 with a 5% stop is about 1.63 net after the 0.690% round trip. */
  netRiskRewardRatio: number;
  /**
   * Server-owned probability that a *filled* pick ends **profitable after fees** under the desk's
   * own exit ladder (target hit, break-even/trail exit or expiry above the fee-paid break-even),
   * clamped [0.05, 0.95]. Never model-authored, and never "probability the target is touched" —
   * that narrower event is a separate diagnostic series.
   */
  winProbability: number;
  /** Win rate at which this plan's expected value is zero after the 0.690% round trip. */
  breakEvenWinRate: number;
  /** Expected value in R: winProbability × net R:R − (1 − winProbability). */
  expectedValueR: number;
  /** Quarter-Kelly fraction of the model bankroll the plan earns, 0 when EV ≤ 0. */
  quarterKellyFraction: number;
  edgeVerdict: EdgeVerdict;
  /** Pre-mortem: the specific tape action that invalidates the thesis. */
  bearCase: string;
  /** Forward-outcome ledger state; OPEN until the resolver grades the pick. */
  outcomeStatus: SignalOutcomeStatus;
  outcomeDate: string | null;
  outcomeExitPrice: number | null;
  /** Realized result in R after the round-trip fee, null while the pick is open. */
  realizedNetR: number | null;
  barsHeld: number | null;
  /**
   * Why the pick ended the way it did, decided by the resolver — `"NONE"` while it is open and on
   * rows graded before the diagnosis existed.
   */
  outcomeCause?: SignalOutcomeCause | string;
  /** Server-derived reason when `edgeVerdict === 'WATCH_ONLY'` (cash preservation, noise floor, etc.). */
  verdictReason?: string | null;
  /** Server-sized order ticket for this pick, null when the account has no equity. */
  orderTicket?: OrderTicket | null;
  /** The four-step exit roadmap; null on runs persisted before it existed. */
  wavePlan?: WaveTradePlan | null;
  /** The deterministic screen score for this candidate on the run date. */
  quantPreScore?: number;
  /** Position in the quant table the model was shown, null before provenance tracking. */
  quantRank?: number | null;
  /** Corporate fundamentals and share structure parsed from PSE Edge. */
  fundamentals?: StockFundamentals | null;
  /** Point-in-time Form 13-1 insider shareholdings summary. */
  insiders?: InsiderActivitySummary | null;
  /** Trailing 5D/20D DQR foreign-flow accumulation/distribution streak. */
  foreignFlowStreak?: ForeignFlowStreak | null;
  /** Point-in-time Ticker Research Vault summary (channel checks, KPIs, management calls). */
  researchNotes?: TickerResearchNoteSummary | null;
}

export interface SignalDrop {
  ticker: string;
  companyName: string;
  previousRank: number | null;
  dropCategory: DropCategory;
  reason: string;
}

export interface SignalRun {
  id: number;
  runDate: string;
  horizon: Horizon;
  createdAtUtc: string;
  items: SignalItem[];
  drops: SignalDrop[];
  /** Cash the desk wants held after funding the actionable picks, 0–100. */
  recommendedCashPct: number;
  tradeCount: number;
  smallSizeCount: number;
  watchOnlyCount: number;
  breadth: MarketBreadth | null;
  /** How the book was generated: model, prompt fingerprint, sampling settings, cost. */
  modelProvenance?: ModelProvenance | null;
  /** Session-level data completeness warnings (e.g. proxy PSEi, unreported DQR flow, zero disclosures). */
  dataQualityWarnings?: string[] | null;
  /**
   * True when the server answered from the book it already had stored for that session instead
   * of spending another model call. Only `run-now` sets it; the terminal says so in the notice.
   */
  reused?: boolean;
}

/**
 * Audit provenance for one run. Rendered (if at all) as a quiet caption, never as advice:
 * it says which model produced the list and what the call cost.
 */
export interface ModelProvenance {
  engine: string;
  model: string;
  /** SHA-256 of the system + user prompt; equal hashes mean comparable runs. */
  promptHash: string;
  temperature: number;
  seed: number | null;
  retryCount: number;
  latencyMs: number;
  promptTokens: number | null;
  completionTokens: number | null;
  promptCharacters: number;
  schemaConstrained: boolean;
  fastExtractionApplied: boolean;
  /** Session batch provenance: the four books of one model call share this id (null = per-book). */
  promptBatchId?: string | null;
  /** How many horizons that one call priced; 1 means the book was asked for on its own. */
  promptBatchSize?: number;
}

export interface RegimeSnapshot {
  tradeDate: string;
  pseiClose: number;
  pseiSma50: number;
  pseiSma200: number;
  sma50Status: 'ABOVE' | 'BELOW';
  sma200Status: 'ABOVE' | 'BELOW';
  /** Null when the live feed does not publish a net foreign figure for the session. */
  netForeignFlowPhp: number | null;
  usdPhp: number;
  regime: MarketRegime;
  regimeNote: string;
  /** Universe breadth measured on the same session; null on snapshots predating it. */
  breadthAboveSma50Pct: number | null;
  breadthAboveSma200Pct: number | null;
  stage2Count: number | null;
  evaluatedStockCount: number | null;
  // Macro / FX / rotation dials. Null on snapshots stored before the money-manager layer.
  /** 50D average of USD/PHP — the FX trend line for foreign-flow context. */
  usdPhpSma50: number | null;
  /** 20D change in USD/PHP, in percent. Positive is peso weakness. */
  usdPhpChange20dPct: number | null;
  /** 20D realized volatility of the PSEi close, annualised percent. */
  pseiRealizedVol20dPct: number | null;
  /** Sector rotation cards, ordered best composite first. */
  sectorRotation: SectorRotation[] | null;
  // Cross-asset macro dials (Yahoo Finance ^TNX, BZ=F, EPHE). Null means the feed did not
  // publish a usable print, so the tile must render an em dash rather than a zero.
  /** US 10-year Treasury yield, in percent (e.g. 4.185 for 4.185%). */
  us10YClosePct: number | null;
  /** 20-session change in the US 10-year yield, in basis points. */
  us10YChange20dBps: number | null;
  /** Brent crude front-month close, USD per barrel. */
  brentUsd: number | null;
  /** 20-session change in Brent, percent. */
  brentChange20dPct: number | null;
  /** EPHE (MSCI Philippines ETF) close, USD. */
  epheCloseUsd: number | null;
  /** 20-session change in EPHE, percent. */
  epheChange20dPct: number | null;
  /** Where net foreign flow came from: pse-dqr-live, pse-dqr-upload, or null if unreported. */
  foreignFlowSource: string | null;
  /** The traffic light derived from this session plus today's run. */
  directionForecast?: MarketDirectionForecast | null;
  // Expanded Tier 5 global liquidity & Tier 3 PH sector commodity proxies.
  dxyClose?: number | null;
  dxyChange20dPct?: number | null;
  vixClose?: number | null;
  vixChange20dPct?: number | null;
  us3MYieldPct?: number | null;
  us10Y3MSpreadBps?: number | null;
  embCloseUsd?: number | null;
  embChange20dPct?: number | null;
  goldUsd?: number | null;
  goldChange20dPct?: number | null;
  copperUsd?: number | null;
  copperChange20dPct?: number | null;
  upcomingMacroEvents?: MacroCalendarEvent[] | null;
}

/** Result of applying an uploaded official PSE Daily Quotation Report onto a stored session. */
export interface QuotationReportImportResult {
  tradeDate: string;
  source: string;
  marketNetForeignFlowPhp: number | null;
  matchedTickerCount: number;
  updatedMetricCount: number;
  suspendedTickers: string[];
}

export interface DateOption {
  date: string;
  hasMarketSnapshot: boolean;
  hasSignalRun: boolean;
}

export interface LatestSignalsResponse {
  run: SignalRun | null;
  regime: RegimeSnapshot | null;
  dates: DateOption[];
  droppedFromYesterday: SignalDrop[];
  /** The desk's own report card for this horizon; null when the ledger is unreadable. */
  trustPulse?: TrustPulse | null;
}

/** One tracked PSE name from `GET /api/research/catalog`. Metadata only — never a price. */
export interface CatalogStock {
  ticker: string;
  companyName: string;
  sector: string;
}

export interface TickerHistoryPoint {
  runDate: string;
  rank: number;
  driftStatus: DriftStatus;
  previousRank: number | null;
  convictionScore: number;
  entryPrice: number;
  stopLoss: number;
  targetPrice: number;
  riskRewardRatio: number;
  netRiskRewardRatio: number;
  winProbability: number;
  expectedValueR: number;
  edgeVerdict: EdgeVerdict;
  outcomeStatus: SignalOutcomeStatus;
  realizedNetR: number | null;
}

export interface TickerHistory {
  ticker: string;
  companyName: string;
  sector: string;
  points: TickerHistoryPoint[];
}

/** One indexed knowledge-base document (built-in playbook or uploaded research document). */
export interface KnowledgeDocument {
  id: number;
  slug: string;
  title: string;
  /** 'builtin' for the shipped Markdown playbooks, 'upload' for user files. */
  source: string;
  sourcePath: string;
  horizons: string[];
  categories: string[];
  isMandatory: boolean;
  chunkCount: number;
  embeddedChunkCount: number;
  contentHash: string;
  updatedAtUtc: string;
  /** Optional PSE tickers when scoped to specific names (e.g. ICT, BDO). */
  tickers?: string[];
}

/** Telemetry returned by a knowledge-base (re)index pass. */
export interface KnowledgeIngestionResult {
  documentsIndexed: number;
  documentsUpdated: number;
  documentsSkipped: number;
  chunksIndexed: number;
  chunksEmbedded: number;
  embeddingModel: string;
}

/** Multipart payload for a trading-book upload. */
export interface KnowledgeUploadInput {
  file: File;
  title?: string;
  horizons: string[];
  categories: string[];
  tickers?: string[];
  /**
   * The uploader's attestation that they hold the rights to index the document, that it holds no
   * personal or material non-public information, and that its retrieved passages go to the
   * configured cloud LLM. The API answers 400 without it.
   */
  confirmRightsAndCloudProcessing: boolean;
}

/** One probability bucket of the calibration table: what the desk predicted vs what happened. */
export interface CalibrationBucket {
  /** Human label for the bucket's predicted-probability range, e.g. "40–50%". */
  label: string;
  predictedWinPct: number;
  actualWinPct: number;
  sampleCount: number;
  /**
   * 95% Wilson interval around `actualWinPct`. With the ledger's sample sizes the band is usually
   * wider than the gap being claimed, so the table prints it instead of pretending to a point.
   */
  lowerBoundPct?: number;
  upperBoundPct?: number;
}

/** Realized performance split by the server-owned actionability verdict. */
export interface VerdictBreakdown {
  verdict: EdgeVerdict | string;
  count: number;
  resolvedCount: number;
  winRate: number;
  averageRealizedNetR: number;
  totalRealizedNetR: number;
  /** Brier score of this verdict's own forecasts; 0 when none of them carried a probability. */
  brierScore: number;
}

/** One graded pick from the forward-outcome ledger. */
export interface ResolvedSignal {
  ticker: string;
  runDate: string;
  horizon: Horizon;
  edgeVerdict: EdgeVerdict | string;
  winProbability: number;
  expectedValueR: number;
  outcomeStatus: SignalOutcomeStatus | string;
  outcomeDate: string | null;
  entryPrice: number;
  stopLoss: number;
  targetPrice: number;
  outcomeExitPrice: number | null;
  realizedNetR: number | null;
  barsHeld: number | null;
  /** Server-owned diagnosis of how the pick ended; `"NONE"` on rows graded before it existed. */
  outcomeCause?: SignalOutcomeCause | string;
}

/** Forward-outcome scorecard for one horizon — the desk grading itself. */
export interface SignalScorecard {
  horizon: Horizon | string;
  totalPicks: number;
  resolvedCount: number;
  openCount: number;
  winRate: number;
  averageRealizedNetR: number;
  expectancyR: number;
  profitFactor: number;
  brierScore: number;
  calibration: CalibrationBucket[];
  verdicts: VerdictBreakdown[];
  recentResolved: ResolvedSignal[];
  /** Model-versus-screen ranking read; null until a graded run stores a quant rank. */
  rankingQuality?: RankingQuality | null;
  /**
   * The record of the picks the desk actually endorsed. Every headline KPI above counts all picks,
   * including the WATCH_ONLY rows the desk told you to skip, so this is the only block that answers
   * "does following the desk make money". Null until at least one endorsed pick resolves.
   */
  actionableRecord?: ActionableRecord | null;
  /** Does the printed probability mean what it says? Null when no graded pick carried one. */
  reliability?: ForecastReliability | null;
  /**
   * What actually ended each graded pick, worst total realized R first. Empty until picks resolve
   * with the diagnosis attached, so a pre-existing book shows nothing rather than a guess.
   */
  outcomeCauses?: OutcomeCauseBreakdown[] | null;
  /**
   * The pricing-rule version this book was priced under. A scorecard only grades picks stamped with
   * the version that prices today's book, so this is the label the record belongs to.
   */
  pricingRuleVersion?: string;
  /**
   * Stored picks priced under an older rule set. They stay in the ledger and in the all-picks
   * headline, but they are history, not evidence for the current rules.
   */
  legacyPricingPickCount?: number;
}

/**
 * The screening funnel, published: every name the screen evaluated — including the ones it refused
 * — graded in R with the same ladder a pick is graded with. A control group, never a track record:
 * nothing here enters `SignalScorecard`, the Brier score, the calibration offset or the verdict
 * counts, because a refused name is not a bet the desk held.
 */
export interface SignalFunnelAudit {
  horizon: Horizon | string;
  runCount: number;
  totalEvaluated: number;
  /** Names that carried a reference ATR plan on the run date, so they could be graded at all. */
  totalWithReferencePlan: number;
  totalGraded: number;
  /** Still inside their holding window; they carry no realized R yet. */
  totalOpen: number;
  /** The desk's own buys — the only cohort the scorecard headline also counts. */
  pickedCohort: FunnelCohortMetrics;
  /** Ranked by the model and inside the cap, but not bought. The cohort a ranking must beat. */
  candidateNotPickedCohort: FunnelCohortMetrics;
  /** Refused by the screen itself: liquidity, hard trap, the candidate cap, an already-resolved plan. */
  excludedCohort: FunnelCohortMetrics;
  /** Every disposition that actually held a name, in enum order. */
  byDisposition: FunnelDispositionSummary[];
  /** The same names banded by turnover, so the PHP 5,000,000 floor can be re-tested. */
  liquidityFloorSensitivity: LiquidityBucketAudit[];
  /** The refused names that would have lost the most, worst first. */
  biggestAvoidedLosses: FunnelHighlight[];
  /** The refused names that would have paid the most, best first. */
  biggestMissedWinners: FunnelHighlight[];
}

/** One cohort of the funnel measured in R. An unfilled limit is counted, never scored. */
export interface FunnelCohortMetrics {
  evaluatedCount: number;
  gradedCount: number;
  unfilledCount: number;
  winRate: number;
  averageRealizedNetR: number;
  totalRealizedNetR: number;
}

/** One `ScreenDisposition` summarized, with the reasons that most often put a name there. */
export interface FunnelDispositionSummary {
  disposition: ScreenDisposition | string;
  evaluatedCount: number;
  withPlanCount: number;
  gradedCount: number;
  openCount: number;
  unfilledCount: number;
  winRate: number;
  averageRealizedNetR: number;
  totalRealizedNetR: number;
  avgPreScore: number;
  /** Up to three distinct server-written refusal reasons, commonest first. */
  topReasons: string[];
}

/** The names whose turnover sat in one band of the floor. */
export interface LiquidityBucketAudit {
  bucketLabel: string;
  evaluatedCount: number;
  gradedCount: number;
  winRate: number;
  averageRealizedNetR: number;
}

/** One refused name, with the reference plan's own graded outcome. */
export interface FunnelHighlight {
  ticker: string;
  runDate: string;
  disposition: ScreenDisposition | string;
  reason: string;
  quantPreScore: number;
  quantRank: number | null;
  realizedNetR: number | null;
  outcomeStatus: SignalOutcomeStatus | string;
  outcomeCause: SignalOutcomeCause | string;
}

/**
 * The calibration read on the event the published probability actually names: profitable after
 * fees, not "target touched". `targetBrierScore` grades the same forecasts against the narrower
 * barrier event on the picks a barrier decided, so the gap between the two scores is the size of
 * the desk's managed-exit record.
 */
export interface ForecastReliability {
  forecastedCount: number;
  profitBrierScore: number;
  barrierResolvedCount: number;
  /** Null when no graded pick was decided by a barrier.
   * 0.25 is a permanent coin flip; below that the forecast carries information. */
  targetBrierScore: number | null;
  /** Sample-weighted |predicted − realized| across the five buckets, in probability points. */
  expectedCalibrationErrorPct: number;
  realizedWinRate: number;
  /** 95% Wilson band around `realizedWinRate`; at these sample sizes it is usually wide. */
  realizedWinRateLowerBoundPct: number;
  realizedWinRateUpperBoundPct: number;
  /** Share of wins that never reached the target — the managed-exit share of the record. */
  managedExitSharePct: number;
}

/** One row of the "what actually kills this book" table. */
export interface OutcomeCauseBreakdown {
  cause: SignalOutcomeCause | string;
  count: number;
  gradedCount: number;
  averageRealizedNetR: number;
  totalRealizedNetR: number;
}

/** Endorsed picks only — `TRADE` plus `SMALL_SIZE`, never `WATCH_ONLY`. */
export interface ActionableRecord {
  picks: number;
  resolvedCount: number;
  winRate: number;
  averageRealizedNetR: number;
  totalRealizedNetR: number;
  profitFactor: number;
  forecastedCount: number;
  brierScore: number;
  /** Different companies across every endorsed pick — the same name in four books is one idea. */
  distinctTickers?: number;
  /** Different companies across the graded endorsed rows, so repetition is not read as sample size. */
  distinctResolvedTickers?: number;
  /**
   * Distinct ticker-session pairs across every endorsed pick: a name reprinted on two sessions is
   * two decisions, the same name twice on one session is one. This is the independent-bet count the
   * sample-size gate reads, because a ticker is not a trial.
   */
  distinctTickerSessions?: number;
  /** The same count over the graded endorsed rows. */
  distinctResolvedTickerSessions?: number;
  /** Calibration error over the endorsed forecasts only, in probability points. */
  expectedCalibrationErrorPct?: number;
}

/**
 * Did the model's order beat the deterministic screen? Spearman compares the model's order with
 * the quant order among the picks it made; the top-three blocks compare realized results.
 */
export interface RankingQuality {
  runsMeasured: number;
  picksWithQuantRank: number;
  meanSpearmanRho: number | null;
  modelTop3Resolved: number;
  modelTop3WinRate: number;
  modelTop3AverageRealizedNetR: number;
  quantTop3Resolved: number;
  quantTop3WinRate: number;
  quantTop3AverageRealizedNetR: number;
}

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
}

/** ATR-anchored, tick-valid plan for an on-demand research name. */
export interface ResearchPlan {
  entryPrice: number;
  stopLoss: number;
  targetPrice: number;
  riskRewardRatio: number;
  netRiskRewardRatio: number;
  atrStopDistance: number;
  atrTargetDistance: number;
}

/**
 * On-demand single-ticker research. Every level, probability, verdict and size is computed
 * server-side from the live OHLCV series; only the optional AI thesis is prose.
 */
export interface TickerResearch {
  ticker: string;
  companyName: string;
  sector: string;
  horizon: Horizon | string;
  asOfDate: string;
  inCatalog: boolean;
  passesLiquidityFloor: boolean;
  avgTurnover20dPhp: number;
  metrics: TechnicalMetrics | null;
  trapFlags: string[];
  disclosures: StockDisclosure[];
  plan: ResearchPlan;
  winProbability: number;
  breakEvenWinRate: number;
  expectedValueR: number;
  quarterKellyFraction: number;
  edgeVerdict: EdgeVerdict | string;
  bearCase: string;
  orderTicket: OrderTicket | null;
  dataSource: string;
  aiThesis: string | null;
  /** The same four-step roadmap the daily list prints for this name. */
  wavePlan?: WaveTradePlan | null;
  /** The "reader already holds it" answer; null unless an average cost was supplied. */
  positionAdvice?: PositionAdvice | null;
  fundamentals?: StockFundamentals | null;
  insiders?: InsiderActivitySummary | null;
  foreignFlowStreak?: ForeignFlowStreak | null;
  researchNotes?: TickerResearchNoteSummary | null;
}

export type ResearchNoteCategory =
  | 'CHANNEL_CHECK'
  | 'EARNINGS_QA'
  | 'MANAGEMENT_CALL'
  | 'OPERATIONAL_KPI'
  | 'THESIS_MEMO';

export type ResearchNoteConviction = 'BULLISH' | 'NEUTRAL' | 'BEARISH';

export interface TickerResearchNote {
  id: number;
  ticker: string;
  asOfDate: string;
  category: ResearchNoteCategory | string;
  conviction: ResearchNoteConviction | string;
  title: string;
  body: string;
  kpiSummary: string | null;
  sourceAttribution: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface TickerResearchNoteSummary {
  totalNotes: number;
  bullishCount: number;
  bearishCount: number;
  neutralCount: number;
  recentNotes: TickerResearchNote[];
}

export interface CreateTickerResearchNoteInput {
  ticker: string;
  asOfDate: string;
  category: ResearchNoteCategory;
  conviction: ResearchNoteConviction;
  title: string;
  body: string;
  kpiSummary?: string | null;
  sourceAttribution?: string | null;
  confirmNoMnpi: boolean;
}

export interface UpdateTickerResearchNoteInput {
  asOfDate: string;
  category: ResearchNoteCategory;
  conviction: ResearchNoteConviction;
  title: string;
  body: string;
  kpiSummary?: string | null;
  sourceAttribution?: string | null;
}

export interface SectorMedianComps {
  sector: string;
  stockCount: number;
  sectorQuadrant: string | null;
  medianPeRatio: number | null;
  medianPbRatio: number | null;
  medianRoePct: number | null;
  medianDividendYieldPct: number | null;
  medianRs63dPct: number | null;
  medianAvgTurnover20dPhp: number | null;
}

export interface ScreenerStockRow {
  ticker: string;
  companyName: string;
  sector: string;
  sectorQuadrant: string | null;
  closePrice: number;
  changePct: number;
  avgTurnover20dPhp: number;
  passesLiquidityFloor: boolean;
  latestRank: number | null;
  peRatio: number | null;
  pbRatio: number | null;
  peVsSectorMedianPct: number | null;
  pbVsSectorMedianPct: number | null;
  relativeValuationTag: 'DISCOUNT' | 'INLINE' | 'PREMIUM' | 'UNREPORTED' | string;
  roePct: number | null;
  netMarginPct: number | null;
  revenueGrowthYoYPct: number | null;
  netIncomeGrowthYoYPct: number | null;
  liabilitiesToEquity: number | null;
  marketCapPhp: number | null;
  freeFloatPct: number | null;
  trailingDividendYieldPct: number | null;
  reportingCurrency: string | null;
  relativeStrength63d: number | null;
  weinsteinStage: string | null;
  rsi14: number;
  volatilityContractionRatio: number | null;
  chaikinMoneyFlow20d: number | null;
  upDownVolumeRatio20d: number | null;
  beta252d: number | null;
  maxDrawdown252dPct: number | null;
  insiderNetValue30dPhp: number | null;
  insiderNetValue90dPhp: number | null;
  insiderSignal: string;
  foreignNet5dPhp: number | null;
  foreignNet20dPhp: number | null;
  foreignConsecutiveDays: number | null;
  researchNoteCount: number;
  latestNoteConviction: string | null;
  trapFlags: string[];
}

export interface ScreenerUniverseResponse {
  asOfDate: string | null;
  horizon: Horizon | string;
  foreignFlowSource: string | null;
  availableDates: string[];
  sectors: string[];
  sectorMedians: SectorMedianComps[];
  rows: ScreenerStockRow[];
}

/** The exit instruction for a position the reader already owns. */
export type PositionAdviceAction =
  | 'HOLD'
  | 'STOP_BREACHED'
  | 'TARGET_REACHED'
  | 'MOVE_STOP_TO_BREAKEVEN'
  | 'TRAIL_STOP_EMA20'
  | 'TRAIL_STOP_SMA50';

/** Server-computed answer to "what do I do with the shares I already hold?". */
export interface PositionAdvice {
  ticker: string;
  averageCost: number;
  currentPrice: number;
  shares: number;
  breakEvenPrice: number;
  suggestedStopPrice: number;
  suggestedTargetPrice: number;
  /** Fee-paid return from average cost to the current price, in percent. */
  netReturnPct: number;
  /** Fee-paid peso result; null when no share count was supplied. */
  unrealizedNetPnlPhp: number | null;
  unrealizedR: number;
  action: PositionAdviceAction | string;
  headline: string;
  explanation: string;
  /** Whole board lots on both legs; 0 when no legal half-trim exists. */
  recommendedTrimShares: number;
}

/** One simulated round trip from the causal walk-forward replayer. */
export interface BacktestTrade {
  ticker: string;
  entryDate: string;
  entryPrice: number;
  exitDate: string;
  exitPrice: number;
  shares: number;
  netPnlPhp: number;
  netR: number;
  /** `BREAKEVEN` and `TRAIL_EMA20` are the ladder exits: the ratcheted stop filled, not the first one. */
  exitReason: 'STOP' | 'TARGET' | 'TIME' | 'BREAKEVEN' | 'TRAIL_EMA20' | string;
  barsHeld: number;
  /** Tick-spread and impact this clip paid on both legs, in pesos; already inside `netPnlPhp`. */
  slippagePhp?: number;
}

export interface BacktestEquityPoint {
  date: string;
  equityPhp: number;
  drawdownPct: number;
  /** Same starting capital held in PSEI.PS from the first replayed session; null without index bars. */
  benchmarkEquityPhp?: number | null;
}

/** What the horizon's own rules actually compounded on the real tape, fees paid. */
export interface BacktestResult {
  horizon: Horizon | string;
  startDate: string;
  endDate: string;
  startingCapitalPhp: number;
  endingEquityPhp: number;
  netReturnPct: number;
  maxDrawdownPct: number;
  totalTrades: number;
  winRate: number;
  expectancyR: number;
  profitFactor: number;
  totalFeesPaidPhp: number;
  sessionsEvaluated: number;
  equityCurve: BacktestEquityPoint[];
  trades: BacktestTrade[];
  // Benchmark and risk-adjusted return, all server-owned. Optional because the API appends
  // them: a client that predates the alpha proof still reads a replay.
  /** Return of buying and holding the PSE index over the same window, in percent. */
  benchmarkReturnPct?: number | null;
  /** Slippage-adjusted net return minus the index's — the desk pays friction, the index does not. */
  excessReturnPct?: number | null;
  /** Compound annual growth rate of the replayed curve, in percent. */
  cagrPct?: number;
  /** Annualised Sharpe of the daily curve returns (risk-free 0); null under 20 sessions. */
  annualizedSharpeRatio?: number | null;
  /** CAGR divided by max drawdown; null when the replay never drew down. */
  calmarRatio?: number | null;
  /** Tick-spread and market-impact estimate charged across every round trip, in pesos. */
  totalSlippagePhp?: number;
  /** The net return with slippage deducted as well as the fees, in percent. */
  netReturnAfterSlippagePct?: number;
}

/**
 * How the desk's own self-trained money manager stands for one horizon. `UNTRAINED` means no
 * fit exists yet; `PRIOR_FALLBACK` means a fit was rejected out of sample, so the deterministic
 * prior still prices every pick; only `LEARNED` may tilt the odds.
 */
export type TrainedModelStatus = 'UNTRAINED' | 'LEARNED' | 'PRIOR_FALLBACK';

/** One learned factor, ranked by how much one standard deviation of it moves the odds. */
export interface LearnedFactorWeight {
  feature: string;
  label: string;
  weight: number;
  normalizedImpactPct: number;
  direction: string;
}

/** The held-out report card on the horizon's logistic model. */
export interface TrainedModelSummary {
  horizon: Horizon | string;
  status: TrainedModelStatus | string;
  isActive: boolean;
  trainedAtUtc: string | null;
  trainStartDate: string | null;
  trainEndDate: string | null;
  validationStartDate: string | null;
  validationEndDate: string | null;
  trainSampleCount: number;
  validationSampleCount: number;
  embargoBars: number;
  baselineBrierScore: number;
  trainedBrierScore: number;
  brierImprovementPct: number;
  baselineLogLoss: number;
  trainedLogLoss: number;
  validationWinRate: number;
  validationExpectancyR: number;
  validationProfitFactor: number;
  /** Learned fraction of full Kelly in [0.15, 0.35]; 0.25 leaves Quarter-Kelly untouched. */
  optimalKellyFractionMultiplier: number;
  weights: LearnedFactorWeight[];
  summary: string;
  expectedCalibrationError?: number | null;
  policyExpectancyR?: number | null;
  validationFoldCount?: number;
}

/** One sector's realized record in the desk's own forward ledger. */
export interface SectorMemory {
  sector: string;
  samples: number;
  winRate: number;
  averageRealizedNetR: number;
}

/** One resolved stop-out, kept as a post-mortem line for the prompt and the terminal. */
export interface LossPostMortem {
  ticker: string;
  runDate: string;
  entryPrice: number;
  stopLoss: number;
  realizedNetR: number;
  barsHeld: number;
  thesis?: string | null;
  bearCase?: string | null;
}

/** One resolved winner, kept as a positive-feedback anchor for the prompt. */
export interface WinPostMortem {
  ticker: string;
  runDate: string;
  entryPrice: number;
  exitPrice: number;
  realizedNetR: number;
  barsHeld: number;
  outcomeStatus: string;
  thesis?: string | null;
}

/** The desk's memory of its own results, computed from the stored ledger only. */
export interface DeskMemorySummary {
  horizon: Horizon | string;
  resolvedCount: number;
  winRate: number;
  expectancyR: number;
  brierScore: number;
  calibrationBiasPct: number;
  bestSectors: SectorMemory[];
  worstSectors: SectorMemory[];
  topFactors: LearnedFactorWeight[];
  recentStopOuts: LossPostMortem[];
  recentWinners?: WinPostMortem[];
}

export interface PromptEvalCohortSummary {
  totalPicks: number;
  filledPicks: number;
  unfilledPicks: number;
  fillRate: number;
  winRate: number;
  meanRealizedNetR: number;
  profitFactor: number;
  brierScore: number;
  top3Resolved: number;
  top3WinRate: number;
  top3MeanRealizedNetR: number;
}

export interface PromptEvalSession {
  tradeDate: string;
  regime: string;
  candidateCount: number;
  llmPickCount: number;
  quantPickCount: number;
  spearmanRho: number | null;
  llmMeanRealizedNetR: number;
  quantMeanRealizedNetR: number;
  latencyMs: number;
  promptTokens: number | null;
  completionTokens: number | null;
  /** Names the veto arm held: the screen's ranking restricted to the model's endorsements. */
  vetoPickCount: number;
  /** Names the model struck off the screen's own top ten this session. */
  vetoedCount: number;
}

/**
 * What the model did to the screen's own top ten, graded. `vetoPrecisionPct` is the share of its
 * refusals that were right — a high number means the names it struck off went on to lose money.
 * A null rate means nothing resolved yet, which is not the same as a flawless veto.
 */
export interface PromptEvalVetoDiagnostics {
  vetoedCount: number;
  vetoedResolvedCount: number;
  vetoedWinRate: number | null;
  vetoedMeanRealizedNetR: number | null;
  vetoPrecisionPct: number | null;
}

export interface PromptEvalResult {
  horizon: Horizon | string;
  engine: string;
  model: string;
  sessionsRequested: number;
  sessionsEvaluated: number;
  llmSummary: PromptEvalCohortSummary;
  quantBaselineSummary: PromptEvalCohortSummary;
  meanSpearmanRho: number | null;
  deltaWinRatePct: number;
  deltaMeanRealizedNetR: number;
  deltaBrierScore: number;
  totalPromptTokens: number;
  totalCompletionTokens: number;
  totalLatencyMs: number;
  sessions: PromptEvalSession[];
  vetoSummary: PromptEvalCohortSummary | null;
  vetoDiagnostics: PromptEvalVetoDiagnostics | null;
}

/**
 * One persisted LLM-versus-Quant benchmark, re-read from history. A benchmark is evidence, so each
 * run is kept: the flat summaries are the queryable answer and `sessions` is the audit trail that
 * was stored with them.
 */
export interface PromptEvalHistoryItem {
  id: number;
  evaluatedAtUtc: string;
  horizon: Horizon | string;
  engine: string;
  model: string;
  lookbackDays: number;
  sessionsRequested: number;
  sessionsEvaluated: number;
  llmSummary: PromptEvalCohortSummary;
  quantBaselineSummary: PromptEvalCohortSummary;
  meanSpearmanRho: number | null;
  deltaWinRatePct: number;
  deltaMeanRealizedNetR: number;
  deltaBrierScore: number;
  totalPromptTokens: number;
  totalCompletionTokens: number;
  totalLatencyMs: number;
  sessions: PromptEvalSession[];
  /** The screen's ranking restricted to the model's endorsements; null on a run that predates it. */
  vetoSummary: PromptEvalCohortSummary | null;
  /** How the model's refusals graded; null on a run that predates the veto arm. */
  vetoDiagnostics: PromptEvalVetoDiagnostics | null;
}

/** PASS is earned evidence; FAIL is negative evidence; PENDING means nothing has been measured. */
export type AccuracyGateStatus = 'PASS' | 'FAIL' | 'PENDING';

export type AccuracyGateName =
  | 'SAMPLE_SIZE'
  | 'POSITIVE_EXPECTANCY'
  | 'CALIBRATION_HONEST'
  | 'LLM_BEATS_QUANT'
  | 'HOLDOUT_EDGE';

/** PROVEN needs every gate to pass; FAILING needs one gate to have failed on real evidence. */
export type AccuracyVerdict = 'PROVEN' | 'UNPROVEN' | 'FAILING';

/** One readiness gate, with the figures that decided it spelled out in `detail`. */
export interface ReadinessGate {
  gate: AccuracyGateName | string;
  status: AccuracyGateStatus | string;
  detail: string;
}

/** What the desk's own filter bought versus the names it refused, both measured in R. */
export interface FunnelLift {
  picked: FunnelCohortMetrics;
  modelSkipped: FunnelCohortMetrics;
  screenExcluded: FunnelCohortMetrics;
  winRateLiftVsModelSkippedPct: number;
  averageRealizedRLiftVsModelSkipped: number;
  winRateLiftVsScreenExcludedPct: number;
  averageRealizedRLiftVsScreenExcluded: number;
}

/** The five-year holdout model for one book. Inactive means the prior still prices the book. */
export interface HoldoutAccuracy {
  hasModel: boolean;
  isActive: boolean;
  status: TrainedModelStatus | string;
  trainedAtUtc: string | null;
  trainEndDate: string | null;
  trainSampleCount: number;
  validationSampleCount: number;
  baselineBrierScore: number | null;
  trainedBrierScore: number | null;
  validationExpectancyR: number | null;
}

/** One book's half of the accuracy report. */
export interface HorizonAccuracyRow {
  horizon: Horizon | string;
  totalPicks: number;
  resolvedCount: number;
  openCount: number;
  winRate: number;
  expectancyR: number;
  profitFactor: number;
  forecastedCount: number;
  brierScore: number;
  expectedCalibrationErrorPct: number;
  /** TRADE + SMALL_SIZE only; null until at least one endorsed pick resolves. */
  endorsed: ActionableRecord | null;
  funnelLift: FunnelLift;
  holdout: HoldoutAccuracy;
  latestLlmEval: PromptEvalHistoryItem | null;
  gates: ReadinessGate[];
  verdict: AccuracyVerdict | string;
}

/** One market-call bucket. `BE_SELECTIVE` is neutral: a "do less" call, not a directional bet. */
export interface MarketDirectionCallBucket {
  call: MarketCall | string;
  calls: number;
  resolvedCalls: number;
  correctCalls: number;
  accuracyPct: number;
  averageForwardReturnPct: number;
  positiveForwardReturnPct: number;
  isNeutral: boolean;
}

/**
 * Did the market-direction call actually call the market? Each stored session is re-graded against
 * the benchmark's own session return `forwardWindowSessions` stored sessions later, because the
 * published index level is not available on every stored session.
 *
 * `measurementStatus` separates "we do not know" from "we were wrong": an unmeasured tape and a
 * losing tape both print 0%, and only the status tells them apart.
 */
export interface MarketDirectionAccuracy {
  forwardWindowSessions: number;
  totalSnapshots: number;
  resolvedCalls: number;
  correctCalls: number;
  accuracyPct: number;
  calls: MarketDirectionCallBucket[];
  /** MEASURED once at least one directional call could be graded. */
  measurementStatus: MarketDirectionMeasurementStatus | string;
  /** The plain reason behind the status, e.g. how many sessions carry a benchmark return. */
  measurementNote: string;
  /** Stored sessions that carry the benchmark's own return and so can be compounded. */
  sessionsWithBenchmarkReturn: number;
}

/** A graded tape versus an unmeasurable one. Neither is a score. */
export type MarketDirectionMeasurementStatus = 'MEASURED' | 'UNMEASURABLE';

/** Cross-horizon accuracy and readiness: `GET /api/signals/accuracy`. */
export interface AccuracyReport {
  asOfDate: string;
  generatedAtUtc: string;
  overallVerdict: AccuracyVerdict | string;
  horizons: HorizonAccuracyRow[];
  overallGates: ReadinessGate[];
  marketDirection: MarketDirectionAccuracy;
}


