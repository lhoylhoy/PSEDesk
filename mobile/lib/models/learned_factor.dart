import '../core/json_read.dart';

/// One learned factor, ranked by how far one standard deviation of it moves the odds.
///
/// Shared by the model report card (`GET /api/signals/model`) and the desk's memory
/// (`GET /api/signals/desk-memory`): both read the same promoted weights, so the app
/// parses them once rather than twice with two spellings.
class LearnedFactorWeight {
  const LearnedFactorWeight({
    required this.feature,
    required this.label,
    this.weight,
    this.normalizedImpactPct,
    this.direction = '',
  });

  final String feature;

  /// The human name the desk prints for [feature].
  final String label;
  final double? weight;
  final double? normalizedImpactPct;

  /// `positive`, `negative` or the server's own word for the factor's sign.
  final String direction;

  static LearnedFactorWeight fromJson(Map<String, Object?> json) {
    return LearnedFactorWeight(
      feature: readStringOr(json['feature'], ''),
      label: readString(json['label']) ?? readStringOr(json['feature'], '—'),
      weight: readDouble(json['weight']),
      normalizedImpactPct: readDouble(json['normalizedImpactPct']),
      direction: readStringOr(json['direction'], ''),
    );
  }
}
