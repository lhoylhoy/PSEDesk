import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:psedesk_app/core/horizons.dart';
import 'package:psedesk_app/data/api_config.dart';
import 'package:psedesk_app/data/desk_api.dart';
import 'package:psedesk_app/models/latest_signals.dart';
import 'package:psedesk_app/state/desk_controller.dart';

/// A scripted API: each call takes the next response from [responses], and the
/// requested URLs are recorded so caching is proved rather than assumed.
class ScriptedDesk {
  ScriptedDesk(this.responses);

  final List<http.Response Function()> responses;
  final List<Uri> requested = <Uri>[];
  final List<http.Request> sent = <http.Request>[];

  DeskApi get api => DeskApi(
    config: const ApiConfig(baseUrl: 'http://127.0.0.1:5236'),
    client: MockClient((request) async {
      requested.add(request.url);
      sent.add(request);
      final index = requested.length - 1;
      if (index >= responses.length) {
        return http.Response('{}', 200);
      }
      return responses[index]();
    }),
  );
}

http.Response bookWith(String ticker, {String horizon = 'WEEK'}) {
  return http.Response(
    jsonEncode(<String, Object?>{
      'run': <String, Object?>{
        'runDate': '2026-11-24',
        'horizon': horizon,
        'items': <Object?>[
          <String, Object?>{'ticker': ticker, 'edgeVerdict': 'TRADE'},
        ],
        'tradeCount': 1,
      },
    }),
    200,
  );
}

http.Response scannedRun({String ticker = 'SM', String horizon = 'WEEK'}) {
  return http.Response(
    jsonEncode(<String, Object?>{
      'runDate': '2026-12-10',
      'horizon': horizon,
      'recommendedCashPct': 40,
      'tradeCount': 1,
      'smallSizeCount': 0,
      'watchOnlyCount': 0,
      'items': <Object?>[
        <String, Object?>{'ticker': ticker, 'edgeVerdict': 'TRADE'},
      ],
      'reused': false,
    }),
    200,
    headers: <String, String>{'content-type': 'application/json'},
  );
}

http.Response offline() => throw const _Refused();

class _Refused implements Exception {
  const _Refused();

  @override
  String toString() => 'Connection refused';
}

String? tickerOf(DeskController controller) {
  final book = controller.book;
  if (book is! LoadedBook<LatestSignalsResponse>) {
    return null;
  }

  final run = book.value.run;
  return run == null || run.items.isEmpty ? null : run.items.first.ticker;
}

void main() {
  test('a first load lands in LoadedBook and clears busy', () async {
    final scripted = ScriptedDesk(<http.Response Function()>[
      () => bookWith('SM'),
    ]);
    final controller = DeskController(scripted.api);
    addTearDown(controller.dispose);

    expect(controller.book, isA<LoadingBook<LatestSignalsResponse>>());

    await controller.load();

    expect(controller.book, isA<LoadedBook<LatestSignalsResponse>>());
    expect(tickerOf(controller), 'SM');
    expect(controller.busy, isFalse);
    expect(controller.refreshFailure, isNull);
    expect(controller.baseUrl, 'http://127.0.0.1:5236');
  });

  test('a new horizon loads once and is then served from memory', () async {
    final scripted = ScriptedDesk(<http.Response Function()>[
      () => bookWith('SM'),
      () => bookWith('BDO', horizon: 'MONTH'),
    ]);
    final controller = DeskController(scripted.api);
    addTearDown(controller.dispose);

    await controller.load();
    controller.selectHorizon(Horizon.month);
    await pumpEventQueue();
    expect(tickerOf(controller), 'BDO');
    expect(controller.horizon, Horizon.month);

    controller.selectHorizon(Horizon.week);
    controller.selectHorizon(Horizon.month);
    await pumpEventQueue();

    expect(tickerOf(controller), 'BDO');
    expect(scripted.requested.length, 2);
    expect(scripted.requested.last.queryParameters['horizon'], 'MONTH');
  });

  test(
    'a failed refresh keeps the last good book and reports the failure',
    () async {
      final scripted = ScriptedDesk(<http.Response Function()>[
        () => bookWith('SM'),
        offline,
      ]);
      final controller = DeskController(scripted.api);
      addTearDown(controller.dispose);

      await controller.load();
      await controller.load(force: true);

      expect(controller.book, isA<LoadedBook<LatestSignalsResponse>>());
      expect(tickerOf(controller), 'SM');
      expect(controller.refreshFailure?.isOffline, isTrue);
      expect(controller.busy, isFalse);
    },
  );

  test('a failed first load becomes FailedBook with the typed error', () async {
    final scripted = ScriptedDesk(<http.Response Function()>[offline]);
    final controller = DeskController(scripted.api);
    addTearDown(controller.dispose);

    await controller.load();

    final book = controller.book;
    expect(book, isA<FailedBook<LatestSignalsResponse>>());
    expect((book as FailedBook<LatestSignalsResponse>).error.isOffline, isTrue);
    expect(controller.refreshFailure, isNull);
  });

  test('a retry after a failure clears it and loads the book', () async {
    final scripted = ScriptedDesk(<http.Response Function()>[
      offline,
      () => bookWith('SM'),
    ]);
    final controller = DeskController(scripted.api);
    addTearDown(controller.dispose);

    await controller.load();
    expect(controller.book, isA<FailedBook<LatestSignalsResponse>>());

    await controller.load();

    expect(controller.book, isA<LoadedBook<LatestSignalsResponse>>());
    expect(tickerOf(controller), 'SM');
  });

  test(
    'choosing a session reads by date, and clearing it returns to latest',
    () async {
      final scripted = ScriptedDesk(<http.Response Function()>[
        () => bookWith('SM'),
        () => bookWith('SM'),
        () => bookWith('SM'),
      ]);
      final controller = DeskController(scripted.api);
      addTearDown(controller.dispose);

      await controller.load();
      await controller.selectDate('2026-11-20');

      expect(controller.selectedDate, '2026-11-20');
      expect(scripted.requested.last.path, '/api/signals/by-date');
      expect(scripted.requested.last.queryParameters['date'], '2026-11-20');

      await controller.selectDate(null);

      expect(controller.selectedDate, isNull);
      expect(scripted.requested.last.path, '/api/signals/latest');
    },
  );

  test('a scan posts one forced run, then reads the book it stored', () async {
    final scripted = ScriptedDesk(<http.Response Function()>[
      () => bookWith('SM'),
      () => bookWith('SM'),
      () => scannedRun(),
      () => bookWith('BDO'),
    ]);
    final controller = DeskController(scripted.api);
    addTearDown(controller.dispose);

    await controller.load();
    await controller.selectDate('2026-12-07');
    expect(controller.selectedDate, '2026-12-07');

    final run = await controller.scan();

    final post = scripted.sent[2];
    expect(post.method, 'POST');
    expect(post.url.path, '/api/signals/run-now');
    expect(post.url.queryParameters, <String, String>{
      'horizon': 'WEEK',
      'force': 'true',
    });

    // The scan itself is never parsed into a screen: the envelope is re-read so the
    // call, the exits and the record are the same fields the terminal prints.
    expect(scripted.sent.last.method, 'GET');
    expect(scripted.requested.last.path, '/api/signals/latest');
    expect(run?.runDate, '2026-12-10');
    expect(run?.buyableCount, 1);
    expect(controller.selectedDate, isNull);
    expect(tickerOf(controller), 'BDO');
    expect(controller.scanning, isFalse);
    expect(controller.scanFailure, isNull);
  });

  test(
    'a failed scan keeps the last book and reports the desk’s reason',
    () async {
      final scripted = ScriptedDesk(<http.Response Function()>[
        () => bookWith('SM'),
        () => http.Response(
          jsonEncode(<String, Object?>{
            'title': 'Desk busy',
            'detail': 'Another desk job is running.',
          }),
          409,
          headers: <String, String>{'content-type': 'application/json'},
        ),
      ]);
      final controller = DeskController(scripted.api);
      addTearDown(controller.dispose);

      await controller.load();
      final run = await controller.scan();

      expect(run, isNull);
      expect(controller.scanning, isFalse);
      expect(controller.scanFailure?.status, 409);
      expect(controller.book, isA<LoadedBook<LatestSignalsResponse>>());
      expect(tickerOf(controller), 'SM');

      controller.clearScanFailure();
      expect(controller.scanFailure, isNull);
    },
  );

  test('replacing the API forgets books loaded from the old origin', () async {
    final scripted = ScriptedDesk(<http.Response Function()>[
      () => bookWith('SM'),
    ]);

    final controller = DeskController(scripted.api);
    addTearDown(controller.dispose);

    await controller.load();
    expect(tickerOf(controller), 'SM');

    controller.replaceApi(
      DeskApi(
        config: const ApiConfig(baseUrl: 'https://desk.example.com'),
        client: MockClient((_) async => bookWith('BDO')),
      ),
    );

    expect(controller.book, isA<LoadingBook<LatestSignalsResponse>>());
    await pumpEventQueue();

    expect(tickerOf(controller), 'BDO');
    expect(controller.baseUrl, 'https://desk.example.com');
  });

  test('a load already in flight is not started twice', () async {
    final scripted = ScriptedDesk(<http.Response Function()>[
      () => bookWith('SM'),
      () => bookWith('SM'),
    ]);
    final controller = DeskController(scripted.api);
    addTearDown(controller.dispose);

    final first = controller.load();
    final second = controller.load();
    await Future.wait(<Future<void>>[first, second]);

    expect(scripted.requested.length, 1);
  });
}
