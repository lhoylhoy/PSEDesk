import '../core/json_read.dart';
import 'api_config.dart';

/// A failed desk call, carrying enough context to explain itself without dumping
/// HTTP trivia on the reader.
///
/// The wording mirrors `describeFriendlyError` in the terminal: a **title plus an
/// action** ("the desk could not reach the price feed — try again"), with the raw
/// server text kept for a *Technical details* disclosure. A cached payload is never
/// replaced by an error page; the caller keeps the last good data and shows a line.
class DeskApiException implements Exception {
  const DeskApiException({
    required this.status,
    this.title,
    this.detail,
    this.baseUrl = '',
    this.retryAfterSeconds,
    this.kind = DeskApiFailure.http,
  });

  /// The HTTP status, or `0` for a transport failure.
  final int status;
  final String? title;
  final String? detail;
  final String baseUrl;
  final int? retryAfterSeconds;
  final DeskApiFailure kind;

  bool get isOffline => kind == DeskApiFailure.offline || status == 0;

  factory DeskApiException.offline({required String baseUrl, Object? cause}) {
    return DeskApiException(
      status: 0,
      title: 'API offline',
      detail: cause?.toString(),
      baseUrl: baseUrl,
      kind: DeskApiFailure.offline,
    );
  }

  factory DeskApiException.malformed({
    required String baseUrl,
    String? detail,
  }) {
    return DeskApiException(
      status: -1,
      title: 'Unexpected answer',
      detail: detail,
      baseUrl: baseUrl,
      kind: DeskApiFailure.malformed,
    );
  }

  /// Builds the error from an RFC 7807 `ProblemDetails` body when the API sent one.
  factory DeskApiException.fromProblem({
    required int status,
    required String baseUrl,
    Map<String, Object?>? problem,
    String? retryAfter,
  }) {
    final header = retryAfter == null ? null : int.tryParse(retryAfter.trim());

    return DeskApiException(
      status: status,
      title: readString(problem?['title']),
      detail: readString(problem?['detail']),
      baseUrl: baseUrl,
      retryAfterSeconds: header ?? readInt(problem?['retryAfterSeconds']),
      kind: DeskApiFailure.http,
    );
  }

  /// The short line the UI prints as a heading.
  String get friendlyTitle {
    if (isOffline) {
      return 'The desk could not reach the price feed';
    }

    if (kind == DeskApiFailure.malformed) {
      return 'Unexpected answer';
    }

    return switch (status) {
      400 => 'The desk needs one more setting',
      401 => 'The desk needs its operator key',
      403 => 'The desk refused this request',
      404 => 'Nothing stored for that request yet',
      409 => 'The desk is already working',
      429 => 'The desk is busy right now',
      499 => 'The request was cancelled',
      502 => 'The model could not produce a usable book',
      503 => 'The price feed is unavailable',
      >= 500 => 'The desk hit an unexpected error',
      _ => 'The desk answered with an error',
    };
  }

  /// The sentence that tells the reader what to do next.
  String get friendlyMessage {
    if (isOffline) {
      final origin = baseUrl.isEmpty ? ApiConfig.defaultBaseUrl : baseUrl;
      return 'Check your internet connection and that the API is running at $origin '
          '(dotnet run --project backend/src/PseSignalDesk.WebApi), then try again.';
    }

    if (kind == DeskApiFailure.malformed) {
      // A shape the app cannot read is a version mismatch, not a market event, so
      // say so instead of implying the desk is broken.
      return 'The desk answered with something this app could not read, so nothing was '
          'shown. If the API was upgraded recently, update the app to match it.';
    }

    final server = detail ?? title;

    return switch (status) {
      400 =>
        server ??
            'The run is missing a required setting (usually OLLAMA_API_KEY).',
      401 => 'This deployment requires the shared operator key. Add it in the desk settings.',
      403 =>
        'The API ships in PersonalLocal mode: it only answers this machine. '
            'Run the app on the same host as the API, or have the operator choose a licensed '
            'deployment deliberately.',
      404 =>
        server ?? 'The desk has not stored a book for that session or ticker.',
      409 =>
        server ?? 'Another desk job is running. Try again when it finishes.',
      429 => _rateLimited(server),
      502 => server ?? 'The ranking failed its own validation, so nothing was persisted. Re-run the desk.',
      503 => server ?? 'Yahoo Finance or PSE Edge did not answer. The desk stores no synthetic prices.',
      _ => server ?? 'Try again, and check the API log if it keeps failing.',
    };
  }

  /// A busy desk still says *when* to come back, even when the server wrote its own
  /// detail — dropping the `Retry-After` hint would leave the reader guessing.
  String _rateLimited(String? server) {
    final retry = retryAfterSeconds == null
        ? 'Try again later.'
        : 'Retry in ${retryAfterSeconds}s.';

    return server == null
        ? 'The hourly ceiling for this action was reached. $retry'
        : '$server $retry';
  }

  @override
  String toString() {
    final parts = <String>[
      'DeskApiException(status: $status',
      if (title != null) 'title: $title',
      if (detail != null) 'detail: $detail',
    ];

    return '${parts.join(', ')})';
  }
}

/// Which layer failed, so the UI can pick the right remedy.
enum DeskApiFailure { http, offline, malformed }
