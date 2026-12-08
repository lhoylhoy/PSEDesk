using PseSignalDesk.Application.Portfolio;
using PseSignalDesk.Application.Research;

namespace PseSignalDesk.Application.Signals;

/// <summary>
/// API contracts returned by <c>/api/signals/*</c>. Enums are exposed as strings
/// (NEW, HELD, UPGRADED, DOWNGRADED, INVALIDATED, TARGET_HIT, DISPLACED) so the
/// React terminal can switch on them directly.
/// </summary>
/// <summary>
/// Server-computed order ticket for one pick: the whole board lots the desk's own risk
/// budget funds against the current account equity, the all-in buy outlay including the
/// PSE buy-leg fees, the fee-paid peso risk and reward, and the break-even stop tick. The
/// browser must render these numbers rather than re-derive them.
/// </summary>
public sealed record OrderTicketDto(
    int BoardLotSize,
    int Shares,
    int Lots,
    decimal BuyOutlayPhp,
    decimal NetRiskPhp,
    decimal NetRewardPhp,
    decimal BreakEvenStopPrice,
    decimal RiskBudgetPhp,
    bool LiquidityCapped,
    IReadOnlyList<string> Warnings,
    // Pod-shop risk governance and PSE transaction-cost analysis. Appended with defaults so
    // rows/tickets produced before the governor existed still deserialize and render.
    decimal EffectiveRiskPct = 0m,
    string RiskGovernor = "NORMAL",
    decimal DrawdownPct = 0m,
    decimal EdgeMultiplier = 1m,
    decimal VolatilityMultiplier = 1m,
    decimal DrawdownMultiplier = 1m,
    decimal SlippageRatePct = 0m,
    decimal EstimatedSlippagePhp = 0m,
    decimal NetRiskAfterSlippagePhp = 0m,
    decimal NetRewardAfterSlippagePhp = 0m,
    decimal AdvParticipationPct = 0m,
    string ExecutionGuidance = "LIQUID_MARKETABLE");

/// <summary>
/// The desk's one-line call for regular buyers: a traffic-light instruction plus the
/// 10-90 directional score behind it, the plain reasons and the sectors money is moving
/// into or out of. Every field is computed server-side from five deterministic pillars
/// (index trend, breadth, rotation, foreign flow, volatility/FX); the browser only renders.
/// </summary>
public sealed record MarketDirectionForecastDto(
    /// <summary>RIDE_THE_WAVE, BE_SELECTIVE or STAY_IN_CASH.</summary>
    string Call,
    /// <summary>UPTREND, SIDEWAYS or DOWNTREND.</summary>
    string Direction,
    /// <summary>Bullish tilt from 10 (deeply bearish) to 90 (strongly bullish); 50 is neutral.</summary>
    int BullishScore,
    /// <summary>HIGH, MODERATE or CAUTIOUS, from how many pillars reported and agreed.</summary>
    string Confidence,
    string Headline,
    string ActionSummary,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<string> LeadingSectors,
    IReadOnlyList<string> LaggingSectors);

/// <summary>
/// The four-step exit roadmap for one pick, all prices tick-valid for the PSE's own grid:
/// where to buy, where the idea is wrong, when to lock break-even, and where to trail.
/// A <c>null</c> optional price means the wave never reached that leg — never a zero.
/// </summary>
public sealed record WaveTradePlanDto(
    decimal IdealBuyPrice,
    decimal CutLossPrice,
    decimal BreakEvenStopPrice,
    decimal TargetPrice,
    decimal MaxChasePrice,
    decimal LockBreakEvenTriggerPrice,
    decimal TrailWaveTriggerPrice,
    decimal? TrailStopPrice,
    /// <summary>READY_NOW, NEAR_ENTRY, EXTENDED_WAIT_PULLBACK, BROKEN_BELOW_STOP or WAIT_WATCH_ONLY.</summary>
    string EntryStatus,
    int MaxHoldTradingDays);

/// <summary>
/// The desk's own report card, surfaced where a beginner actually reads it: how many picks
/// have been graded, the win rate, the average R and the profit factor. <c>IsCalibrated</c>
/// only turns true once enough picks have resolved for the numbers to mean anything.
/// </summary>
public sealed record TrustPulseDto(
    string Horizon,
    int TotalPicks,
    int ResolvedCount,
    int OpenCount,
    decimal WinRate,
    decimal ExpectancyR,
    decimal ProfitFactor,
    bool IsCalibrated);

public sealed record SignalItemDto(
    int Rank,
    string Ticker,
    string CompanyName,
    string Sector,
    string DriftStatus,
    int? PreviousRank,
    int ConvictionScore,
    decimal EntryPrice,
    decimal StopLoss,
    decimal TargetPrice,
    decimal RiskRewardRatio,
    string Thesis,
    string DeviationReason,
    TechnicalMetricsDto? Metrics,
    IReadOnlyList<StockDisclosureDto> Disclosures,
    int BoardLotSize,
    int BoardLotShares,
    IReadOnlyList<string> Citations,
    IReadOnlyList<string> TrapFlags,
    decimal NetRiskRewardRatio,
    decimal WinProbability,
    decimal BreakEvenWinRate,
    decimal ExpectedValueR,
    decimal QuarterKellyFraction,
    string EdgeVerdict,
    string BearCase,
    string OutcomeStatus,
    DateOnly? OutcomeDate,
    decimal? OutcomeExitPrice,
    decimal? RealizedNetR,
    int? BarsHeld,
    OrderTicketDto? OrderTicket = null,
    // Ride-the-wave exit roadmap. Appended with a default so stored runs and older clients
    // keep deserializing; a null plan simply hides the roadmap.
    WaveTradePlanDto? WavePlan = null,
    // Deterministic screen context for this pick: the score it carried on the run date and its
    // ordinal in the quant table the model was shown. Appended with defaults so older clients
    // still deserialize; zero/null means the run predates quant provenance.
    int QuantPreScore = 0,
    int? QuantRank = null,
    // Tier 1 & Tier 5 institutional enrichments. Null when unreported or predating the pass.
    StockFundamentalsDto? Fundamentals = null,
    InsiderActivitySummaryDto? Insiders = null,
    ForeignFlowStreakDto? ForeignFlowStreak = null,
    TickerResearchNoteSummaryDto? ResearchNotes = null,
    // The deterministic diagnosis of how a graded pick ended (target hit, trail exit, gap through
    // the stop, a stop inside its ATR floor, a trap filed after entry, a sector drawdown…). "NONE"
    // while the pick is still open and on rows persisted before the diagnosis existed, so the
    // terminal can hide it rather than invent a cause.
    string OutcomeCause = "NONE",
    // Deterministic explanation when EdgeVerdict is WATCH_ONLY (cash preservation, noise floor,
    // conviction guard, or non-positive EV). Derived server-side so stored runs render cleanly.
    string? VerdictReason = null);

public sealed record SignalDropDto(
    string Ticker,
    string CompanyName,
    int? PreviousRank,
    string DropCategory,
    string Reason);

public sealed record SignalRunDto(
    int Id,
    DateOnly RunDate,
    string Horizon,
    DateTime CreatedAtUtc,
    IReadOnlyList<SignalItemDto> Items,
    IReadOnlyList<SignalDropDto> Drops,
    decimal RecommendedCashPct,
    int TradeCount,
    int SmallSizeCount,
    int WatchOnlyCount,
    MarketBreadthDto? Breadth,
    // How the book was produced (model, prompt fingerprint, sampling settings, cost). Null on
    // runs stored before provenance tracking, so an old run simply shows no provenance.
    ModelProvenanceDto? ModelProvenance = null,
    IReadOnlyList<string>? DataQualityWarnings = null,
    // True when the API answered with the book it already had stored for that (date, horizon)
    // instead of paying for another ranking. A caller that wants a regeneration asks for it
    // explicitly (force=true); the flag lets the terminal say what actually happened.
    bool Reused = false);

/// <summary>
/// The provenance of one generation: which engine and model, the prompt fingerprint, the
/// sampling settings that shaped the answer, and what the call cost. Audit data, not advice.
/// </summary>
public sealed record ModelProvenanceDto(
    string Engine,
    string Model,
    string PromptHash,
    decimal Temperature,
    int? Seed,
    int RetryCount,
    int LatencyMs,
    int? PromptTokens,
    int? CompletionTokens,
    int PromptCharacters,
    bool SchemaConstrained,
    bool FastExtractionApplied,
    // Set when one session call produced several books: the runs of that call share the id and the
    // token counts above are the call's, not each book's own bill. Null/1 for a book priced alone.
    string? PromptBatchId = null,
    int PromptBatchSize = 1);

public sealed record MarketBreadthDto(
    decimal? AboveSma50Pct,
    decimal? AboveSma200Pct,
    int Stage2Count,
    int EvaluatedStockCount);

public sealed record TechnicalMetricsDto(
    decimal ClosePrice,
    decimal ChangePct,
    decimal AvgTurnover20dPhp,
    decimal VolumeRatioVs20d,
    decimal Rsi14,
    decimal Ema20,
    decimal Sma50,
    decimal Sma200,
    decimal Atr14,
    decimal SupportLevel,
    decimal ResistanceLevel,
    decimal? NetForeignTodayPhp,
    int QuantPreScore,
    decimal? Sma150,
    decimal? Week52High,
    string? WeinsteinStage,
    decimal? OpenPrice,
    decimal? HighPrice,
    decimal? LowPrice,
    decimal? RelativeStrength63d,
    decimal? AtrPct,
    decimal? VolatilityContractionRatio,
    decimal? EmpiricalWinRate,
    decimal? TrailingDividendPerShare = null,
    decimal? TrailingDividendYieldPct = null,
    DateOnly? LastExDividendDate = null,
    // Institutional factor sleeve inputs. Optional so runs stored before the money-manager
    // migration still map; a null means "unreported", never zero.
    decimal? EmpiricalWinRateDay = null,
    decimal? EmpiricalWinRateMonth = null,
    decimal? EmpiricalWinRateYear = null,
    decimal? UpDownVolumeRatio20d = null,
    decimal? ChaikinMoneyFlow20d = null,
    decimal? TrendEfficiency63d = null,
    decimal? Beta252d = null,
    decimal? MaxDrawdown252dPct = null,
    decimal? TickSpreadRatePct = null);

public sealed record StockDisclosureDto(
    DateOnly Date,
    string Headline,
    string Category,
    string Source,
    string TrapFlag = "NONE");

public sealed record MarketRegimeDto(
    DateOnly TradeDate,
    decimal PseiClose,
    decimal PseiSma50,
    decimal PseiSma200,
    string Sma50Status,
    string Sma200Status,
    decimal? NetForeignFlowPhp,
    decimal UsdPhp,
    string Regime,
    string RegimeNote,
    decimal? BreadthAboveSma50Pct,
    decimal? BreadthAboveSma200Pct,
    int? Stage2Count,
    int? EvaluatedStockCount,
    // Macro, FX and rotation dials. Appended with defaults so snapshots stored before the
    // money-manager migration keep mapping to the same contract.
    decimal? UsdPhpSma50 = null,
    decimal? UsdPhpChange20dPct = null,
    decimal? PseiRealizedVol20dPct = null,
    IReadOnlyList<SectorRotationDto>? SectorRotation = null,
    // Cross-asset macro dials and the foreign-flow provenance. Appended with defaults so a
    // stored snapshot written before the macro feeds existed still maps to this contract.
    decimal? Us10YClosePct = null,
    decimal? Us10YChange20dBps = null,
    decimal? BrentUsd = null,
    decimal? BrentChange20dPct = null,
    decimal? EpheCloseUsd = null,
    decimal? EpheChange20dPct = null,
    string? ForeignFlowSource = null,
    // The plain-language traffic light derived from this snapshot plus today's run.
    // Null on responses produced before the direction service existed.
    MarketDirectionForecastDto? DirectionForecast = null,
    // Expanded Tier 5 global liquidity, commodity proxies & upcoming macro event calendar.
    decimal? DxyClose = null,
    decimal? DxyChange20dPct = null,
    decimal? VixClose = null,
    decimal? VixChange20dPct = null,
    decimal? Us3MYieldPct = null,
    decimal? Us10Y3MSpreadBps = null,
    decimal? EmbCloseUsd = null,
    decimal? EmbChange20dPct = null,
    decimal? GoldUsd = null,
    decimal? GoldChange20dPct = null,
    decimal? CopperUsd = null,
    decimal? CopperChange20dPct = null,
    IReadOnlyList<MacroCalendarEventDto>? UpcomingMacroEvents = null);

public sealed record DateOptionDto(
    DateOnly Date,
    bool HasMarketSnapshot,
    bool HasSignalRun);

public sealed record TickerHistoryPointDto(
    DateOnly RunDate,
    int Rank,
    string DriftStatus,
    int? PreviousRank,
    int ConvictionScore,
    decimal EntryPrice,
    decimal StopLoss,
    decimal TargetPrice,
    decimal RiskRewardRatio,
    decimal NetRiskRewardRatio,
    decimal WinProbability,
    decimal ExpectedValueR,
    string EdgeVerdict,
    string OutcomeStatus,
    decimal? RealizedNetR);

public sealed record TickerHistoryDto(
    string Ticker,
    string CompanyName,
    string Sector,
    IReadOnlyList<TickerHistoryPointDto> Points);

/// <summary>
/// Envelope for the terminal. <see cref="Run"/> is null when a date has market data
/// but no pipeline run yet, which lets the UI show the regime strip and a CTA.
/// </summary>
public sealed record LatestSignalsResponse(
    SignalRunDto? Run,
    MarketRegimeDto? Regime,
    IReadOnlyList<DateOptionDto> Dates,
    IReadOnlyList<SignalDropDto> DroppedFromYesterday,
    // The desk's own graded track record for this horizon. Null when the ledger could not
    // be read — the terminal then hides the pulse instead of inventing a win rate.
    TrustPulseDto? TrustPulse = null);

/// <summary>
/// One probability bucket of the calibration table: what the desk predicted versus
/// what actually happened. <c>LowerBoundPct</c>/<c>UpperBoundPct</c> are the 95% Wilson
/// interval around the realized rate: with the ledger's own sample sizes the interval is
/// usually wider than the gap being claimed, and hiding that would be the dishonest part.
/// </summary>
public sealed record CalibrationBucketDto(
    string Label,
    decimal PredictedWinPct,
    decimal ActualWinPct,
    int SampleCount,
    decimal LowerBoundPct = 0m,
    decimal UpperBoundPct = 100m);

/// <summary>
/// Does the printed probability mean what it says? <c>ProfitBrier</c> grades the published
/// number against the event it actually describes (a filled pick ending profitable after fees
/// under the desk's exit ladder); <c>TargetBrier</c> grades the same forecasts against the
/// narrower "target touched first" event, so the gap between the two is exactly how much of the
/// win rate is managed exits rather than barrier hits. <c>ExpectedCalibrationErrorPct</c> is the
/// sample-weighted mean gap between predicted and realized, and <c>ManagedExitSharePct</c> says
/// how much of the winning record never reached the target at all.
/// </summary>
public sealed record ForecastReliabilityDto(
    int ForecastedCount,
    decimal ProfitBrierScore,
    int BarrierResolvedCount,
    decimal? TargetBrierScore,
    decimal ExpectedCalibrationErrorPct,
    decimal RealizedWinRate,
    decimal RealizedWinRateLowerBoundPct,
    decimal RealizedWinRateUpperBoundPct,
    decimal ManagedExitSharePct);

/// <summary>
/// One row of the "what actually kills this book" table: how often each diagnosed cause
/// occurred and how much it cost or paid, in realized R after fees.
/// </summary>
public sealed record OutcomeCauseBreakdownDto(
    string Cause,
    int Count,
    int GradedCount,
    decimal AverageRealizedNetR,
    decimal TotalRealizedNetR);

/// <summary>
/// Realized performance split by the server-owned actionability verdict, so the desk
/// can prove (or disprove) that TRADE picks beat WATCH_ONLY picks.
/// </summary>
public sealed record VerdictBreakdownDto(
    string Verdict,
    int Count,
    int ResolvedCount,
    decimal WinRate,
    decimal AverageRealizedNetR,
    decimal TotalRealizedNetR,
    // Appended with a default so responses shaped before the per-verdict calibration existed still map.
    decimal BrierScore = 0m);

/// <summary>
/// The realized record of the picks the desk actually endorsed (<c>TRADE</c> or <c>SMALL_SIZE</c>).
/// Every other headline on the scorecard is computed over <b>every</b> pick — including the
/// <c>WATCH_ONLY</c> rows the desk told the reader to skip, which are negative-expectancy by
/// construction — so this is the only block that answers "does acting on the desk make money".
/// Null until at least one endorsed pick resolves; an empty book is never reported as a 0% win rate.
/// </summary>
/// <remarks>
/// <see cref="DistinctTickers"/> and <see cref="DistinctResolvedTickers"/> exist because the same name
/// is published in several books and on several consecutive sessions. Counting rows alone lets a
/// correlated book pose as an independent sample: three horizons on one name, one day, is one bet.
/// <see cref="ExpectedCalibrationErrorPct"/> is measured on this endorsed subset only, because that is
/// the subset whose probability the readiness gate grades — the whole-book calibration error stays on
/// the scorecard's <c>Reliability</c> block.
/// </remarks>
public sealed record ActionableRecordDto(
    int Picks,
    int ResolvedCount,
    decimal WinRate,
    decimal AverageRealizedNetR,
    decimal TotalRealizedNetR,
    decimal ProfitFactor,
    int ForecastedCount,
    decimal BrierScore,
    // Appended with defaults so responses shaped before the distinct-name split still map.
    int DistinctTickers = 0,
    int DistinctResolvedTickers = 0,
    decimal ExpectedCalibrationErrorPct = 0m,
    // Independent bets, not rows. A ticker printed in a book on two consecutive sessions, or the
    // same ticker in four books on one session, is one idea repeated: the sample that can settle a
    // win rate is the number of distinct ticker-sessions, and this pair publishes it.
    int DistinctTickerSessions = 0,
    int DistinctResolvedTickerSessions = 0);

/// <summary>
/// One graded pick from the forward-outcome ledger.
/// </summary>
public sealed record ResolvedSignalDto(
    string Ticker,
    DateOnly RunDate,
    string Horizon,
    string EdgeVerdict,
    decimal WinProbability,
    decimal ExpectedValueR,
    string OutcomeStatus,
    DateOnly? OutcomeDate,
    decimal EntryPrice,
    decimal StopLoss,
    decimal TargetPrice,
    decimal? OutcomeExitPrice,
    decimal? RealizedNetR,
    int? BarsHeld,
    // Appended with a default: the deterministic diagnosis of the exit mechanism.
    string OutcomeCause = "NONE");

/// <summary>
/// Did the model add anything over the deterministic screen? Compares the model's order with
/// the quant table the model was handed, on the picks both actually saw: the mean rank
/// correlation across runs, and the realized record of each side's top three. Null when no run
/// carries a stored quant rank yet.
/// </summary>
public sealed record RankingQualityDto(
    int RunsMeasured,
    int PicksWithQuantRank,
    decimal? MeanSpearmanRho,
    int ModelTop3Resolved,
    decimal ModelTop3WinRate,
    decimal ModelTop3AverageRealizedNetR,
    int QuantTop3Resolved,
    decimal QuantTop3WinRate,
    decimal QuantTop3AverageRealizedNetR,
    // Funnel-inclusive Quant Top-3 metrics: grades #1-#3 quant candidates even when the LLM
    // skipped them, while leaving SignalScorecardDto KPIs and ActionableRecord untouched.
    int FunnelQuantTop3Resolved = 0,
    decimal FunnelQuantTop3WinRate = 0m,
    decimal FunnelQuantTop3AverageRealizedNetR = 0m);

/// <summary>
/// Forward-outcome scorecard for one horizon: win rate, expectancy, profit factor,
/// Brier calibration and the verdict breakdown, plus the model-vs-quant ranking read.
/// </summary>
public sealed record SignalScorecardDto(
    string Horizon,
    int TotalPicks,
    int ResolvedCount,
    int OpenCount,
    decimal WinRate,
    decimal AverageRealizedNetR,
    decimal ExpectancyR,
    decimal ProfitFactor,
    decimal BrierScore,
    IReadOnlyList<CalibrationBucketDto> Calibration,
    IReadOnlyList<VerdictBreakdownDto> Verdicts,
    IReadOnlyList<ResolvedSignalDto> RecentResolved,
    // Appended with a default so responses shaped before the ranking read existed still map.
    RankingQualityDto? RankingQuality = null,
    // The endorsed-picks-only record, split out of the all-picks headline above.
    ActionableRecordDto? ActionableRecord = null,
    // Does the forecast mean what it says? Null when no graded pick carried a probability.
    ForecastReliabilityDto? Reliability = null,
    // What actually ended each graded pick, so the book can be read as a set of lessons rather
    // than a single win rate. Empty on rows persisted before the diagnosis existed.
    IReadOnlyList<OutcomeCauseBreakdownDto>? OutcomeCauses = null,
    // The rule set the published record is measured under, and how many stored picks could not be
    // graded under it because they were priced before the stamp existed. The two travel together:
    // a record that silently dropped half the ledger would be as misleading as one that averaged
    // two rule sets into one number.
    string PricingRuleVersion = PseSignalDesk.Domain.Services.PricingRules.CurrentVersion,
    int LegacyPricingPickCount = 0);

