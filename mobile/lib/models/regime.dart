import '../core/json_read.dart';

/// Participation breadth computed across the screened universe, not the Top 10.
class MarketBreadth {
  const MarketBreadth({
    this.aboveSma50Pct,
    this.aboveSma200Pct,
    this.stage2Count = 0,
    this.evaluatedStockCount = 0,
  });

  final double? aboveSma50Pct;
  final double? aboveSma200Pct;
  final int stage2Count;
  final int evaluatedStockCount;

  static MarketBreadth? fromJson(Object? value) {
    final json = readMap(value);
    if (json == null) {
      return null;
    }

    return MarketBreadth(
      aboveSma50Pct: readDouble(json['aboveSma50Pct']),
      aboveSma200Pct: readDouble(json['aboveSma200Pct']),
      stage2Count: readInt(json['stage2Count']) ?? 0,
      evaluatedStockCount: readInt(json['evaluatedStockCount']) ?? 0,
    );
  }
}

/// The plain-language market hero: call, score, reasons and the sectors behind it.
class MarketDirectionForecast {
  const MarketDirectionForecast({
    required this.call,
    required this.direction,
    required this.bullishScore,
    required this.confidence,
    required this.headline,
    required this.actionSummary,
    this.reasons = const <String>[],
    this.leadingSectors = const <String>[],
    this.laggingSectors = const <String>[],
  });

  /// `RIDE_THE_WAVE`, `BE_SELECTIVE` or `STAY_IN_CASH`.
  final String call;

  /// `UPTREND`, `SIDEWAYS` or `DOWNTREND`.
  final String direction;

  /// 10 (deeply bearish) to 90 (strongly bullish); 50 is neutral.
  final double bullishScore;

  /// `HIGH`, `MODERATE` or `CAUTIOUS`.
  final String confidence;
  final String headline;
  final String actionSummary;

  /// Plain reasons, at most four; unreported dials are omitted, never shown as 0.
  final List<String> reasons;
  final List<String> leadingSectors;
  final List<String> laggingSectors;

  static MarketDirectionForecast? fromJson(Object? value) {
    final json = readMap(value);
    if (json == null) {
      return null;
    }

    return MarketDirectionForecast(
      call: readStringOr(json['call'], ''),
      direction: readStringOr(json['direction'], 'SIDEWAYS'),
      bullishScore: readDoubleOr(json['bullishScore'], 50),
      confidence: readStringOr(json['confidence'], 'CAUTIOUS'),
      headline: readStringOr(json['headline'], ''),
      actionSummary: readStringOr(json['actionSummary'], ''),
      reasons: readStringList(json['reasons']),
      leadingSectors: readStringList(json['leadingSectors']),
      laggingSectors: readStringList(json['laggingSectors']),
    );
  }
}

/// One sector's rotation card.
class SectorRotation {
  const SectorRotation({
    required this.sector,
    this.stockCount = 0,
    this.compositeScore = 0,
    this.quadrant = 'LAGGING',
    this.avgRelativeStrength63d,
  });

  final String sector;
  final int stockCount;

  /// 0–100 composite, renormalised over the inputs the sector actually reports.
  final double compositeScore;

  /// `LEADING`, `IMPROVING`, `WEAKENING` or `LAGGING`.
  final String quadrant;
  final double? avgRelativeStrength63d;

  static SectorRotation fromJson(Map<String, Object?> json) {
    return SectorRotation(
      sector: readStringOr(json['sector'], 'Unclassified'),
      stockCount: readInt(json['stockCount']) ?? 0,
      compositeScore: readDoubleOr(json['compositeScore'], 0),
      quadrant: readStringOr(json['quadrant'], 'LAGGING'),
      avgRelativeStrength63d: readDouble(json['avgRelativeStrength63d']),
    );
  }
}

/// The session's tape: the PSEi versus its averages, breadth, FX and the
/// cross-asset dials. Every dial is independently `null` when its feed missed.
class RegimeSnapshot {
  const RegimeSnapshot({
    required this.tradeDate,
    this.pseiClose,
    this.pseiSma50,
    this.pseiSma200,
    this.sma50Status = 'BELOW',
    this.sma200Status = 'BELOW',
    this.netForeignFlowPhp,
    this.foreignFlowSource,
    this.usdPhp,
    this.usdPhpChange20dPct,
    this.regime = 'NEUTRAL',
    this.regimeNote = '',
    this.breadthAboveSma50Pct,
    this.breadthAboveSma200Pct,
    this.stage2Count,
    this.evaluatedStockCount,
    this.sectorRotation = const <SectorRotation>[],
    this.directionForecast,
    this.us10YClosePct,
    this.us10YChange20dBps,
    this.dxyClose,
    this.vixClose,
    this.brentUsd,
    this.goldUsd,
    this.copperUsd,
    this.epheCloseUsd,
  });

  final String tradeDate;
  final double? pseiClose;
  final double? pseiSma50;
  final double? pseiSma200;
  final String sma50Status;
  final String sma200Status;

  /// Reported only when an official PSE Daily Quotation Report was parsed.
  final double? netForeignFlowPhp;

  /// `pse-dqr-live`, `pse-dqr-upload`, or null when unreported.
  final String? foreignFlowSource;
  final double? usdPhp;
  final double? usdPhpChange20dPct;

  /// `BULLISH`, `NEUTRAL` or `BEARISH`.
  final String regime;
  final String regimeNote;
  final double? breadthAboveSma50Pct;
  final double? breadthAboveSma200Pct;
  final int? stage2Count;
  final int? evaluatedStockCount;
  final List<SectorRotation> sectorRotation;
  final MarketDirectionForecast? directionForecast;

  final double? us10YClosePct;
  final double? us10YChange20dBps;
  final double? dxyClose;
  final double? vixClose;
  final double? brentUsd;
  final double? goldUsd;
  final double? copperUsd;
  final double? epheCloseUsd;

  static RegimeSnapshot? fromJson(Object? value) {
    final json = readMap(value);
    if (json == null) {
      return null;
    }

    return RegimeSnapshot(
      tradeDate: readStringOr(json['tradeDate'], ''),
      pseiClose: readDouble(json['pseiClose']),
      pseiSma50: readDouble(json['pseiSma50']),
      pseiSma200: readDouble(json['pseiSma200']),
      sma50Status: readStringOr(json['sma50Status'], 'BELOW'),
      sma200Status: readStringOr(json['sma200Status'], 'BELOW'),
      netForeignFlowPhp: readDouble(json['netForeignFlowPhp']),
      foreignFlowSource: readString(json['foreignFlowSource']),
      usdPhp: readDouble(json['usdPhp']),
      usdPhpChange20dPct: readDouble(json['usdPhpChange20dPct']),
      regime: readStringOr(json['regime'], 'NEUTRAL'),
      regimeNote: readStringOr(json['regimeNote'], ''),
      breadthAboveSma50Pct: readDouble(json['breadthAboveSma50Pct']),
      breadthAboveSma200Pct: readDouble(json['breadthAboveSma200Pct']),
      stage2Count: readInt(json['stage2Count']),
      evaluatedStockCount: readInt(json['evaluatedStockCount']),
      sectorRotation: readObjectList(
        json['sectorRotation'],
        SectorRotation.fromJson,
      ),
      directionForecast: MarketDirectionForecast.fromJson(
        json['directionForecast'],
      ),
      us10YClosePct: readDouble(json['us10YClosePct']),
      us10YChange20dBps: readDouble(json['us10YChange20dBps']),
      dxyClose: readDouble(json['dxyClose']),
      vixClose: readDouble(json['vixClose']),
      brentUsd: readDouble(json['brentUsd']),
      goldUsd: readDouble(json['goldUsd']),
      copperUsd: readDouble(json['copperUsd']),
      epheCloseUsd: readDouble(json['epheCloseUsd']),
    );
  }
}
