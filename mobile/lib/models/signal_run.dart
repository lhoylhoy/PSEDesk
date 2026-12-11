import '../core/json_read.dart';
import 'signal_item.dart';
import 'trade_plan.dart';

/// Why a ticker left yesterday's Top 10.
class SignalDrop {
  const SignalDrop({
    required this.ticker,
    required this.companyName,
    required this.dropCategory,
    required this.reason,
    this.previousRank,
  });

  final String ticker;
  final String companyName;

  /// `INVALIDATED`, `TARGET_HIT` or `DISPLACED`.
  final String dropCategory;
  final String reason;
  final int? previousRank;

  static SignalDrop fromJson(Map<String, Object?> json) {
    return SignalDrop(
      ticker: readStringOr(json['ticker'], '—'),
      companyName: readStringOr(json['companyName'], 'Unnamed listing'),
      dropCategory: readStringOr(json['dropCategory'], 'DISPLACED'),
      reason: readStringOr(
        json['reason'],
        'The desk did not publish a reason.',
      ),
      previousRank: readInt(json['previousRank']),
    );
  }
}

/// The desk's own graded record for this horizon.
class TrustPulse {
  const TrustPulse({
    this.horizon = '',
    this.totalPicks = 0,
    this.resolvedCount = 0,
    this.openCount = 0,
    this.winRate = 0,
    this.expectancyR = 0,
    this.profitFactor = 0,
    this.isCalibrated = false,
  });

  final String horizon;
  final int totalPicks;
  final int resolvedCount;
  final int openCount;
  final double winRate;
  final double expectancyR;
  final double profitFactor;
  final bool isCalibrated;

  static TrustPulse? fromJson(Object? value) {
    final json = readMap(value);
    if (json == null) {
      return null;
    }

    return TrustPulse(
      horizon: readStringOr(json['horizon'], ''),
      totalPicks: readInt(json['totalPicks']) ?? 0,
      resolvedCount: readInt(json['resolvedCount']) ?? 0,
      openCount: readInt(json['openCount']) ?? 0,
      winRate: readDoubleOr(json['winRate'], 0),
      expectancyR: readDoubleOr(json['expectancyR'], 0),
      profitFactor: readDoubleOr(json['profitFactor'], 0),
      isCalibrated: readBool(json['isCalibrated']),
    );
  }
}

/// One stored session the date selector can open.
class DateOption {
  const DateOption({
    required this.date,
    required this.hasMarketSnapshot,
    required this.hasSignalRun,
  });

  final String date;
  final bool hasMarketSnapshot;
  final bool hasSignalRun;

  static DateOption fromJson(Map<String, Object?> json) {
    return DateOption(
      date: readStringOr(json['date'], ''),
      hasMarketSnapshot: readBool(json['hasMarketSnapshot']),
      hasSignalRun: readBool(json['hasSignalRun']),
    );
  }
}

/// One stored book: the ranked items, what dropped out, and how much cash the
/// desk wants held after funding the actionable picks.
class SignalRun {
  const SignalRun({
    this.id = 0,
    this.runDate = '',
    this.horizon = 'WEEK',
    this.items = const <SignalItem>[],
    this.drops = const <SignalDrop>[],
    this.recommendedCashPct = 0,
    this.tradeCount = 0,
    this.smallSizeCount = 0,
    this.watchOnlyCount = 0,
    this.dataQualityWarnings = const <String>[],
    this.provenance,
    this.reused = false,
  });

  final int id;
  final String runDate;

  /// The horizon wire value the book was priced for.
  final String horizon;
  final List<SignalItem> items;
  final List<SignalDrop> drops;

  /// Cash the desk wants held after funding the actionable picks, 0–100.
  final double recommendedCashPct;
  final int tradeCount;
  final int smallSizeCount;
  final int watchOnlyCount;
  final List<String> dataQualityWarnings;
  final ModelProvenance? provenance;

  /// True when the server answered from the stored book instead of buying it again.
  final bool reused;

  int get buyableCount => tradeCount + smallSizeCount;

  static SignalRun? fromJson(Object? value) {
    final json = readMap(value);
    if (json == null) {
      return null;
    }

    return SignalRun(
      id: readInt(json['id']) ?? 0,
      runDate: readStringOr(json['runDate'], ''),
      horizon: readStringOr(json['horizon'], 'WEEK'),
      items: readObjectList(json['items'], SignalItem.fromJson),
      drops: readObjectList(json['drops'], SignalDrop.fromJson),
      recommendedCashPct: readDoubleOr(json['recommendedCashPct'], 0),
      tradeCount: readInt(json['tradeCount']) ?? 0,
      smallSizeCount: readInt(json['smallSizeCount']) ?? 0,
      watchOnlyCount: readInt(json['watchOnlyCount']) ?? 0,
      dataQualityWarnings: readStringList(json['dataQualityWarnings']),
      provenance: ModelProvenance.fromJson(json['modelProvenance']),
      reused: readBool(json['reused']),
    );
  }
}
