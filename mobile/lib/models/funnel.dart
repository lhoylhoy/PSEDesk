import '../core/json_read.dart';

/// The screening funnel, published: `GET /api/signals/funnel`.
///
/// This is every name the screen evaluated — including the ones it refused — graded in R
/// with the same ladder a pick is graded with. It is a control group, not a track record:
/// nothing here enters the scorecard, the Brier score or the verdict counts.
/// One cohort of the funnel measured in R. An unfilled limit is counted, never scored.
class FunnelCohortMetrics {
  const FunnelCohortMetrics({
    this.evaluatedCount = 0,
    this.gradedCount = 0,
    this.unfilledCount = 0,
    this.winRate,
    this.averageRealizedNetR,
    this.totalRealizedNetR,
  });

  final int evaluatedCount;
  final int gradedCount;
  final int unfilledCount;
  final double? winRate;
  final double? averageRealizedNetR;
  final double? totalRealizedNetR;

  static FunnelCohortMetrics fromJson(Map<String, Object?> json) {
    return FunnelCohortMetrics(
      evaluatedCount: readInt(json['evaluatedCount']) ?? 0,
      gradedCount: readInt(json['gradedCount']) ?? 0,
      unfilledCount: readInt(json['unfilledCount']) ?? 0,
      winRate: readDouble(json['winRate']),
      averageRealizedNetR: readDouble(json['averageRealizedNetR']),
      totalRealizedNetR: readDouble(json['totalRealizedNetR']),
    );
  }
}

/// One `ScreenDisposition` summarized, with the reasons that most often put a name there.
class FunnelDispositionSummary {
  const FunnelDispositionSummary({
    required this.disposition,
    this.evaluatedCount = 0,
    this.withPlanCount = 0,
    this.gradedCount = 0,
    this.openCount = 0,
    this.unfilledCount = 0,
    this.winRate,
    this.averageRealizedNetR,
    this.totalRealizedNetR,
    this.avgPreScore,
    this.topReasons = const <String>[],
  });

  final String disposition;
  final int evaluatedCount;
  final int withPlanCount;
  final int gradedCount;
  final int openCount;
  final int unfilledCount;
  final double? winRate;
  final double? averageRealizedNetR;
  final double? totalRealizedNetR;
  final double? avgPreScore;

  /// Up to three distinct server-written refusal reasons, commonest first.
  final List<String> topReasons;

  static FunnelDispositionSummary fromJson(Map<String, Object?> json) {
    return FunnelDispositionSummary(
      disposition: readStringOr(json['disposition'], 'UNKNOWN'),
      evaluatedCount: readInt(json['evaluatedCount']) ?? 0,
      withPlanCount: readInt(json['withPlanCount']) ?? 0,
      gradedCount: readInt(json['gradedCount']) ?? 0,
      openCount: readInt(json['openCount']) ?? 0,
      unfilledCount: readInt(json['unfilledCount']) ?? 0,
      winRate: readDouble(json['winRate']),
      averageRealizedNetR: readDouble(json['averageRealizedNetR']),
      totalRealizedNetR: readDouble(json['totalRealizedNetR']),
      avgPreScore: readDouble(json['avgPreScore']),
      topReasons: readStringList(json['topReasons']),
    );
  }
}

/// The names whose turnover sat in one band of the liquidity floor.
class LiquidityBucketAudit {
  const LiquidityBucketAudit({
    required this.bucketLabel,
    this.evaluatedCount = 0,
    this.gradedCount = 0,
    this.winRate,
    this.averageRealizedNetR,
  });

  final String bucketLabel;
  final int evaluatedCount;
  final int gradedCount;
  final double? winRate;
  final double? averageRealizedNetR;

  static LiquidityBucketAudit fromJson(Map<String, Object?> json) {
    return LiquidityBucketAudit(
      bucketLabel: readStringOr(json['bucketLabel'], '—'),
      evaluatedCount: readInt(json['evaluatedCount']) ?? 0,
      gradedCount: readInt(json['gradedCount']) ?? 0,
      winRate: readDouble(json['winRate']),
      averageRealizedNetR: readDouble(json['averageRealizedNetR']),
    );
  }
}

/// One refused name, with the reference plan's own graded outcome.
class FunnelHighlight {
  const FunnelHighlight({
    required this.ticker,
    required this.runDate,
    this.disposition = '',
    this.reason = '',
    this.quantPreScore,
    this.quantRank,
    this.realizedNetR,
    this.outcomeStatus = '',
    this.outcomeCause = '',
  });

  final String ticker;
  final String runDate;
  final String disposition;
  final String reason;
  final double? quantPreScore;
  final int? quantRank;
  final double? realizedNetR;
  final String outcomeStatus;
  final String outcomeCause;

  static FunnelHighlight fromJson(Map<String, Object?> json) {
    return FunnelHighlight(
      ticker: readStringOr(json['ticker'], '—'),
      runDate: readStringOr(json['runDate'], ''),
      disposition: readStringOr(json['disposition'], ''),
      reason: readStringOr(json['reason'], ''),
      quantPreScore: readDouble(json['quantPreScore']),
      quantRank: readInt(json['quantRank']),
      realizedNetR: readDouble(json['realizedNetR']),
      outcomeStatus: readStringOr(json['outcomeStatus'], ''),
      outcomeCause: readStringOr(json['outcomeCause'], ''),
    );
  }
}

/// The whole funnel for one book.
class SignalFunnelAudit {
  const SignalFunnelAudit({
    required this.horizon,
    this.runCount = 0,
    this.totalEvaluated = 0,
    this.totalWithReferencePlan = 0,
    this.totalGraded = 0,
    this.totalOpen = 0,
    this.pickedCohort = const FunnelCohortMetrics(),
    this.candidateNotPickedCohort = const FunnelCohortMetrics(),
    this.excludedCohort = const FunnelCohortMetrics(),
    this.byDisposition = const <FunnelDispositionSummary>[],
    this.liquidityFloorSensitivity = const <LiquidityBucketAudit>[],
    this.biggestAvoidedLosses = const <FunnelHighlight>[],
    this.biggestMissedWinners = const <FunnelHighlight>[],
  });

  final String horizon;
  final int runCount;
  final int totalEvaluated;
  final int totalWithReferencePlan;
  final int totalGraded;
  final int totalOpen;

  /// The desk's own buys — the only cohort the scorecard headline also counts.
  final FunnelCohortMetrics pickedCohort;

  /// Ranked by the model and inside the cap, but not bought. The cohort a ranking must beat.
  final FunnelCohortMetrics candidateNotPickedCohort;

  /// Refused by the screen itself: liquidity, hard trap, the candidate cap, a resolved plan.
  final FunnelCohortMetrics excludedCohort;
  final List<FunnelDispositionSummary> byDisposition;
  final List<LiquidityBucketAudit> liquidityFloorSensitivity;

  /// The refused names that would have lost the most, worst first.
  final List<FunnelHighlight> biggestAvoidedLosses;

  /// The refused names that would have paid the most, best first.
  final List<FunnelHighlight> biggestMissedWinners;

  /// True when nothing was ever evaluated for this book.
  bool get isEmpty => totalEvaluated == 0;

  static SignalFunnelAudit fromJson(Map<String, Object?> json) {
    return SignalFunnelAudit(
      horizon: readStringOr(json['horizon'], ''),
      runCount: readInt(json['runCount']) ?? 0,
      totalEvaluated: readInt(json['totalEvaluated']) ?? 0,
      totalWithReferencePlan: readInt(json['totalWithReferencePlan']) ?? 0,
      totalGraded: readInt(json['totalGraded']) ?? 0,
      totalOpen: readInt(json['totalOpen']) ?? 0,
      pickedCohort: _cohort(json['pickedCohort']),
      candidateNotPickedCohort: _cohort(json['candidateNotPickedCohort']),
      excludedCohort: _cohort(json['excludedCohort']),
      byDisposition: readObjectList(
        json['byDisposition'],
        FunnelDispositionSummary.fromJson,
      ),
      liquidityFloorSensitivity: readObjectList(
        json['liquidityFloorSensitivity'],
        LiquidityBucketAudit.fromJson,
      ),
      biggestAvoidedLosses: readObjectList(
        json['biggestAvoidedLosses'],
        FunnelHighlight.fromJson,
      ),
      biggestMissedWinners: readObjectList(
        json['biggestMissedWinners'],
        FunnelHighlight.fromJson,
      ),
    );
  }

  static FunnelCohortMetrics _cohort(Object? value) {
    final json = readMap(value);
    return json == null ? const FunnelCohortMetrics() : FunnelCohortMetrics.fromJson(json);
  }
}
