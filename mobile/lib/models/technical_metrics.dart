import '../core/json_read.dart';

/// The deterministic technical picture the server computes for a ticker.
///
/// Only the fields the phone actually prints are modelled. Every one is nullable
/// because an older run may predate a column: `null` means **unreported**, and the
/// UI must print an em dash — never a zero.
class TechnicalMetrics {
  const TechnicalMetrics({
    this.closePrice,
    this.changePct,
    this.avgTurnover20dPhp,
    this.volumeRatioVs20d,
    this.rsi14,
    this.ema20,
    this.sma50,
    this.sma200,
    this.sma150,
    this.atr14,
    this.atrPct,
    this.supportLevel,
    this.resistanceLevel,
    this.week52High,
    this.weinsteinStage,
    this.relativeStrength63d,
    this.netForeignTodayPhp,
    this.trailingDividendYieldPct,
  });

  final double? closePrice;
  final double? changePct;
  final double? avgTurnover20dPhp;
  final double? volumeRatioVs20d;
  final double? rsi14;
  final double? ema20;
  final double? sma50;
  final double? sma200;
  final double? sma150;
  final double? atr14;

  /// ATR14 as a percentage of the close — the barrier geometry input.
  final double? atrPct;
  final double? supportLevel;
  final double? resistanceLevel;
  final double? week52High;

  /// `STAGE_1`…`STAGE_4`, or null when the series is too short to label it.
  final String? weinsteinStage;
  final double? relativeStrength63d;

  /// Reported only when an official PSE Daily Quotation Report was parsed.
  final double? netForeignTodayPhp;
  final double? trailingDividendYieldPct;

  static TechnicalMetrics? fromJson(Object? value) {
    final json = readMap(value);
    if (json == null) {
      return null;
    }

    return TechnicalMetrics(
      closePrice: readDouble(json['closePrice']),
      changePct: readDouble(json['changePct']),
      avgTurnover20dPhp: readDouble(json['avgTurnover20dPhp']),
      volumeRatioVs20d: readDouble(json['volumeRatioVs20d']),
      rsi14: readDouble(json['rsi14']),
      ema20: readDouble(json['ema20']),
      sma50: readDouble(json['sma50']),
      sma200: readDouble(json['sma200']),
      sma150: readDouble(json['sma150']),
      atr14: readDouble(json['atr14']),
      atrPct: readDouble(json['atrPct']),
      supportLevel: readDouble(json['supportLevel']),
      resistanceLevel: readDouble(json['resistanceLevel']),
      week52High: readDouble(json['week52High']),
      weinsteinStage: readString(json['weinsteinStage']),
      relativeStrength63d: readDouble(json['relativeStrength63d']),
      netForeignTodayPhp: readDouble(json['netForeignTodayPhp']),
      trailingDividendYieldPct: readDouble(json['trailingDividendYieldPct']),
    );
  }
}
