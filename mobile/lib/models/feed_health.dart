import '../core/json_read.dart';

/// Which upstream the desk depends on. `Unknown` means the process has not observed it since
/// it started — which is different from a feed that answered badly.
enum FeedStatus { unknown, ok, degraded, failed }

FeedStatus feedStatusFromWire(Object? value) {
  return switch (readString(value)?.toLowerCase()) {
    'ok' => FeedStatus.ok,
    'degraded' => FeedStatus.degraded,
    'failed' => FeedStatus.failed,
    _ => FeedStatus.unknown,
  };
}

/// What one upstream did during the last run: `GET /api/health/feeds`.
///
/// Counters are run-scoped (the server resets them when a run begins) so this describes the
/// session an operator is asking about; the timestamps are process-wide, so staleness survives
/// a quiet day with no run.
class FeedHealthEntry {
  const FeedHealthEntry({
    required this.source,
    required this.status,
    this.successes = 0,
    this.failures = 0,
    this.skips = 0,
    this.degradedObservations = 0,
    this.lastItemCount = 0,
    this.lastSuccessUtc,
    this.lastFailureUtc,
    this.lastObservedUtc,
    this.lastDetail,
  });

  final String source;
  final FeedStatus status;
  final int successes;
  final int failures;
  final int skips;
  final int degradedObservations;
  final int lastItemCount;
  final String? lastSuccessUtc;
  final String? lastFailureUtc;
  final String? lastObservedUtc;
  final String? lastDetail;

  /// True when the feed answered, so the row is not read as a silent failure.
  bool get answered => status == FeedStatus.ok;

  static FeedHealthEntry fromJson(Map<String, Object?> json) {
    return FeedHealthEntry(
      source: readStringOr(json['source'], 'UNKNOWN'),
      status: feedStatusFromWire(json['status']),
      successes: readInt(json['successes']) ?? 0,
      failures: readInt(json['failures']) ?? 0,
      skips: readInt(json['skips']) ?? 0,
      degradedObservations: readInt(json['degradedObservations']) ?? 0,
      lastItemCount: readInt(json['lastItemCount']) ?? 0,
      lastSuccessUtc: readString(json['lastSuccessUtc']),
      lastFailureUtc: readString(json['lastFailureUtc']),
      lastObservedUtc: readString(json['lastObservedUtc']),
      lastDetail: readString(json['lastDetail']),
    );
  }
}

/// The configuration facts that decide whether an `Unknown` is expected or a problem.
class FeedHealthConfiguration {
  const FeedHealthConfiguration({
    this.pseEdgeHistoryEnabled = false,
    this.quotationReportTemplates = 0,
    this.embeddingsConfigured = false,
    this.embeddingModel = '',
  });

  final bool pseEdgeHistoryEnabled;
  final int quotationReportTemplates;
  final bool embeddingsConfigured;
  final String embeddingModel;

  static FeedHealthConfiguration fromJson(Map<String, Object?>? json) {
    if (json == null) {
      return const FeedHealthConfiguration();
    }

    return FeedHealthConfiguration(
      pseEdgeHistoryEnabled: readBool(json['pseEdgeHistoryEnabled']),
      quotationReportTemplates: readInt(json['quotationReportTemplates']) ?? 0,
      embeddingsConfigured: readBool(json['embeddingsConfigured']),
      embeddingModel: readStringOr(json['embeddingModel'], ''),
    );
  }
}

/// The operator's answer to "is the desk actually reading the market?".
class FeedHealthReport {
  const FeedHealthReport({
    this.observedUtc,
    this.overallStatus = FeedStatus.unknown,
    this.storedFactsAvailable = false,
    this.latestStoredSessionDate,
    this.storedSessionCount = 0,
    this.storedFactsDetail,
    this.configuration = const FeedHealthConfiguration(),
    this.feeds = const <FeedHealthEntry>[],
  });

  final String? observedUtc;
  final FeedStatus overallStatus;
  final bool storedFactsAvailable;
  final String? latestStoredSessionDate;
  final int storedSessionCount;
  final String? storedFactsDetail;
  final FeedHealthConfiguration configuration;
  final List<FeedHealthEntry> feeds;

  /// The feeds that did not answer well, which is the list an operator acts on.
  List<FeedHealthEntry> get degradedFeeds =>
      feeds.where((feed) => !feed.answered).toList(growable: false);

  static FeedHealthReport fromJson(Map<String, Object?> json) {
    return FeedHealthReport(
      observedUtc: readString(json['observedUtc']),
      overallStatus: feedStatusFromWire(json['overallStatus']),
      storedFactsAvailable: readBool(json['storedFactsAvailable']),
      latestStoredSessionDate: readString(json['latestStoredSessionDate']),
      storedSessionCount: readInt(json['storedSessionCount']) ?? 0,
      storedFactsDetail: readString(json['storedFactsDetail']),
      configuration: FeedHealthConfiguration.fromJson(
        readMap(json['configuration']),
      ),
      feeds: readObjectList(json['feeds'], FeedHealthEntry.fromJson),
    );
  }
}
