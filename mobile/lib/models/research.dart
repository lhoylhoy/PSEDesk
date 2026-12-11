import '../core/json_read.dart';
import 'technical_metrics.dart';
import 'trade_plan.dart';

/// One tracked PSE name from `GET /api/research/catalog`.
///
/// Naming metadata only — never a price. It is the same directory the screen
/// ranks, so search cannot advertise a smaller market than the Top 10 comes from.
class CatalogStock {
  const CatalogStock({
    required this.ticker,
    required this.companyName,
    this.sector = '',
  });

  final String ticker;
  final String companyName;
  final String sector;

  static CatalogStock fromJson(Map<String, Object?> json) {
    return CatalogStock(
      ticker: readStringOr(json['ticker'], '—'),
      companyName: readStringOr(json['companyName'], 'Unnamed listing'),
      sector: readStringOr(json['sector'], ''),
    );
  }
}

/// The ATR-anchored, tick-valid plan for an on-demand research name.
class ResearchPlan {
  const ResearchPlan({
    required this.entryPrice,
    required this.stopLoss,
    required this.targetPrice,
    this.riskRewardRatio,
    this.netRiskRewardRatio,
    this.atrStopDistance,
    this.atrTargetDistance,
  });

  final double entryPrice;
  final double stopLoss;
  final double targetPrice;
  final double? riskRewardRatio;
  final double? netRiskRewardRatio;
  final double? atrStopDistance;
  final double? atrTargetDistance;

  static ResearchPlan fromJson(Object? value) {
    final json = readMap(value) ?? const <String, Object?>{};

    return ResearchPlan(
      entryPrice: readDoubleOr(json['entryPrice'], 0),
      stopLoss: readDoubleOr(json['stopLoss'], 0),
      targetPrice: readDoubleOr(json['targetPrice'], 0),
      riskRewardRatio: readDouble(json['riskRewardRatio']),
      netRiskRewardRatio: readDouble(json['netRiskRewardRatio']),
      atrStopDistance: readDouble(json['atrStopDistance']),
      atrTargetDistance: readDouble(json['atrTargetDistance']),
    );
  }
}

/// The exit instruction for a position the reader already owns.
class PositionAdvice {
  const PositionAdvice({
    required this.ticker,
    required this.averageCost,
    required this.currentPrice,
    this.shares,
    required this.breakEvenPrice,
    required this.suggestedStopPrice,
    required this.suggestedTargetPrice,
    this.netReturnPct,
    this.unrealizedNetPnlPhp,
    this.unrealizedR,
    required this.action,
    required this.headline,
    required this.explanation,
    this.recommendedTrimShares = 0,
  });

  final String ticker;
  final double averageCost;
  final double currentPrice;
  final int? shares;
  final double breakEvenPrice;
  final double suggestedStopPrice;
  final double suggestedTargetPrice;
  final double? netReturnPct;
  final double? unrealizedNetPnlPhp;
  final double? unrealizedR;

  /// `HOLD`, `STOP_BREACHED`, `TARGET_REACHED`, `MOVE_STOP_TO_BREAKEVEN`,
  /// `TRAIL_STOP_EMA20`, `TRAIL_STOP_SMA50`.
  final String action;
  final String headline;
  final String explanation;
  final int recommendedTrimShares;

  static PositionAdvice? fromJson(Object? value) {
    final json = readMap(value);
    if (json == null) {
      return null;
    }

    return PositionAdvice(
      ticker: readStringOr(json['ticker'], '—'),
      averageCost: readDoubleOr(json['averageCost'], 0),
      currentPrice: readDoubleOr(json['currentPrice'], 0),
      shares: readInt(json['shares']),
      breakEvenPrice: readDoubleOr(json['breakEvenPrice'], 0),
      suggestedStopPrice: readDoubleOr(json['suggestedStopPrice'], 0),
      suggestedTargetPrice: readDoubleOr(json['suggestedTargetPrice'], 0),
      netReturnPct: readDouble(json['netReturnPct']),
      unrealizedNetPnlPhp: readDouble(json['unrealizedNetPnlPhp']),
      unrealizedR: readDouble(json['unrealizedR']),
      action: readStringOr(json['action'], 'HOLD'),
      headline: readStringOr(json['headline'], ''),
      explanation: readStringOr(json['explanation'], ''),
      recommendedTrimShares: readInt(json['recommendedTrimShares']) ?? 0,
    );
  }
}

/// On-demand single-ticker research. Every level, probability, verdict and size
/// is computed server-side from the live series; only the AI thesis is prose.
class TickerResearch {
  const TickerResearch({
    required this.ticker,
    required this.companyName,
    this.sector = '',
    this.horizon = 'WEEK',
    this.asOfDate = '',
    this.inCatalog = false,
    this.passesLiquidityFloor = false,
    this.avgTurnover20dPhp,
    this.metrics,
    this.trapFlags = const <String>[],
    this.disclosures = const <StockDisclosure>[],
    required this.plan,
    this.winProbability,
    this.breakEvenWinRate,
    this.expectedValueR,
    this.edgeVerdict = 'WATCH_ONLY',
    this.bearCase = '',
    this.orderTicket,
    this.wavePlan,
    this.dataSource = '',
    this.aiThesis,
    this.positionAdvice,
  });

  final String ticker;
  final String companyName;
  final String sector;
  final String horizon;
  final String asOfDate;
  final bool inCatalog;
  final bool passesLiquidityFloor;
  final double? avgTurnover20dPhp;
  final TechnicalMetrics? metrics;
  final List<String> trapFlags;
  final List<StockDisclosure> disclosures;
  final ResearchPlan plan;
  final double? winProbability;
  final double? breakEvenWinRate;
  final double? expectedValueR;
  final String edgeVerdict;
  final String bearCase;
  final OrderTicket? orderTicket;
  final WaveTradePlan? wavePlan;

  /// `live` (a fresh single-symbol chart) or `stored` (the latest stored session).
  final String dataSource;
  final String? aiThesis;

  /// The "reader already holds it" answer; null unless an average cost was supplied.
  final PositionAdvice? positionAdvice;

  static TickerResearch fromJson(Map<String, Object?> json) {
    return TickerResearch(
      ticker: readStringOr(json['ticker'], '—'),
      companyName: readStringOr(json['companyName'], 'Unnamed listing'),
      sector: readStringOr(json['sector'], ''),
      horizon: readStringOr(json['horizon'], 'WEEK'),
      asOfDate: readStringOr(json['asOfDate'], ''),
      inCatalog: readBool(json['inCatalog']),
      passesLiquidityFloor: readBool(json['passesLiquidityFloor']),
      avgTurnover20dPhp: readDouble(json['avgTurnover20dPhp']),
      metrics: TechnicalMetrics.fromJson(json['metrics']),
      trapFlags: readStringList(json['trapFlags']),
      disclosures: readObjectList(
        json['disclosures'],
        StockDisclosure.fromJson,
      ),
      plan: ResearchPlan.fromJson(json['plan']),
      winProbability: readDouble(json['winProbability']),
      breakEvenWinRate: readDouble(json['breakEvenWinRate']),
      expectedValueR: readDouble(json['expectedValueR']),
      edgeVerdict: readStringOr(json['edgeVerdict'], 'WATCH_ONLY'),
      bearCase: readStringOr(json['bearCase'], ''),
      orderTicket: OrderTicket.fromJson(json['orderTicket']),
      wavePlan: WaveTradePlan.fromJson(json['wavePlan']),
      dataSource: readStringOr(json['dataSource'], ''),
      aiThesis: readString(json['aiThesis']),
      positionAdvice: PositionAdvice.fromJson(json['positionAdvice']),
    );
  }
}
