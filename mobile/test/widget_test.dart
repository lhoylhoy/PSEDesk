import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';
import 'package:psedesk_app/app.dart';
import 'package:psedesk_app/data/api_config.dart';
import 'package:psedesk_app/data/desk_api.dart';
import 'package:psedesk_app/ui/desk_home_page.dart';
import 'package:psedesk_app/ui/desk_theme.dart';

/// The smallest payload that exercises every card the home page owns: the tape,
/// the direction call, one ranked name, one exit and the desk's own record.
Map<String, Object?> storedBookPayload({
  String ticker = 'SM',
  String horizon = 'WEEK',
}) {
  return <String, Object?>{
    'regime': <String, Object?>{
      'tradeDate': '2026-11-24',
      'pseiClose': 6420.5,
      'sma50Status': 'ABOVE',
      'sma200Status': 'ABOVE',
      'regime': 'BULLISH',
      'directionForecast': <String, Object?>{
        'call': 'RIDE_THE_WAVE',
        'direction': 'UPTREND',
        'bullishScore': 74,
        'confidence': 'HIGH',
        'headline': 'The index is above both averages.',
        'actionSummary': 'Buy strength.',
        'reasons': <Object?>[
          'Breadth improved',
          'Foreign flow turned positive',
        ],
        'leadingSectors': <Object?>['Banks'],
        'laggingSectors': <Object?>['Mining'],
      },
    },
    'run': <String, Object?>{
      'runDate': '2026-11-24',
      'horizon': horizon,
      'recommendedCashPct': 35,
      'tradeCount': 1,
      'smallSizeCount': 0,
      'watchOnlyCount': 0,
      'items': <Object?>[
        <String, Object?>{
          'ticker': ticker,
          'companyName': 'SM Investments',
          'rank': 1,
          'sector': 'Holding Firms',
          'edgeVerdict': 'TRADE',
          'entryPrice': 850.0,
          'stopLoss': 812.5,
          'targetPrice': 925.0,
          'winProbability': 0.68,
          'netRiskRewardRatio': 1.95,
          'thesis': 'Steady uptrend with a tight pause.',
          'bearCase': 'A close below 812.50 breaks the pattern.',
        },
      ],
      'drops': <Object?>[
        <String, Object?>{
          'ticker': 'BDO',
          'companyName': 'BDO Unibank',
          'dropCategory': 'TARGET_HIT',
          'reason': 'The target filled on the previous session.',
        },
      ],
    },
    'dates': <Object?>[
      <String, Object?>{
        'date': '2026-11-24',
        'hasMarketSnapshot': true,
        'hasSignalRun': true,
      },
    ],
    'droppedFromYesterday': <Object?>[],
    'trustPulse': <String, Object?>{
      'horizon': horizon,
      'totalPicks': 40,
      'resolvedCount': 26,
      'openCount': 14,
      'winRate': 0.58,
      'expectancyR': 0.31,
      'profitFactor': 1.7,
      'isCalibrated': true,
    },
  };
}

http.Response okPayload({String ticker = 'SM', String horizon = 'WEEK'}) {
  return http.Response(
    jsonEncode(storedBookPayload(ticker: ticker, horizon: horizon)),
    200,
    headers: <String, String>{'content-type': 'application/json'},
  );
}

DeskApi apiWith(MockClient client) {
  return DeskApi(
    config: const ApiConfig(baseUrl: 'http://127.0.0.1:5236'),
    client: client,
  );
}

Widget homeWith(DeskApi api) {
  return MaterialApp(
    theme: buildDeskTheme(Brightness.light),
    home: DeskHomePage(api: api),
  );
}

/// A phone-sized viewport tall enough that the whole book builds without scrolling.
void useTallViewport(WidgetTester tester) {
  tester.view.physicalSize = const Size(1200, 3000);
  tester.view.devicePixelRatio = 1.0;
  addTearDown(tester.view.reset);
}

void main() {
  testWidgets('the desk stays behind the gate until the terms are accepted', (
    tester,
  ) async {
    await tester.pumpWidget(
      DeskApp(homeBuilder: (_) => const Scaffold(body: Text('DESK BODY'))),
    );

    expect(find.text('DESK BODY'), findsNothing);
    expect(find.text('Before you use the desk'), findsOneWidget);

    final open = find.widgetWithText(FilledButton, 'Open the desk');
    expect(tester.widget<FilledButton>(open).onPressed, isNull);

    await tester.tap(open);
    await tester.pump();
    expect(find.text('DESK BODY'), findsNothing);

    await tester.tap(find.byType(Checkbox));
    await tester.pump();
    expect(tester.widget<FilledButton>(open).onPressed, isNotNull);

    await tester.tap(open);
    await tester.pumpAndSettle();

    expect(find.text('DESK BODY'), findsOneWidget);
    expect(find.text('Before you use the desk'), findsNothing);
  });

  testWidgets('a stored book renders the call, the name and the desk record', (
    tester,
  ) async {
    useTallViewport(tester);
    final api = apiWith(MockClient((_) async => okPayload()));

    await tester.pumpWidget(homeWith(api));
    await tester.pumpAndSettle();

    // The tape and the call come first, because they are the first thing read.
    expect(find.text('GREEN LIGHT'), findsOneWidget);
    expect(find.text('SM Investments'), findsOneWidget);
    expect(find.text('BDO Unibank'), findsOneWidget);
    expect(find.text('The desk’s own record'), findsOneWidget);
    expect(
      find.textContaining('only a scan you start writes to the desk'),
      findsOneWidget,
    );
  });

  testWidgets('Scan asks first, posts once, then shows the fresh book', (
    tester,
  ) async {
    useTallViewport(tester);
    final methods = <String>[];

    final api = apiWith(
      MockClient((request) async {
        methods.add(request.method);
        if (request.url.path == '/api/signals/run-now') {
          return http.Response(
            jsonEncode(<String, Object?>{
              'runDate': '2026-12-10',
              'horizon': 'WEEK',
              'recommendedCashPct': 40,
              'tradeCount': 1,
              'smallSizeCount': 0,
              'watchOnlyCount': 0,
              'items': <Object?>[
                <String, Object?>{'ticker': 'SM', 'edgeVerdict': 'TRADE'},
              ],
              'reused': false,
            }),
            200,
            headers: <String, String>{'content-type': 'application/json'},
          );
        }

        return okPayload();
      }),
    );

    await tester.pumpWidget(homeWith(api));
    await tester.pumpAndSettle();
    expect(methods, <String>['GET']);

    // Nothing is sent until the reader agrees to the paid call.
    await tester.tap(find.text('Scan'));
    await tester.pumpAndSettle();
    expect(find.text('Scan the market now?'), findsOneWidget);
    expect(methods, <String>['GET']);

    await tester.tap(find.text('Scan now'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 100));
    await tester.pumpAndSettle();

    expect(methods, <String>['GET', 'POST', 'GET']);
    expect(
      find.textContaining('cleared the fee-adjusted test'),
      findsOneWidget,
    );
  });

  testWidgets('"Why this call" expands into the reasons behind it', (
    tester,
  ) async {
    useTallViewport(tester);
    final api = apiWith(MockClient((_) async => okPayload()));

    await tester.pumpWidget(homeWith(api));
    await tester.pumpAndSettle();

    expect(find.text('THE REASONS'), findsNothing);

    await tester.tap(find.text('Why this call'));
    await tester.pumpAndSettle();

    expect(find.text('THE REASONS'), findsOneWidget);
    expect(find.textContaining('Breadth improved'), findsOneWidget);
    expect(find.text('Hide why'), findsOneWidget);
  });

  testWidgets('tapping a card opens the detail sheet, not a new order', (
    tester,
  ) async {
    useTallViewport(tester);
    final api = apiWith(MockClient((_) async => okPayload()));

    await tester.pumpWidget(homeWith(api));
    await tester.pumpAndSettle();

    await tester.tap(find.text('SM Investments'));
    await tester.pumpAndSettle();

    // The ticker line identifies the sheet; the app never offers to place anything.
    expect(find.textContaining('rank 1'), findsWidgets);
    expect(find.textContaining('never places'), findsNothing);
  });

  testWidgets('the horizon tabs read only the book that was tapped', (
    tester,
  ) async {
    useTallViewport(tester);
    final requested = <Uri>[];
    final api = apiWith(
      MockClient((request) async {
        requested.add(request.url);
        return okPayload(
          horizon: request.url.queryParameters['horizon'] ?? 'WEEK',
        );
      }),
    );

    await tester.pumpWidget(homeWith(api));
    await tester.pumpAndSettle();
    expect(requested.single.queryParameters['horizon'], 'WEEK');

    await tester.tap(find.text('Quick (Today)'));
    await tester.pumpAndSettle();

    expect(requested.length, 2);
    expect(requested.last.queryParameters['horizon'], 'DAY');
  });

  testWidgets(
    'an offline desk keeps the failure on screen and recovers on retry',
    (tester) async {
      useTallViewport(tester);
      var attempt = 0;
      final api = apiWith(
        MockClient((_) async {
          attempt++;
          if (attempt == 1) {
            throw const _Refused();
          }
          return okPayload();
        }),
      );

      await tester.pumpWidget(homeWith(api));
      await tester.pumpAndSettle();

      expect(
        find.text('The desk could not reach the price feed'),
        findsOneWidget,
      );
      expect(find.textContaining('dotnet run'), findsOneWidget);
      expect(find.text('SM Investments'), findsNothing);

      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();

      expect(
        find.text('The desk could not reach the price feed'),
        findsNothing,
      );
      expect(find.text('SM Investments'), findsOneWidget);
    },
  );

  testWidgets(
    'a priced tape without a book explains the empty state honestly',
    (tester) async {
      useTallViewport(tester);
      final api = apiWith(
        MockClient(
          (_) async => http.Response(
            jsonEncode(<String, Object?>{
              'regime': <String, Object?>{
                'tradeDate': '2026-11-24',
                'regime': 'NEUTRAL',
              },
            }),
            200,
          ),
        ),
      );

      await tester.pumpWidget(homeWith(api));
      await tester.pumpAndSettle();

      expect(
        find.text('The tape is here, but this book has not been priced'),
        findsOneWidget,
      );
      expect(find.textContaining('The app never triggers a run'), findsNothing);
    },
  );
}

class _Refused implements Exception {
  const _Refused();

  @override
  String toString() => 'Connection refused';
}
