import '../core/json_read.dart';
import 'technical_metrics.dart';
import 'trade_plan.dart';

/// One ranked name on one book's run date.
///
/// The model supplies the thesis and the bear case; **every number here is
/// server-owned** (prices on the tick grid, the fee-adjusted R:R, the calibrated
/// win probability, the ticket). The app only prints them.
class SignalItem {
  const SignalItem({
    required this.ticker,
    required this.companyName,
    this.rank = 0,
    this.sector = '',
    this.driftStatus = 'HELD',
    this.previousRank,
    this.convictionScore = 0,
    required this.entryPrice,
    required this.stopLoss,
    required this.targetPrice,
    this.riskRewardRatio,
    this.netRiskRewardRatio,
    this.thesis = '',
    this.bearCase = '',
    this.verdictReason,
    this.edgeVerdict = 'WATCH_ONLY',
    this.winProbability,
    this.breakEvenWinRate,
    this.expectedValueR,
    this.quarterKellyFraction,
    this.outcomeStatus = 'OPEN',
    this.outcomeCause,
    this.realizedNetR,
    this.outcomeExitPrice,
    this.outcomeDate,
    this.barsHeld,
    this.boardLotSize,
    this.trapFlags = const <String>[],
    this.citations = const <String>[],
    this.metrics,
    this.disclosures = const <StockDisclosure>[],
    this.orderTicket,
    this.wavePlan,
    this.quantPreScore,
    this.quantRank,
  });

  final String ticker;
  final String companyName;
  final int rank;
  final String sector;

  /// `NEW`, `HELD`, `UPGRADED` or `DOWNGRADED`.
  final String driftStatus;
  final int? previousRank;
  final double convictionScore;

  final double entryPrice;
  final double stopLoss;
  final double targetPrice;
  final double? riskRewardRatio;

  /// Fee-adjusted reward-to-risk — the figure the desk's gate actually reads.
  final double? netRiskRewardRatio;

  final String thesis;

  /// The pre-mortem: the specific tape action that invalidates the thesis.
  final String bearCase;

  /// Server-derived reason when [edgeVerdict] is `WATCH_ONLY`.
  final String? verdictReason;

  /// `TRADE`, `SMALL_SIZE` or `WATCH_ONLY`.
  final String edgeVerdict;

  /// Probability a *filled* pick ends profitable after fees, clamped [0.05, 0.95].
  final double? winProbability;
  final double? breakEvenWinRate;
  final double? expectedValueR;
  final double? quarterKellyFraction;

  /// `OPEN`, `WIN_TARGET`, `LOSS_STOP`, `EXPIRED_WIN`, `EXPIRED_LOSS`, `UNFILLED`.
  final String outcomeStatus;
  final String? outcomeCause;
  final double? realizedNetR;
  final double? outcomeExitPrice;
  final String? outcomeDate;
  final int? barsHeld;

  final int? boardLotSize;
  final List<String> trapFlags;
  final List<String> citations;
  final TechnicalMetrics? metrics;
  final List<StockDisclosure> disclosures;
  final OrderTicket? orderTicket;
  final WaveTradePlan? wavePlan;
  final double? quantPreScore;
  final int? quantRank;

  bool get isBuyable => edgeVerdict == 'TRADE' || edgeVerdict == 'SMALL_SIZE';

  static SignalItem fromJson(Map<String, Object?> json) {
    final entry = readDouble(json['entryPrice']);
    final stop = readDouble(json['stopLoss']);
    final target = readDouble(json['targetPrice']);

    return SignalItem(
      ticker: readStringOr(json['ticker'], '—'),
      companyName: readStringOr(json['companyName'], 'Unnamed listing'),
      rank: readInt(json['rank']) ?? 0,
      sector: readStringOr(json['sector'], 'Unclassified'),
      driftStatus: readStringOr(json['driftStatus'], 'HELD'),
      previousRank: readInt(json['previousRank']),
      convictionScore: readDoubleOr(json['convictionScore'], 0),
      entryPrice: entry ?? 0,
      stopLoss: stop ?? 0,
      targetPrice: target ?? 0,
      riskRewardRatio: readDouble(json['riskRewardRatio']),
      netRiskRewardRatio: readDouble(json['netRiskRewardRatio']),
      thesis: readStringOr(json['thesis'], ''),
      bearCase: readStringOr(json['bearCase'], ''),
      verdictReason: readString(json['verdictReason']),
      edgeVerdict: readStringOr(json['edgeVerdict'], 'WATCH_ONLY'),
      winProbability: readDouble(json['winProbability']),
      breakEvenWinRate: readDouble(json['breakEvenWinRate']),
      expectedValueR: readDouble(json['expectedValueR']),
      quarterKellyFraction: readDouble(json['quarterKellyFraction']),
      outcomeStatus: readStringOr(json['outcomeStatus'], 'OPEN'),
      outcomeCause: readString(json['outcomeCause']),
      realizedNetR: readDouble(json['realizedNetR']),
      outcomeExitPrice: readDouble(json['outcomeExitPrice']),
      outcomeDate: readString(json['outcomeDate']),
      barsHeld: readInt(json['barsHeld']),
      boardLotSize: readInt(json['boardLotSize']),
      trapFlags: readStringList(json['trapFlags']),
      citations: readStringList(json['citations']),
      metrics: TechnicalMetrics.fromJson(json['metrics']),
      disclosures: readObjectList(
        json['disclosures'],
        StockDisclosure.fromJson,
      ),
      orderTicket: OrderTicket.fromJson(json['orderTicket']),
      wavePlan: WaveTradePlan.fromJson(json['wavePlan']),
      quantPreScore: readDouble(json['quantPreScore']),
      quantRank: readInt(json['quantRank']),
    );
  }
}
