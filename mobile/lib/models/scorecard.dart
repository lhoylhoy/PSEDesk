import '../core/json_read.dart';

/// The desk grading itself: `GET /api/signals/scorecard`.
///
/// Every figure is graded server-side from the stored forward-outcome ledger, so the
/// app parses and prints — it never recomputes a win rate from a list of picks, which
/// would let two screens disagree about the same book.
/// One predicted-probability bucket, with the 95% Wilson band the desk prints beside it.
class CalibrationBucket {
  const CalibrationBucket({
    required this.label,
    this.predictedWinPct,
    this.actualWinPct,
    this.sampleCount = 0,
    this.lowerBoundPct,
    this.upperBoundPct,
  });

  final String label;
  final double? predictedWinPct;
  final double? actualWinPct;
  final int sampleCount;
  final double? lowerBoundPct;
  final double? upperBoundPct;

  static CalibrationBucket fromJson(Map<String, Object?> json) {
    return CalibrationBucket(
      label: readStringOr(json['label'], '—'),
      predictedWinPct: readDouble(json['predictedWinPct']),
      actualWinPct: readDouble(json['actualWinPct']),
      sampleCount: readInt(json['sampleCount']) ?? 0,
      lowerBoundPct: readDouble(json['lowerBoundPct']),
      upperBoundPct: readDouble(json['upperBoundPct']),
    );
  }
}

/// Realized performance split by the server-owned actionability verdict.
class VerdictBreakdown {
  const VerdictBreakdown({
    required this.verdict,
    this.count = 0,
    this.resolvedCount = 0,
    this.winRate,
    this.averageRealizedNetR,
    this.totalRealizedNetR,
    this.brierScore,
  });

  final String verdict;
  final int count;
  final int resolvedCount;
  final double? winRate;
  final double? averageRealizedNetR;
  final double? totalRealizedNetR;
  final double? brierScore;

  static VerdictBreakdown fromJson(Map<String, Object?> json) {
    return VerdictBreakdown(
      verdict: readStringOr(json['verdict'], 'UNKNOWN'),
      count: readInt(json['count']) ?? 0,
      resolvedCount: readInt(json['resolvedCount']) ?? 0,
      winRate: readDouble(json['winRate']),
      averageRealizedNetR: readDouble(json['averageRealizedNetR']),
      totalRealizedNetR: readDouble(json['totalRealizedNetR']),
      brierScore: readDouble(json['brierScore']),
    );
  }
}

/// One graded pick from the ledger.
class ResolvedSignal {
  const ResolvedSignal({
    required this.ticker,
    required this.runDate,
    this.horizon = '',
    this.edgeVerdict = '',
    this.winProbability,
    this.expectedValueR,
    this.outcomeStatus = '',
    this.outcomeDate,
    this.entryPrice,
    this.stopLoss,
    this.targetPrice,
    this.outcomeExitPrice,
    this.realizedNetR,
    this.barsHeld,
    this.outcomeCause = '',
  });

  final String ticker;
  final String runDate;
  final String horizon;
  final String edgeVerdict;
  final double? winProbability;
  final double? expectedValueR;
  final String outcomeStatus;
  final String? outcomeDate;
  final double? entryPrice;
  final double? stopLoss;
  final double? targetPrice;
  final double? outcomeExitPrice;
  final double? realizedNetR;
  final int? barsHeld;
  final String outcomeCause;

  static ResolvedSignal fromJson(Map<String, Object?> json) {
    return ResolvedSignal(
      ticker: readStringOr(json['ticker'], '—'),
      runDate: readStringOr(json['runDate'], ''),
      horizon: readStringOr(json['horizon'], ''),
      edgeVerdict: readStringOr(json['edgeVerdict'], ''),
      winProbability: readDouble(json['winProbability']),
      expectedValueR: readDouble(json['expectedValueR']),
      outcomeStatus: readStringOr(json['outcomeStatus'], ''),
      outcomeDate: readString(json['outcomeDate']),
      entryPrice: readDouble(json['entryPrice']),
      stopLoss: readDouble(json['stopLoss']),
      targetPrice: readDouble(json['targetPrice']),
      outcomeExitPrice: readDouble(json['outcomeExitPrice']),
      realizedNetR: readDouble(json['realizedNetR']),
      barsHeld: readInt(json['barsHeld']),
      outcomeCause: readStringOr(json['outcomeCause'], ''),
    );
  }
}

/// Did the model's order beat the deterministic screen?
class RankingQuality {
  const RankingQuality({
    this.runsMeasured = 0,
    this.picksWithQuantRank = 0,
    this.meanSpearmanRho,
    this.modelTop3Resolved = 0,
    this.modelTop3WinRate,
    this.modelTop3AverageRealizedNetR,
    this.quantTop3Resolved = 0,
    this.quantTop3WinRate,
    this.quantTop3AverageRealizedNetR,
  });

  final int runsMeasured;
  final int picksWithQuantRank;
  final double? meanSpearmanRho;
  final int modelTop3Resolved;
  final double? modelTop3WinRate;
  final double? modelTop3AverageRealizedNetR;
  final int quantTop3Resolved;
  final double? quantTop3WinRate;
  final double? quantTop3AverageRealizedNetR;

  static RankingQuality fromJson(Map<String, Object?> json) {
    return RankingQuality(
      runsMeasured: readInt(json['runsMeasured']) ?? 0,
      picksWithQuantRank: readInt(json['picksWithQuantRank']) ?? 0,
      meanSpearmanRho: readDouble(json['meanSpearmanRho']),
      modelTop3Resolved: readInt(json['modelTop3Resolved']) ?? 0,
      modelTop3WinRate: readDouble(json['modelTop3WinRate']),
      modelTop3AverageRealizedNetR: readDouble(
        json['modelTop3AverageRealizedNetR'],
      ),
      quantTop3Resolved: readInt(json['quantTop3Resolved']) ?? 0,
      quantTop3WinRate: readDouble(json['quantTop3WinRate']),
      quantTop3AverageRealizedNetR: readDouble(
        json['quantTop3AverageRealizedNetR'],
      ),
    );
  }
}

/// Endorsed picks only — `TRADE` plus `SMALL_SIZE`, never `WATCH_ONLY`.
class ActionableRecord {
  const ActionableRecord({
    this.picks = 0,
    this.resolvedCount = 0,
    this.winRate,
    this.averageRealizedNetR,
    this.totalRealizedNetR,
    this.profitFactor,
    this.forecastedCount = 0,
    this.brierScore,
    this.distinctTickers,
    this.distinctResolvedTickers,
    this.distinctTickerSessions,
    this.distinctResolvedTickerSessions,
    this.expectedCalibrationErrorPct,
  });

  final int picks;
  final int resolvedCount;
  final double? winRate;
  final double? averageRealizedNetR;
  final double? totalRealizedNetR;
  final double? profitFactor;
  final int forecastedCount;
  final double? brierScore;

  /// Different companies, so the same name in four books is not read as four ideas.
  final int? distinctTickers;
  final int? distinctResolvedTickers;

  /// Distinct ticker-session pairs: the independent-bet count the sample gate reads.
  final int? distinctTickerSessions;
  final int? distinctResolvedTickerSessions;
  final double? expectedCalibrationErrorPct;

  static ActionableRecord fromJson(Map<String, Object?> json) {
    return ActionableRecord(
      picks: readInt(json['picks']) ?? 0,
      resolvedCount: readInt(json['resolvedCount']) ?? 0,
      winRate: readDouble(json['winRate']),
      averageRealizedNetR: readDouble(json['averageRealizedNetR']),
      totalRealizedNetR: readDouble(json['totalRealizedNetR']),
      profitFactor: readDouble(json['profitFactor']),
      forecastedCount: readInt(json['forecastedCount']) ?? 0,
      brierScore: readDouble(json['brierScore']),
      distinctTickers: readInt(json['distinctTickers']),
      distinctResolvedTickers: readInt(json['distinctResolvedTickers']),
      distinctTickerSessions: readInt(json['distinctTickerSessions']),
      distinctResolvedTickerSessions: readInt(
        json['distinctResolvedTickerSessions'],
      ),
      expectedCalibrationErrorPct: readDouble(
        json['expectedCalibrationErrorPct'],
      ),
    );
  }
}

/// Does the printed probability mean what it says?
class ForecastReliability {
  const ForecastReliability({
    this.forecastedCount = 0,
    this.profitBrierScore,
    this.barrierResolvedCount = 0,
    this.targetBrierScore,
    this.expectedCalibrationErrorPct,
    this.realizedWinRate,
    this.realizedWinRateLowerBoundPct,
    this.realizedWinRateUpperBoundPct,
    this.managedExitSharePct,
  });

  final int forecastedCount;
  final double? profitBrierScore;
  final int barrierResolvedCount;

  /// Null when no graded pick was decided by a barrier; 0.25 is a permanent coin flip.
  final double? targetBrierScore;
  final double? expectedCalibrationErrorPct;
  final double? realizedWinRate;
  final double? realizedWinRateLowerBoundPct;
  final double? realizedWinRateUpperBoundPct;

  /// Share of wins that never reached the target — the managed-exit share of the record.
  final double? managedExitSharePct;

  static ForecastReliability fromJson(Map<String, Object?> json) {
    return ForecastReliability(
      forecastedCount: readInt(json['forecastedCount']) ?? 0,
      profitBrierScore: readDouble(json['profitBrierScore']),
      barrierResolvedCount: readInt(json['barrierResolvedCount']) ?? 0,
      targetBrierScore: readDouble(json['targetBrierScore']),
      expectedCalibrationErrorPct: readDouble(
        json['expectedCalibrationErrorPct'],
      ),
      realizedWinRate: readDouble(json['realizedWinRate']),
      realizedWinRateLowerBoundPct: readDouble(
        json['realizedWinRateLowerBoundPct'],
      ),
      realizedWinRateUpperBoundPct: readDouble(
        json['realizedWinRateUpperBoundPct'],
      ),
      managedExitSharePct: readDouble(json['managedExitSharePct']),
    );
  }
}

/// One row of "what actually kills this book", worst total realized R first.
class OutcomeCauseBreakdown {
  const OutcomeCauseBreakdown({
    required this.cause,
    this.count = 0,
    this.gradedCount = 0,
    this.averageRealizedNetR,
    this.totalRealizedNetR,
  });

  final String cause;
  final int count;
  final int gradedCount;
  final double? averageRealizedNetR;
  final double? totalRealizedNetR;

  static OutcomeCauseBreakdown fromJson(Map<String, Object?> json) {
    return OutcomeCauseBreakdown(
      cause: readStringOr(json['cause'], 'NONE'),
      count: readInt(json['count']) ?? 0,
      gradedCount: readInt(json['gradedCount']) ?? 0,
      averageRealizedNetR: readDouble(json['averageRealizedNetR']),
      totalRealizedNetR: readDouble(json['totalRealizedNetR']),
    );
  }
}

/// The forward-outcome scorecard for one horizon.
class SignalScorecard {
  const SignalScorecard({
    required this.horizon,
    this.totalPicks = 0,
    this.resolvedCount = 0,
    this.openCount = 0,
    this.winRate,
    this.averageRealizedNetR,
    this.expectancyR,
    this.profitFactor,
    this.brierScore,
    this.calibration = const <CalibrationBucket>[],
    this.verdicts = const <VerdictBreakdown>[],
    this.recentResolved = const <ResolvedSignal>[],
    this.rankingQuality,
    this.actionableRecord,
    this.reliability,
    this.outcomeCauses = const <OutcomeCauseBreakdown>[],
    this.pricingRuleVersion,
    this.legacyPricingPickCount = 0,
  });

  final String horizon;
  final int totalPicks;
  final int resolvedCount;
  final int openCount;
  final double? winRate;
  final double? averageRealizedNetR;
  final double? expectancyR;
  final double? profitFactor;
  final double? brierScore;
  final List<CalibrationBucket> calibration;
  final List<VerdictBreakdown> verdicts;
  final List<ResolvedSignal> recentResolved;
  final RankingQuality? rankingQuality;
  final ActionableRecord? actionableRecord;
  final ForecastReliability? reliability;
  final List<OutcomeCauseBreakdown> outcomeCauses;
  final String? pricingRuleVersion;
  final int legacyPricingPickCount;

  /// True when the ledger holds nothing to grade — different from grading to zero.
  bool get isEmpty => totalPicks == 0;

  static SignalScorecard fromJson(Map<String, Object?> json) {
    final ranking = readMap(json['rankingQuality']);
    final actionable = readMap(json['actionableRecord']);
    final reliability = readMap(json['reliability']);

    return SignalScorecard(
      horizon: readStringOr(json['horizon'], ''),
      totalPicks: readInt(json['totalPicks']) ?? 0,
      resolvedCount: readInt(json['resolvedCount']) ?? 0,
      openCount: readInt(json['openCount']) ?? 0,
      winRate: readDouble(json['winRate']),
      averageRealizedNetR: readDouble(json['averageRealizedNetR']),
      expectancyR: readDouble(json['expectancyR']),
      profitFactor: readDouble(json['profitFactor']),
      brierScore: readDouble(json['brierScore']),
      calibration: readObjectList(
        json['calibration'],
        CalibrationBucket.fromJson,
      ),
      verdicts: readObjectList(json['verdicts'], VerdictBreakdown.fromJson),
      recentResolved: readObjectList(
        json['recentResolved'],
        ResolvedSignal.fromJson,
      ),
      rankingQuality: ranking == null
          ? null
          : RankingQuality.fromJson(ranking),
      actionableRecord: actionable == null
          ? null
          : ActionableRecord.fromJson(actionable),
      reliability: reliability == null
          ? null
          : ForecastReliability.fromJson(reliability),
      outcomeCauses: readObjectList(
        json['outcomeCauses'],
        OutcomeCauseBreakdown.fromJson,
      ),
      pricingRuleVersion: readString(json['pricingRuleVersion']),
      legacyPricingPickCount: readInt(json['legacyPricingPickCount']) ?? 0,
    );
  }
}
