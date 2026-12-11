import '../core/json_read.dart';

/// One session a ticker appeared in: `GET /api/signals/ticker/{symbol}/history`.
///
/// The plan is stored as it was published, so a row is a point-in-time record rather than a
/// recalculation against today's tape — which is what makes the drift column meaningful.
class TickerHistoryPoint {
  const TickerHistoryPoint({
    required this.runDate,
    this.rank = 0,
    this.driftStatus = '',
    this.previousRank,
    this.convictionScore,
    this.entryPrice,
    this.stopLoss,
    this.targetPrice,
    this.riskRewardRatio,
    this.netRiskRewardRatio,
    this.winProbability,
    this.expectedValueR,
    this.edgeVerdict = '',
    this.outcomeStatus = '',
    this.realizedNetR,
  });

  final String runDate;
  final int rank;

  /// `NEW`, `HELD`, `UPGRADED` or `DOWNGRADED` against the previous session.
  final String driftStatus;
  final int? previousRank;
  final double? convictionScore;
  final double? entryPrice;
  final double? stopLoss;
  final double? targetPrice;
  final double? riskRewardRatio;
  final double? netRiskRewardRatio;
  final double? winProbability;
  final double? expectedValueR;
  final String edgeVerdict;
  final String outcomeStatus;
  final double? realizedNetR;

  static TickerHistoryPoint fromJson(Map<String, Object?> json) {
    return TickerHistoryPoint(
      runDate: readStringOr(json['runDate'], ''),
      rank: readInt(json['rank']) ?? 0,
      driftStatus: readStringOr(json['driftStatus'], ''),
      previousRank: readInt(json['previousRank']),
      convictionScore: readDouble(json['convictionScore']),
      entryPrice: readDouble(json['entryPrice']),
      stopLoss: readDouble(json['stopLoss']),
      targetPrice: readDouble(json['targetPrice']),
      riskRewardRatio: readDouble(json['riskRewardRatio']),
      netRiskRewardRatio: readDouble(json['netRiskRewardRatio']),
      winProbability: readDouble(json['winProbability']),
      expectedValueR: readDouble(json['expectedValueR']),
      edgeVerdict: readStringOr(json['edgeVerdict'], ''),
      outcomeStatus: readStringOr(json['outcomeStatus'], ''),
      realizedNetR: readDouble(json['realizedNetR']),
    );
  }
}

/// One ticker's whole published history in a book.
class TickerHistory {
  const TickerHistory({
    required this.ticker,
    this.companyName = '',
    this.sector = '',
    this.points = const <TickerHistoryPoint>[],
  });

  final String ticker;
  final String companyName;
  final String sector;
  final List<TickerHistoryPoint> points;

  /// The newest point, which is the row the reader opened the screen for.
  TickerHistoryPoint? get latest => points.isEmpty ? null : points.first;

  static TickerHistory fromJson(Map<String, Object?> json) {
    return TickerHistory(
      ticker: readStringOr(json['ticker'], '—'),
      companyName: readStringOr(json['companyName'], 'Unnamed listing'),
      sector: readStringOr(json['sector'], ''),
      points: readObjectList(json['points'], TickerHistoryPoint.fromJson),
    );
  }
}
