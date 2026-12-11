import '../core/json_read.dart';
import 'learned_factor.dart';

/// The held-out report card on the horizon's logistic model: `GET /api/signals/model`.
///
/// `UNTRAINED` means no fit exists yet; `PRIOR_FALLBACK` means a fit was rejected out of
/// sample, so the deterministic prior still prices every pick; only `LEARNED` may tilt the
/// odds. A rejected fit is still returned — with [isActive] false — so the screen can
/// explain why the prior prices rather than hiding it.
class TrainedModelSummary {
  const TrainedModelSummary({
    required this.horizon,
    this.status = 'UNTRAINED',
    this.isActive = false,
    this.trainedAtUtc,
    this.trainStartDate,
    this.trainEndDate,
    this.validationStartDate,
    this.validationEndDate,
    this.trainSampleCount = 0,
    this.validationSampleCount = 0,
    this.embargoBars = 0,
    this.baselineBrierScore,
    this.trainedBrierScore,
    this.brierImprovementPct,
    this.baselineLogLoss,
    this.trainedLogLoss,
    this.validationWinRate,
    this.validationExpectancyR,
    this.validationProfitFactor,
    this.optimalKellyFractionMultiplier,
    this.weights = const <LearnedFactorWeight>[],
    this.summary = '',
    this.expectedCalibrationError,
    this.policyExpectancyR,
    this.validationFoldCount,
  });

  final String horizon;
  final String status;
  final bool isActive;
  final String? trainedAtUtc;
  final String? trainStartDate;
  final String? trainEndDate;
  final String? validationStartDate;
  final String? validationEndDate;
  final int trainSampleCount;
  final int validationSampleCount;
  final int embargoBars;
  final double? baselineBrierScore;
  final double? trainedBrierScore;
  final double? brierImprovementPct;
  final double? baselineLogLoss;
  final double? trainedLogLoss;
  final double? validationWinRate;
  final double? validationExpectancyR;
  final double? validationProfitFactor;

  /// Learned fraction of full Kelly in [0.15, 0.35]; 0.25 leaves Quarter-Kelly untouched.
  final double? optimalKellyFractionMultiplier;
  final List<LearnedFactorWeight> weights;

  /// The desk's own sentence about this fit, printed verbatim.
  final String summary;
  final double? expectedCalibrationError;
  final double? policyExpectancyR;
  final int? validationFoldCount;

  /// The prior prices the book: either nothing is fitted, or the fit was rejected.
  bool get priorPrices => !isActive || status != 'LEARNED';

  static TrainedModelSummary fromJson(Map<String, Object?> json) {
    return TrainedModelSummary(
      horizon: readStringOr(json['horizon'], ''),
      status: readStringOr(json['status'], 'UNTRAINED'),
      isActive: readBool(json['isActive']),
      trainedAtUtc: readString(json['trainedAtUtc']),
      trainStartDate: readString(json['trainStartDate']),
      trainEndDate: readString(json['trainEndDate']),
      validationStartDate: readString(json['validationStartDate']),
      validationEndDate: readString(json['validationEndDate']),
      trainSampleCount: readInt(json['trainSampleCount']) ?? 0,
      validationSampleCount: readInt(json['validationSampleCount']) ?? 0,
      embargoBars: readInt(json['embargoBars']) ?? 0,
      baselineBrierScore: readDouble(json['baselineBrierScore']),
      trainedBrierScore: readDouble(json['trainedBrierScore']),
      brierImprovementPct: readDouble(json['brierImprovementPct']),
      baselineLogLoss: readDouble(json['baselineLogLoss']),
      trainedLogLoss: readDouble(json['trainedLogLoss']),
      validationWinRate: readDouble(json['validationWinRate']),
      validationExpectancyR: readDouble(json['validationExpectancyR']),
      validationProfitFactor: readDouble(json['validationProfitFactor']),
      optimalKellyFractionMultiplier: readDouble(
        json['optimalKellyFractionMultiplier'],
      ),
      weights: readObjectList(json['weights'], LearnedFactorWeight.fromJson),
      summary: readStringOr(json['summary'], ''),
      expectedCalibrationError: readDouble(json['expectedCalibrationError']),
      policyExpectancyR: readDouble(json['policyExpectancyR']),
      validationFoldCount: readInt(json['validationFoldCount']),
    );
  }
}
