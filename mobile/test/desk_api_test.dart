import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:psedesk_app/core/horizons.dart';
import 'package:psedesk_app/data/api_config.dart';
import 'package:psedesk_app/data/desk_api.dart';
import 'package:psedesk_app/data/desk_api_exception.dart';

/// A configured client plus the requests it actually sent, so each test can assert
/// the wire contract (path, query, headers) as well as the parsed result.
({DeskApi api, List<http.BaseRequest> sent}) apiReturning(
  http.Response Function(http.Request request) handler, {
  String operatorKey = '',
}) {
  final sent = <http.BaseRequest>[];
  final client = MockClient((request) async {
    sent.add(request);
    return handler(request);
  });

  return (
    api: DeskApi(
      config: ApiConfig(
        baseUrl: 'http://127.0.0.1:5236',
        operatorKey: operatorKey,
      ),
      client: client,
      timeout: const Duration(seconds: 5),
    ),
    sent: sent,
  );
}

http.Response json(Object? body, {int status = 200}) {
  return http.Response(
    jsonEncode(body),
    status,
    headers: <String, String>{'content-type': 'application/json'},
  );
}

/// Runs a call that must fail and hands back the typed failure.
Future<DeskApiException> failureOf(Future<Object?> action) async {
  try {
    final value = await action;
    fail('expected a DeskApiException, got $value');
  } on DeskApiException catch (error) {
    return error;
  }
}

void main() {
  group('signals reads', () {
    test('the latest book asks for the horizon wire value', () async {
      final harness = apiReturning(
        (_) => json(<String, Object?>{
          'run': <String, Object?>{
            'runDate': '2026-11-24',
            'horizon': 'WEEK',
            'items': <Object?>[
              <String, Object?>{'ticker': 'SM', 'edgeVerdict': 'TRADE'},
            ],
            'tradeCount': 1,
          },
        }),
      );

      final response = await harness.api.latest(Horizon.month);

      expect(harness.sent.single.url.path, '/api/signals/latest');
      expect(harness.sent.single.url.queryParameters['horizon'], 'MONTH');
      expect(response.run?.items.single.ticker, 'SM');
      expect(response.run?.buyableCount, 1);
    });

    test('by-date sends the session and the horizon together', () async {
      final harness = apiReturning((_) => json(const <String, Object?>{}));

      await harness.api.byDate('2026-11-20', Horizon.day);

      final uri = harness.sent.single.url;
      expect(uri.path, '/api/signals/by-date');
      expect(uri.queryParameters, <String, String>{
        'date': '2026-11-20',
        'horizon': 'DAY',
      });
    });

    test('a 204 reads as an empty payload, not a crash', () async {
      final harness = apiReturning((_) => http.Response('', 204));

      final response = await harness.api.latest(Horizon.week);

      expect(response.run, isNull);
      expect(response.hasStoredRun, isFalse);
    });
  });

  group('scan', () {
    Map<String, Object?> runBody({String horizon = 'WEEK'}) {
      return <String, Object?>{
        'runDate': '2026-12-10',
        'horizon': horizon,
        'recommendedCashPct': 40,
        'tradeCount': 1,
        'smallSizeCount': 0,
        'watchOnlyCount': 0,
        'items': <Object?>[
          <String, Object?>{'ticker': 'SM', 'edgeVerdict': 'TRADE'},
        ],
        'reused': false,
      };
    }

    test('the scan is the one write: a forced POST for the horizon', () async {
      final harness = apiReturning((_) => json(runBody(horizon: 'MONTH')));

      final run = await harness.api.runNow(Horizon.month);

      final request = harness.sent.single;
      expect(request.method, 'POST');
      expect(request.url.path, '/api/signals/run-now');
      expect(request.url.queryParameters, <String, String>{
        'horizon': 'MONTH',
        'force': 'true',
      });
      expect(run.runDate, '2026-12-10');
      expect(run.horizon, 'MONTH');
      expect(run.items.single.ticker, 'SM');
      expect(run.reused, isFalse);
    });

    test(
      'a busy desk keeps its ProblemDetails so it can be explained',
      () async {
        final harness = apiReturning(
          (_) => json(<String, Object?>{
            'title': 'Desk busy',
            'detail': 'Another desk job is running.',
          }, status: 409),
        );

        final error = await failureOf(harness.api.runNow(Horizon.week));

        expect(error.status, 409);
        expect(error.detail, 'Another desk job is running.');
      },
    );

    test(
      'an answer without a book is malformed, not an empty session',
      () async {
        final harness = apiReturning((_) => http.Response('{}', 200));

        final error = await failureOf(harness.api.runNow(Horizon.week));

        expect(error.kind, DeskApiFailure.malformed);
      },
    );
  });

  group('research reads', () {
    test(
      'the catalog parses a bare array and ignores non-object rows',
      () async {
        final harness = apiReturning(
          (_) => json(<Object?>[
            <String, Object?>{'ticker': 'SM', 'companyName': 'SM Investments'},
            'noise',
          ]),
        );

        final catalog = await harness.api.catalog();

        expect(harness.sent.single.url.path, '/api/research/catalog');
        expect(catalog.single.ticker, 'SM');
      },
    );

    test('a non-array catalog is reported as malformed', () async {
      final harness = apiReturning(
        (_) => json(<String, Object?>{'ticker': 'SM'}),
      );

      final error = await failureOf(harness.api.catalog());

      expect(error.kind, DeskApiFailure.malformed);
      expect(error.friendlyTitle, 'Unexpected answer');
    });

    test('a holder query adds average cost and shares', () async {
      final harness = apiReturning(
        (_) => json(<String, Object?>{
          'ticker': 'SM',
          'plan': <String, Object?>{
            'entryPrice': 850.0,
            'stopLoss': 812.5,
            'targetPrice': 925.0,
          },
        }),
      );

      final research = await harness.api.research(
        'sm',
        averageCost: 800,
        shares: 100,
      );

      final uri = harness.sent.single.url;
      expect(uri.path, '/api/research/SM');
      expect(uri.queryParameters['horizon'], 'WEEK');
      expect(uri.queryParameters['averageCost'], '800.0');
      expect(uri.queryParameters['shares'], '100');
      expect(research.plan.entryPrice, 850.0);
    });

    test('a plain lookup sends only the horizon', () async {
      final harness = apiReturning((_) => json(const <String, Object?>{}));

      await harness.api.research('SM', horizon: Horizon.year);

      expect(harness.sent.single.url.queryParameters, <String, String>{
        'horizon': 'YEAR',
      });
    });
  });

  group('operator key', () {
    test('a configured key is sent as X-Operator-Key', () async {
      final harness = apiReturning(
        (_) => http.Response('ok', 200),
        operatorKey: 'secret-key',
      );

      await harness.api.ping();

      expect(harness.sent.single.headers['X-Operator-Key'], 'secret-key');
      expect(harness.sent.single.headers['Accept'], 'application/json');
    });

    test('the personal default sends no key at all', () async {
      final harness = apiReturning((_) => http.Response('ok', 200));

      await harness.api.ping();

      expect(
        harness.sent.single.headers.containsKey('X-Operator-Key'),
        isFalse,
      );
    });
  });

  group('failures become copy the reader can act on', () {
    test(
      'a 403 explains the PersonalLocal posture instead of showing JSON',
      () async {
        final harness = apiReturning(
          (_) => json(<String, Object?>{
            'title': 'Forbidden',
            'detail': 'Deployment mode is PersonalLocal and the caller is not loopback.',
          }, status: 403),
        );

        final error = await failureOf(harness.api.latest(Horizon.week));

        expect(error.status, 403);
        expect(error.friendlyTitle, 'The desk refused this request');
        expect(error.friendlyMessage, contains('PersonalLocal'));
        expect(error.isOffline, isFalse);
      },
    );

    test('a 429 keeps the Retry-After seconds', () async {
      final harness = apiReturning(
        (_) => http.Response(
          jsonEncode(<String, Object?>{'title': 'Too Many Requests'}),
          429,
          headers: <String, String>{'retry-after': '42'},
        ),
      );

      final error = await failureOf(harness.api.latest(Horizon.week));

      expect(error.retryAfterSeconds, 42);
      expect(error.friendlyMessage, contains('42s'));
    });

    test('a 404 with no detail still names the missing session', () async {
      final harness = apiReturning((_) => http.Response('', 404));

      final error = await failureOf(
        harness.api.byDate('1999-01-01', Horizon.week),
      );

      expect(error.friendlyTitle, 'Nothing stored for that request yet');
      expect(error.friendlyMessage, contains('not stored'));
    });

    test('a 502 points at the model rather than the network', () async {
      final harness = apiReturning((_) => http.Response('', 502));

      final error = await failureOf(harness.api.latest(Horizon.week));

      expect(error.friendlyTitle, 'The model could not produce a usable book');
      expect(error.isOffline, isFalse);
    });

    test(
      'a 409 says another desk job is running, not that the app broke',
      () async {
        // No ProblemDetails title, so the app's own sentence is what is shown.
        final harness = apiReturning(
          (_) => json(const <String, Object?>{}, status: 409),
        );

        final error = await failureOf(harness.api.runNow(Horizon.week));

        expect(error.friendlyTitle, 'The desk is already working');
        expect(error.friendlyMessage, contains('Another desk job is running.'));
      },
    );

    test(
      'a refused socket is reported as offline with the running command',
      () async {
        final api = DeskApi(
          config: const ApiConfig(baseUrl: 'http://127.0.0.1:5236'),
          client: MockClient((_) async => throw const SocketLikeException()),
        );

        final error = await failureOf(api.latest(Horizon.week));

        expect(error.isOffline, isTrue);
        expect(error.friendlyTitle, 'The desk could not reach the price feed');
        expect(error.friendlyMessage, contains('dotnet run'));
      },
    );

    test('a malformed body is flagged rather than half-parsed', () async {
      final harness = apiReturning((_) => http.Response('[1, 2, 3]', 200));

      final error = await failureOf(harness.api.latest(Horizon.week));

      expect(error.kind, DeskApiFailure.malformed);
      expect(error.friendlyTitle, 'Unexpected answer');
    });
  });

  group('api config', () {
    test('a blank base URL falls back to loopback and trailing slashes go', () {
      expect(ApiConfig.normaliseBaseUrl('   '), ApiConfig.defaultBaseUrl);
      expect(
        ApiConfig.normaliseBaseUrl('https://desk.example.com///'),
        'https://desk.example.com',
      );
    });

    test('copyWith normalises the origin and trims the key', () {
      final config = const ApiConfig(baseUrl: 'http://127.0.0.1:5236').copyWith(
        baseUrl: ' http://192.168.1.10:5236/ ',
        operatorKey: '  key  ',
      );

      expect(config.baseUrl, 'http://192.168.1.10:5236');
      expect(config.operatorKey, 'key');
      expect(
        config.uri('/health').toString(),
        'http://192.168.1.10:5236/health',
      );
    });
  });
}

/// A stand-in for the transport errors a real socket raises.
class SocketLikeException implements Exception {
  const SocketLikeException();

  @override
  String toString() => 'Connection refused';
}
