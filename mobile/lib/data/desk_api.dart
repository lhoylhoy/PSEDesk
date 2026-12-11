import 'dart:async';
import 'dart:convert';

import 'package:http/http.dart' as http;

import '../core/horizons.dart';
import '../core/json_read.dart';
import '../models/accuracy.dart';
import '../models/backtest.dart';
import '../models/desk_memory.dart';
import '../models/feed_health.dart';
import '../models/funnel.dart';
import '../models/latest_signals.dart';
import '../models/macro_event.dart';
import '../models/model_report.dart';
import '../models/portfolio_summary.dart';
import '../models/research.dart';
import '../models/scorecard.dart';
import '../models/screener.dart';
import '../models/signal_run.dart';
import '../models/ticker_history.dart';
import 'api_config.dart';
import 'desk_api_exception.dart';

/// A typed client over the desk's endpoints.
///
/// It is deliberately thin: the API owns every invariant, so this class only
/// builds a URL, sends the operator key when one is configured, and turns a
/// failure into a [DeskApiException] the UI can explain. No caching, no retries,
/// no re-derivation of a number.
///
/// Every method is a `GET` except [runNow] — the scan the reader confirms — and
/// even that only says *price this now*: the desk downloads the tape, ranks it and
/// returns the same book every other read would have returned.
class DeskApi {
  DeskApi({
    required this.config,
    http.Client? client,
    this.timeout = const Duration(seconds: 45),
    this.scanTimeout = defaultScanTimeout,
  }) : _client = client ?? http.Client(),
       _ownsClient = client == null;

  /// A scan downloads a whole session and buys a model call, so it cannot share the
  /// read ceiling. The desk's own budget is minutes (its model call alone may run
  /// 180–300 s), so the client waits longer than the server ever should.
  static const Duration defaultScanTimeout = Duration(minutes: 12);

  final ApiConfig config;
  final Duration timeout;
  final Duration scanTimeout;
  final http.Client _client;
  final bool _ownsClient;

  /// `GET /api/signals/latest` — the newest stored book for one horizon.
  Future<LatestSignalsResponse> latest(Horizon horizon) {
    return _getJson(
      '/api/signals/latest?horizon=${Uri.encodeQueryComponent(horizon.wire)}',
    ).then((json) => LatestSignalsResponse.fromJson(json));
  }

  /// `GET /api/signals/by-date` — one stored session, chosen by date.
  Future<LatestSignalsResponse> byDate(String date, Horizon horizon) {
    final query = Uri.encodeQueryComponent(date);
    return _getJson(
      '/api/signals/by-date?date=$query&horizon=${Uri.encodeQueryComponent(horizon.wire)}',
    ).then((json) => LatestSignalsResponse.fromJson(json));
  }

  /// `POST /api/signals/run-now` — asks the desk to price one book from the live tape.
  ///
  /// This is the client's only write, and the only call that spends model credit.
  /// `force` defaults to `true` because a scan the reader asked for must actually
  /// re-price: without it the server answers with the stored book (`reused: true`)
  /// and neither the feed nor the model is touched, which is the opposite of what
  /// pressing Scan means.
  Future<SignalRun> runNow(Horizon horizon, {bool force = true}) {
    return _postJson(
      '/api/signals/run-now?horizon=${Uri.encodeQueryComponent(horizon.wire)}'
      '&force=$force',
    ).then((json) {
      final run = SignalRun.fromJson(json);

      // A run-now always returns a dated book. An empty answer is a shape this app
      // cannot read, not a session that priced nothing.
      if (run == null || run.runDate.isEmpty) {
        throw DeskApiException.malformed(
          baseUrl: config.baseUrl,
          detail: 'The scan answered without a book.',
        );
      }

      return run;
    });
  }

  /// `GET /api/research/catalog` — the exchange directory, for company-name search.
  Future<List<CatalogStock>> catalog() async {
    final body = await _getBody('/api/research/catalog');
    final decoded = jsonDecode(body);
    if (decoded is! List) {
      throw DeskApiException.malformed(
        baseUrl: config.baseUrl,
        detail: 'Expected a catalog array.',
      );
    }

    return decoded
        .whereType<Map<String, Object?>>()
        .map(CatalogStock.fromJson)
        .toList(growable: false);
  }

  /// `GET /api/research/{ticker}` — an on-demand plan priced from the live series.
  Future<TickerResearch> research(
    String query, {
    Horizon horizon = Horizon.week,
    double? averageCost,
    int? shares,
  }) {
    final params = <String>[
      'horizon=${Uri.encodeQueryComponent(horizon.wire)}',
    ];
    if (averageCost != null) {
      params.add('averageCost=$averageCost');
    }
    if (shares != null) {
      params.add('shares=$shares');
    }

    // The API keys its directory by upper-case ticker, so normalise here rather
    // than depending on the server's casing rules.
    final symbol = Uri.encodeComponent(query.trim().toUpperCase());
    return _getJson('/api/research/$symbol?${params.join('&')}')
        .then(TickerResearch.fromJson);
  }

  /// `GET /health` — the liveness answer, used by the settings sheet's test button.
  Future<void> ping() => _getBody('/health');

  /// `GET /api/signals/scorecard` — the desk grading its own forward ledger.
  Future<SignalScorecard> scorecard(Horizon horizon) {
    return _getJson('/api/signals/scorecard?${_horizonQuery(horizon)}')
        .then(SignalScorecard.fromJson);
  }

  /// `GET /api/signals/funnel` — every name the screen evaluated, refused ones included.
  Future<SignalFunnelAudit> funnel(Horizon horizon) {
    return _getJson('/api/signals/funnel?${_horizonQuery(horizon)}')
        .then(SignalFunnelAudit.fromJson);
  }

  /// `GET /api/signals/accuracy` — the cross-horizon readiness report.
  Future<AccuracyReport> accuracy() {
    return _getJson('/api/signals/accuracy').then(AccuracyReport.fromJson);
  }

  /// `GET /api/signals/model` — the held-out report card on the horizon's model.
  ///
  /// The endpoint answers an array; one horizon asks for one, no horizon asks for all four.
  Future<List<TrainedModelSummary>> models({Horizon? horizon}) {
    final query = horizon == null ? '' : '?${_horizonQuery(horizon)}';
    return _getList('/api/signals/model$query').then(
      (items) =>
          items.map(TrainedModelSummary.fromJson).toList(growable: false),
    );
  }

  /// `GET /api/signals/backtest` — a causal walk-forward replay of the horizon's rules.
  Future<BacktestResult> backtest(Horizon horizon, {int? lookbackDays}) {
    final lookback = lookbackDays == null ? '' : '&lookbackDays=$lookbackDays';
    return _getJson('/api/signals/backtest?${_horizonQuery(horizon)}$lookback')
        .then(BacktestResult.fromJson);
  }

  /// `GET /api/signals/desk-memory` — the desk's memory of its own graded results.
  Future<DeskMemorySummary> deskMemory(Horizon horizon) {
    return _getJson('/api/signals/desk-memory?${_horizonQuery(horizon)}')
        .then(DeskMemorySummary.fromJson);
  }

  /// `GET /api/health/feeds` — which upstream answered, which degraded, which is off.
  Future<FeedHealthReport> feedHealth() {
    return _getJson('/api/health/feeds').then(FeedHealthReport.fromJson);
  }

  /// `GET /api/signals/macro-calendar` — the events the run prompt was told are coming.
  Future<List<MacroCalendarEvent>> macroCalendar({String? from, String? to}) {
    final params = <String>[
      if (from != null) 'from=${Uri.encodeQueryComponent(from)}',
      if (to != null) 'to=${Uri.encodeQueryComponent(to)}',
    ];
    final query = params.isEmpty ? '' : '?${params.join('&')}';
    return _getList('/api/signals/macro-calendar$query').then(
      (items) => items.map(MacroCalendarEvent.fromJson).toList(growable: false),
    );
  }

  /// `GET /api/research/screener` — the valuation-and-factor universe for one session.
  ///
  /// An unranked lookup table: the server publishes the rows and the sector medians the
  /// valuation tags were read against, and the app sorts nothing on its own.
  Future<ScreenerUniverseResponse> screener(Horizon horizon, {String? date}) {
    final params = <String>[
      'horizon=${Uri.encodeQueryComponent(horizon.wire)}',
      if (date != null) 'date=${Uri.encodeQueryComponent(date)}',
    ];
    return _getJson('/api/research/screener?${params.join('&')}')
        .then(ScreenerUniverseResponse.fromJson);
  }

  /// `GET /api/signals/ticker/{symbol}/history` — every session a name was published in.
  Future<TickerHistory> tickerHistory(String ticker, Horizon horizon) {
    final symbol = Uri.encodeComponent(ticker.trim().toUpperCase());
    return _getJson(
      '/api/signals/ticker/$symbol/history?${_horizonQuery(horizon)}',
    ).then(TickerHistory.fromJson);
  }

  /// `GET /api/portfolio` — the paper book, marked to the latest stored session.
  Future<PortfolioSummary> portfolio() {
    return _getJson('/api/portfolio').then(PortfolioSummary.fromJson);
  }

  String _horizonQuery(Horizon horizon) =>
      'horizon=${Uri.encodeQueryComponent(horizon.wire)}';

  /// Reads a top-level JSON array, where a non-array answer is malformed rather than empty.
  Future<List<Map<String, Object?>>> _getList(String path) async {
    final body = await _getBody(path);
    final decoded = jsonDecode(body);
    if (decoded is! List) {
      throw DeskApiException.malformed(
        baseUrl: config.baseUrl,
        detail: 'Expected a JSON array for $path.',
      );
    }

    return decoded
        .map(readMap)
        .whereType<Map<String, Object?>>()
        .toList(growable: false);
  }

  /// Frees the socket pool. Injected clients stay open, because the test that
  /// supplied one still owns it.
  void close() {
    if (_ownsClient) {
      _client.close();
    }
  }

  Future<Map<String, Object?>> _getJson(String path) async =>
      _decodeJsonObject(await _getBody(path), path);

  Future<Map<String, Object?>> _postJson(String path) async =>
      _decodeJsonObject(await _postBody(path), path);

  /// A JSON object, or the typed failure the caller can explain. An empty body is an
  /// empty object, which every model reads as "unreported", never as zero.
  Map<String, Object?> _decodeJsonObject(String body, String path) {
    if (body.trim().isEmpty) {
      return const <String, Object?>{};
    }

    final decoded = jsonDecode(body);
    if (decoded is! Map) {
      throw DeskApiException.malformed(
        baseUrl: config.baseUrl,
        detail: 'Expected a JSON object for $path.',
      );
    }

    return decoded.map((key, value) => MapEntry(key.toString(), value));
  }

  /// A read. Every endpoint but the scan is one of these.
  Future<String> _getBody(String path) => _sendBody('GET', path);

  /// The write: a scan spends minutes and model credit, so it has its own ceiling.
  Future<String> _postBody(String path) =>
      _sendBody('POST', path, timeout: scanTimeout);

  /// One request path for reads and the one write, so a scan failure is explained
  /// exactly like a read failure instead of leaking a different shape.
  Future<String> _sendBody(
    String method,
    String path, {
    Duration? timeout,
  }) async {
    final uri = config.uri(path);
    final headers = <String, String>{
      'Accept': 'application/json',
      if (config.operatorKey.isNotEmpty) 'X-Operator-Key': config.operatorKey,
    };

    http.Response response;
    try {
      final request = http.Request(method, uri)..headers.addAll(headers);
      final streamed = await _client
          .send(request)
          .timeout(timeout ?? this.timeout);
      response = await http.Response.fromStream(streamed);
    } on TimeoutException catch (error) {
      throw DeskApiException.offline(baseUrl: config.baseUrl, cause: error);
    } catch (error) {
      // A refused connection, DNS failure or a blocked socket all mean the same
      // thing to the reader: the desk is not reachable right now.
      throw DeskApiException.offline(baseUrl: config.baseUrl, cause: error);
    }

    if (response.statusCode == 204) {
      return '';
    }

    if (response.statusCode < 200 || response.statusCode >= 300) {
      throw DeskApiException.fromProblem(
        status: response.statusCode,
        baseUrl: config.baseUrl,
        problem: _decodeProblem(response.body),
        retryAfter: response.headers['retry-after'],
      );
    }

    return response.body;
  }

  Map<String, Object?>? _decodeProblem(String body) {
    if (body.trim().isEmpty) {
      return null;
    }

    try {
      final decoded = jsonDecode(body);
      if (decoded is Map) {
        return decoded.map((key, value) => MapEntry(key.toString(), value));
      }
    } on FormatException {
      return null;
    }

    return null;
  }
}
