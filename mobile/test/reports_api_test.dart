import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:psedesk_app/core/horizons.dart';
import 'package:psedesk_app/data/api_config.dart';
import 'package:psedesk_app/data/desk_api.dart';
import 'package:psedesk_app/data/desk_api_exception.dart';
import 'package:psedesk_app/models/feed_health.dart';

/// The stage-one report surfaces must keep their wire contract: path, query and the typed
/// payload that comes back. A mistyped query here would silently read a different book than
/// the screen claims to be showing.
({DeskApi api, List<http.BaseRequest> sent}) apiReturning(
  http.Response Function(http.Request request) handler,
) {
  final sent = <http.BaseRequest>[];
  final client = MockClient((request) async {
    sent.add(request);
    return handler(request);
  });

  return (
    api: DeskApi(
      config: const ApiConfig(baseUrl: 'http://127.0.0.1:5236'),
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

void main() {
  group('path and query', () {
    test('each horizon-scoped report sends the wire horizon', () async {
      final harness = apiReturning((_) => json(<String, Object?>{}));

      await harness.api.scorecard(Horizon.month);
      await harness.api.funnel(Horizon.day);
      await harness.api.deskMemory(Horizon.year);

      expect(
        harness.sent.map((request) => request.url.toString()).toList(),
        <String>[
          'http://127.0.0.1:5236/api/signals/scorecard?horizon=MONTH',
          'http://127.0.0.1:5236/api/signals/funnel?horizon=DAY',
          'http://127.0.0.1:5236/api/signals/desk-memory?horizon=YEAR',
        ],
      );
    });

    test('the model report card asks for all four books by default', () async {
      final harness = apiReturning((_) => json(<Object?>[]));

      await harness.api.models();
      await harness.api.models(horizon: Horizon.week);

      expect(
        harness.sent.map((request) => request.url.toString()).toList(),
        <String>[
          'http://127.0.0.1:5236/api/signals/model',
          'http://127.0.0.1:5236/api/signals/model?horizon=WEEK',
        ],
      );
    });

    test('a backtest window is only sent when one is chosen', () async {
      final harness = apiReturning((_) => json(<String, Object?>{}));

      await harness.api.backtest(Horizon.week);
      await harness.api.backtest(Horizon.week, lookbackDays: 250);

      final urls = harness.sent
          .map((request) => request.url.toString())
          .toList();
      expect(
        urls.first,
        'http://127.0.0.1:5236/api/signals/backtest?horizon=WEEK',
      );
      expect(
        urls.last,
        'http://127.0.0.1:5236/api/signals/backtest?horizon=WEEK&lookbackDays=250',
      );
    });

    test('the horizon-free reads ask for their own routes', () async {
      final harness = apiReturning((_) => json(<String, Object?>{}));

      await harness.api.accuracy();
      await harness.api.feedHealth();
      await harness.api.portfolio();

      expect(
        harness.sent.map((request) => request.url.toString()).toList(),
        <String>[
          'http://127.0.0.1:5236/api/signals/accuracy',
          'http://127.0.0.1:5236/api/health/feeds',
          'http://127.0.0.1:5236/api/portfolio',
        ],
      );
    });

    test('the macro calendar carries only the bounds it was given', () async {
      final harness = apiReturning((_) => json(<Object?>[]));

      await harness.api.macroCalendar();
      await harness.api.macroCalendar(from: '2026-12-01');

      final urls = harness.sent
          .map((request) => request.url.toString())
          .toList();
      expect(urls.first, 'http://127.0.0.1:5236/api/signals/macro-calendar');
      expect(
        urls.last,
        'http://127.0.0.1:5236/api/signals/macro-calendar?from=2026-12-01',
      );
    });

    test('the screener sends the horizon and, when asked, a session', () async {
      final harness = apiReturning((_) => json(<String, Object?>{}));

      await harness.api.screener(Horizon.month, date: '2026-12-10');

      expect(
        harness.sent.single.url.toString(),
        'http://127.0.0.1:5236/api/research/screener?horizon=MONTH&date=2026-12-10',
      );
    });

    test('ticker history upper-cases the symbol in the path', () async {
      final harness = apiReturning((_) => json(<String, Object?>{}));

      await harness.api.tickerHistory(' jfc ', Horizon.week);

      expect(
        harness.sent.single.url.toString(),
        'http://127.0.0.1:5236/api/signals/ticker/JFC/history?horizon=WEEK',
      );
    });
  });

  group('payloads', () {
    test('a scorecard parses its nested blocks', () async {
      final harness = apiReturning(
        (_) => json(<String, Object?>{
          'horizon': 'WEEK',
          'totalPicks': 12,
          'resolvedCount': 9,
          'winRate': 44.4,
          'actionableRecord': <String, Object?>{'picks': 7, 'winRate': 57.1},
          'reliability': <String, Object?>{'profitBrierScore': 0.231},
          'calibration': <Object?>[
            <String, Object?>{'label': '40–50%', 'sampleCount': 3},
          ],
          'outcomeCauses': <Object?>[
            <String, Object?>{'cause': 'STOPPED', 'totalRealizedNetR': -4.2},
          ],
        }),
      );

      final card = await harness.api.scorecard(Horizon.week);

      expect(card.totalPicks, 12);
      expect(card.resolvedCount, 9);
      expect(card.actionableRecord?.picks, 7);
      expect(card.reliability?.profitBrierScore, 0.231);
      expect(card.calibration.single.label, '40–50%');
      expect(card.outcomeCauses.single.cause, 'STOPPED');
      expect(card.isEmpty, isFalse);
    });

    test('a null block stays absent instead of becoming a zero row', () async {
      final harness = apiReturning(
        (_) => json(<String, Object?>{
          'horizon': 'DAY',
          'totalPicks': 1,
          'rankingQuality': null,
          'actionableRecord': null,
          'reliability': null,
        }),
      );

      final card = await harness.api.scorecard(Horizon.day);

      expect(card.rankingQuality, isNull);
      expect(card.actionableRecord, isNull);
      expect(card.reliability, isNull);
    });

    test('an array endpoint given an object is malformed, not empty', () async {
      final harness = apiReturning((_) => json(<String, Object?>{}));

      await expectLater(
        harness.api.models(),
        throwsA(
          isA<DeskApiException>().having(
            (error) => error.detail,
            'detail',
            contains('Expected a JSON array'),
          ),
        ),
      );
    });

    test('an empty body leaves an object report unreported, not crashing', () async {
      final harness = apiReturning((_) => http.Response('', 200));

      final report = await harness.api.feedHealth();

      expect(report.feeds, isEmpty);
      expect(report.storedFactsAvailable, isFalse);
      expect(report.overallStatus, FeedStatus.unknown);
    });
  });
}
