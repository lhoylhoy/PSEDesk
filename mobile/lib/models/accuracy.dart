import '../core/json_read.dart';
import 'funnel.dart';
import 'scorecard.dart';

/// Cross-horizon accuracy and readiness: `GET /api/signals/accuracy`.
///
/// The live ledger, the endorsed-only record, the funnel lift, the five-year holdout and the
/// latest stored LLM-versus-Quant benchmark, with one PASS/FAIL/PENDING verdict per gate. A
/// gate with no evidence is PENDING, never a silent pass — the app prints that distinction.
/// One readiness gate, with the figures that decided it spelled out in [detail].
class ReadinessGate {
  const ReadinessGate({
    required this.gate,
    required this.status,
    required this.detail,
  });

  final String gate;

  /// `PASS`, `FAIL` or `PENDING`. Earned evidence, negative evidence, and no measurement.
  final String status;
  final String detail;

  static ReadinessGate fromJson(Map<String, Object?> json) {
    return ReadinessGate(
      gate: readStringOr(json['gate'], 'UNKNOWN'),
      status: readStringOr(json['status'], 'PENDING'),
      detail: readStringOr(json['detail'], ''),
    );
  }
}

/// What the desk's own filter bought versus the names it refused, both measured in R.
class FunnelLift {
  const FunnelLift({
    this.picked = const FunnelCohortMetrics(),
    this.modelSkipped = const FunnelCohortMetrics(),
    this.screenExcluded = const FunnelCohortMetrics(),
    this.winRateLiftVsModelSkippedPct,
    this.averageRealizedRLiftVsModelSkipped,
    this.winRateLiftVsScreenExcludedPct,
    this.averageRealizedRLiftVsScreenExcluded,
  });

  final FunnelCohortMetrics picked;
  final FunnelCohortMetrics modelSkipped;
  final FunnelCohortMetrics screenExcluded;
  final double? winRateLiftVsModelSkippedPct;
  final double? averageRealizedRLiftVsModelSkipped;
  final double? winRateLiftVsScreenExcludedPct;
  final double? averageRealizedRLiftVsScreenExcluded;

  static FunnelLift fromJson(Map<String, Object?> json) {
    return FunnelLift(
      picked: _cohort(json['picked']),
      modelSkipped: _cohort(json['modelSkipped']),
      screenExcluded: _cohort(json['screenExcluded']),
      winRateLiftVsModelSkippedPct: readDouble(
        json['winRateLiftVsModelSkippedPct'],
      ),
      averageRealizedRLiftVsModelSkipped: readDouble(
        json['averageRealizedRLiftVsModelSkipped'],
      ),
      winRateLiftVsScreenExcludedPct: readDouble(
        json['winRateLiftVsScreenExcludedPct'],
      ),
      averageRealizedRLiftVsScreenExcluded: readDouble(
        json['averageRealizedRLiftVsScreenExcluded'],
      ),
    );
  }

  static FunnelCohortMetrics _cohort(Object? value) {
    final json = readMap(value);
    return json == null
        ? const FunnelCohortMetrics()
        : FunnelCohortMetrics.fromJson(json);
  }
}

/// The five-year holdout model for one book. Inactive means the prior still prices the book.
class HoldoutAccuracy {
  const HoldoutAccuracy({
    this.hasModel = false,
    this.isActive = false,
    this.status = 'UNTRAINED',
    this.trainedAtUtc,
    this.trainEndDate,
    this.trainSampleCount = 0,
    this.validationSampleCount = 0,
    this.baselineBrierScore,
    this.trainedBrierScore,
    this.validationExpectancyR,
  });

  final bool hasModel;
  final bool isActive;
  final String status;
  final String? trainedAtUtc;
  final String? trainEndDate;
  final int trainSampleCount;
  final int validationSampleCount;
  final double? baselineBrierScore;
  final double? trainedBrierScore;
  final double? validationExpectancyR;

  static HoldoutAccuracy fromJson(Map<String, Object?> json) {
    return HoldoutAccuracy(
      hasModel: readBool(json['hasModel']),
      isActive: readBool(json['isActive']),
      status: readStringOr(json['status'], 'UNTRAINED'),
      trainedAtUtc: readString(json['trainedAtUtc']),
      trainEndDate: readString(json['trainEndDate']),
      trainSampleCount: readInt(json['trainSampleCount']) ?? 0,
      validationSampleCount: readInt(json['validationSampleCount']) ?? 0,
      baselineBrierScore: readDouble(json['baselineBrierScore']),
      trainedBrierScore: readDouble(json['trainedBrierScore']),
      validationExpectancyR: readDouble(json['validationExpectancyR']),
    );
  }
}

/// One side of a stored LLM-versus-Quant benchmark.
class PromptEvalCohort {
  const PromptEvalCohort({
    this.totalPicks = 0,
    this.filledPicks = 0,
    this.fillRate,
    this.winRate,
    this.meanRealizedNetR,
    this.profitFactor,
    this.brierScore,
    this.top3Resolved = 0,
    this.top3WinRate,
    this.top3MeanRealizedNetR,
  });

  final int totalPicks;
  final int filledPicks;
  final double? fillRate;
  final double? winRate;
  final double? meanRealizedNetR;
  final double? profitFactor;
  final double? brierScore;
  final int top3Resolved;
  final double? top3WinRate;
  final double? top3MeanRealizedNetR;

  static PromptEvalCohort fromJson(Map<String, Object?>? json) {
    if (json == null) {
      return const PromptEvalCohort();
    }

    return PromptEvalCohort(
      totalPicks: readInt(json['totalPicks']) ?? 0,
      filledPicks: readInt(json['filledPicks']) ?? 0,
      fillRate: readDouble(json['fillRate']),
      winRate: readDouble(json['winRate']),
      meanRealizedNetR: readDouble(json['meanRealizedNetR']),
      profitFactor: readDouble(json['profitFactor']),
      brierScore: readDouble(json['brierScore']),
      top3Resolved: readInt(json['top3Resolved']) ?? 0,
      top3WinRate: readDouble(json['top3WinRate']),
      top3MeanRealizedNetR: readDouble(json['top3MeanRealizedNetR']),
    );
  }
}

/// One persisted benchmark, re-read from history; a benchmark is evidence, so each is kept.
class LatestLlmBenchmark {
  const LatestLlmBenchmark({
    this.id = 0,
    this.evaluatedAtUtc,
    this.engine = '',
    this.model = '',
    this.lookbackDays = 0,
    this.sessionsRequested = 0,
    this.sessionsEvaluated = 0,
    this.llmSummary = const PromptEvalCohort(),
    this.quantBaselineSummary = const PromptEvalCohort(),
    this.meanSpearmanRho,
    this.deltaWinRatePct,
    this.deltaMeanRealizedNetR,
    this.deltaBrierScore,
    this.totalPromptTokens = 0,
    this.totalCompletionTokens = 0,
    this.totalLatencyMs = 0,
  });

  final int id;
  final String? evaluatedAtUtc;
  final String engine;
  final String model;
  final int lookbackDays;
  final int sessionsRequested;
  final int sessionsEvaluated;
  final PromptEvalCohort llmSummary;
  final PromptEvalCohort quantBaselineSummary;
  final double? meanSpearmanRho;
  final double? deltaWinRatePct;
  final double? deltaMeanRealizedNetR;
  final double? deltaBrierScore;
  final int totalPromptTokens;
  final int totalCompletionTokens;
  final int totalLatencyMs;

  static LatestLlmBenchmark fromJson(Map<String, Object?> json) {
    return LatestLlmBenchmark(
      id: readInt(json['id']) ?? 0,
      evaluatedAtUtc: readString(json['evaluatedAtUtc']),
      engine: readStringOr(json['engine'], ''),
      model: readStringOr(json['model'], ''),
      lookbackDays: readInt(json['lookbackDays']) ?? 0,
      sessionsRequested: readInt(json['sessionsRequested']) ?? 0,
      sessionsEvaluated: readInt(json['sessionsEvaluated']) ?? 0,
      llmSummary: PromptEvalCohort.fromJson(readMap(json['llmSummary'])),
      quantBaselineSummary: PromptEvalCohort.fromJson(
        readMap(json['quantBaselineSummary']),
      ),
      meanSpearmanRho: readDouble(json['meanSpearmanRho']),
      deltaWinRatePct: readDouble(json['deltaWinRatePct']),
      deltaMeanRealizedNetR: readDouble(json['deltaMeanRealizedNetR']),
      deltaBrierScore: readDouble(json['deltaBrierScore']),
      totalPromptTokens: readInt(json['totalPromptTokens']) ?? 0,
      totalCompletionTokens: readInt(json['totalCompletionTokens']) ?? 0,
      totalLatencyMs: readInt(json['totalLatencyMs']) ?? 0,
    );
  }
}

/// One market-call bucket. `BE_SELECTIVE` is neutral: a "do less" call, not a directional bet.
class MarketDirectionCallBucket {
  const MarketDirectionCallBucket({
    required this.call,
    this.calls = 0,
    this.resolvedCalls = 0,
    this.correctCalls = 0,
    this.accuracyPct,
    this.averageForwardReturnPct,
    this.positiveForwardReturnPct,
    this.isNeutral = false,
  });

  final String call;
  final int calls;
  final int resolvedCalls;
  final int correctCalls;
  final double? accuracyPct;
  final double? averageForwardReturnPct;
  final double? positiveForwardReturnPct;
  final bool isNeutral;

  static MarketDirectionCallBucket fromJson(Map<String, Object?> json) {
    return MarketDirectionCallBucket(
      call: readStringOr(json['call'], 'UNKNOWN'),
      calls: readInt(json['calls']) ?? 0,
      resolvedCalls: readInt(json['resolvedCalls']) ?? 0,
      correctCalls: readInt(json['correctCalls']) ?? 0,
      accuracyPct: readDouble(json['accuracyPct']),
      averageForwardReturnPct: readDouble(json['averageForwardReturnPct']),
      positiveForwardReturnPct: readDouble(json['positiveForwardReturnPct']),
      isNeutral: readBool(json['isNeutral']),
    );
  }
}

/// Did the market-direction call actually call the market?
///
/// `measurementStatus` separates "we do not know" from "we were wrong": an unmeasured tape and
/// a losing tape both print 0%, and only the status tells them apart.
class MarketDirectionAccuracy {
  const MarketDirectionAccuracy({
    this.forwardWindowSessions = 0,
    this.totalSnapshots = 0,
    this.resolvedCalls = 0,
    this.correctCalls = 0,
    this.accuracyPct,
    this.calls = const <MarketDirectionCallBucket>[],
    this.measurementStatus = 'UNMEASURABLE',
    this.measurementNote = '',
    this.sessionsWithBenchmarkReturn = 0,
  });

  final int forwardWindowSessions;
  final int totalSnapshots;
  final int resolvedCalls;
  final int correctCalls;
  final double? accuracyPct;
  final List<MarketDirectionCallBucket> calls;
  final String measurementStatus;
  final String measurementNote;
  final int sessionsWithBenchmarkReturn;

  /// True when nothing could be graded, so [accuracyPct] is not a score.
  bool get isMeasured => measurementStatus == 'MEASURED';

  static MarketDirectionAccuracy fromJson(Map<String, Object?> json) {
    return MarketDirectionAccuracy(
      forwardWindowSessions: readInt(json['forwardWindowSessions']) ?? 0,
      totalSnapshots: readInt(json['totalSnapshots']) ?? 0,
      resolvedCalls: readInt(json['resolvedCalls']) ?? 0,
      correctCalls: readInt(json['correctCalls']) ?? 0,
      accuracyPct: readDouble(json['accuracyPct']),
      calls: readObjectList(json['calls'], MarketDirectionCallBucket.fromJson),
      measurementStatus: readStringOr(json['measurementStatus'], 'UNMEASURABLE'),
      measurementNote: readStringOr(json['measurementNote'], ''),
      sessionsWithBenchmarkReturn:
          readInt(json['sessionsWithBenchmarkReturn']) ?? 0,
    );
  }
}

/// One book's half of the accuracy report.
class HorizonAccuracyRow {
  const HorizonAccuracyRow({
    required this.horizon,
    this.totalPicks = 0,
    this.resolvedCount = 0,
    this.openCount = 0,
    this.winRate,
    this.expectancyR,
    this.profitFactor,
    this.forecastedCount = 0,
    this.brierScore,
    this.expectedCalibrationErrorPct,
    this.endorsed,
    this.funnelLift = const FunnelLift(),
    this.holdout = const HoldoutAccuracy(),
    this.latestLlmEval,
    this.gates = const <ReadinessGate>[],
    this.verdict = 'UNPROVEN',
  });

  final String horizon;
  final int totalPicks;
  final int resolvedCount;
  final int openCount;
  final double? winRate;
  final double? expectancyR;
  final double? profitFactor;
  final int forecastedCount;
  final double? brierScore;
  final double? expectedCalibrationErrorPct;

  /// `TRADE` + `SMALL_SIZE` only; null until at least one endorsed pick resolves.
  final ActionableRecord? endorsed;
  final FunnelLift funnelLift;
  final HoldoutAccuracy holdout;
  final LatestLlmBenchmark? latestLlmEval;
  final List<ReadinessGate> gates;

  /// `PROVEN`, `UNPROVEN` or `FAILING`.
  final String verdict;

  static HorizonAccuracyRow fromJson(Map<String, Object?> json) {
    final endorsed = readMap(json['endorsed']);
    final lift = readMap(json['funnelLift']);
    final holdout = readMap(json['holdout']);
    final llm = readMap(json['latestLlmEval']);

    return HorizonAccuracyRow(
      horizon: readStringOr(json['horizon'], ''),
      totalPicks: readInt(json['totalPicks']) ?? 0,
      resolvedCount: readInt(json['resolvedCount']) ?? 0,
      openCount: readInt(json['openCount']) ?? 0,
      winRate: readDouble(json['winRate']),
      expectancyR: readDouble(json['expectancyR']),
      profitFactor: readDouble(json['profitFactor']),
      forecastedCount: readInt(json['forecastedCount']) ?? 0,
      brierScore: readDouble(json['brierScore']),
      expectedCalibrationErrorPct: readDouble(
        json['expectedCalibrationErrorPct'],
      ),
      endorsed: endorsed == null ? null : ActionableRecord.fromJson(endorsed),
      funnelLift: lift == null ? const FunnelLift() : FunnelLift.fromJson(lift),
      holdout: holdout == null
          ? const HoldoutAccuracy()
          : HoldoutAccuracy.fromJson(holdout),
      latestLlmEval: llm == null ? null : LatestLlmBenchmark.fromJson(llm),
      gates: readObjectList(json['gates'], ReadinessGate.fromJson),
      verdict: readStringOr(json['verdict'], 'UNPROVEN'),
    );
  }
}

/// The whole report.
class AccuracyReport {
  const AccuracyReport({
    this.asOfDate = '',
    this.generatedAtUtc,
    this.overallVerdict = 'UNPROVEN',
    this.horizons = const <HorizonAccuracyRow>[],
    this.overallGates = const <ReadinessGate>[],
    this.marketDirection = const MarketDirectionAccuracy(),
  });

  final String asOfDate;
  final String? generatedAtUtc;
  final String overallVerdict;
  final List<HorizonAccuracyRow> horizons;
  final List<ReadinessGate> overallGates;
  final MarketDirectionAccuracy marketDirection;

  /// The gates that failed on real evidence, so the screen can name what stands in the way.
  int get failedGateCount =>
      overallGates.where((gate) => gate.status == 'FAIL').length;

  static AccuracyReport fromJson(Map<String, Object?> json) {
    final direction = readMap(json['marketDirection']);

    return AccuracyReport(
      asOfDate: readStringOr(json['asOfDate'], ''),
      generatedAtUtc: readString(json['generatedAtUtc']),
      overallVerdict: readStringOr(json['overallVerdict'], 'UNPROVEN'),
      horizons: readObjectList(json['horizons'], HorizonAccuracyRow.fromJson),
      overallGates: readObjectList(json['overallGates'], ReadinessGate.fromJson),
      marketDirection: direction == null
          ? const MarketDirectionAccuracy()
          : MarketDirectionAccuracy.fromJson(direction),
    );
  }
}
