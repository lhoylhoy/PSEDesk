import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';
import 'package:psedesk_app/data/api_config.dart';
import 'package:psedesk_app/data/desk_api.dart';
import 'package:psedesk_app/ui/desk_theme.dart';
import 'package:psedesk_app/ui/reports/ledger_reports.dart';
import 'package:psedesk_app/ui/reports/market_reports.dart';
import 'package:psedesk_app/ui/reports/readiness_reports.dart';
import 'package:psedesk_app/ui/reports/report_index_page.dart';

/// Every report page is a read surface over one payload, so these tests drive the real widget
/// against a mocked socket: no network, no paid call, and the figures on screen are exactly the
/// ones the server sent.
http.Response json(Object? body) {
  return http.Response(
    jsonEncode(body),
    200,
    headers: <String, String>{'content-type': 'application/json'},
  );
}

DeskApi apiFor(Object? Function(Uri uri) body) {
  return DeskApi(
    config: const ApiConfig(baseUrl: 'http://127.0.0.1:5236'),
    client: MockClient((request) async => json(body(request.url))),
  );
}

Widget host(Widget child) => MaterialApp(
  theme: buildDeskTheme(Brightness.light),
  home: child,
);

void main() {
  testWidgets('the index names every report and opens one', (
    tester,
  ) async {
    final api = apiFor(
      (_) => <String, Object?>{
        'asOfDate': '2026-12-10',
        'overallVerdict': 'UNPROVEN',
      },
    );

    await tester.pumpWidget(host(ReportIndexPage(api: api)));
    await tester.pumpAndSettle();

    expect(find.text('IS IT PROVEN?'), findsOneWidget);
    expect(find.text('Accuracy & readiness'), findsOneWidget);
    expect(find.text('Scorecard'), findsOneWidget);

    await tester.scrollUntilVisible(find.text('Feed health'), 150);
    expect(find.text('Feed health'), findsOneWidget);

    await tester.scrollUntilVisible(find.text('IS IT PROVEN?'), -150);
    await tester.tap(find.text('Accuracy & readiness'));
    await tester.pumpAndSettle();

    expect(find.text('Overall verdict'), findsOneWidget);
    expect(find.text('UNPROVEN'), findsWidgets);
  });

  testWidgets('an ungraded book says so instead of printing zeros', (
    tester,
  ) async {
    final api = apiFor((_) => <String, Object?>{'horizon': 'WEEK'});

    await tester.pumpWidget(host(ScorecardPage(api: api)));
    await tester.pumpAndSettle();

    expect(find.text('Nothing graded for this book yet'), findsOneWidget);
    expect(find.text('Every published pick'), findsNothing);
  });

  testWidgets('the screener filters the published table in place', (
    tester,
  ) async {
    final api = apiFor(
      (_) => <String, Object?>{
        'asOfDate': '2026-12-10',
        'horizon': 'MONTH',
        'rows': <Object?>[
          <String, Object?>{
            'ticker': 'JFC',
            'companyName': 'Jollibee Foods',
            'sector': 'Consumer',
            'closePrice': 232.4,
            'relativeValuationTag': 'DISCOUNT',
          },
          <String, Object?>{
            'ticker': 'SM',
            'companyName': 'SM Investments',
            'sector': 'Holding Firms',
            'closePrice': 850.0,
            'relativeValuationTag': 'INLINE',
          },
        ],
      },
    );

    await tester.pumpWidget(host(ScreenerPage(api: api)));
    await tester.pumpAndSettle();

    expect(find.text('JFC'), findsOneWidget);
    expect(find.text('SM'), findsOneWidget);

    await tester.enterText(find.byType(TextField).first, 'jollibee');
    await tester.pumpAndSettle();

    expect(find.text('JFC'), findsOneWidget);
    expect(find.text('SM'), findsNothing);
  });

  testWidgets('ticker history waits for a name, then reads it', (
    tester,
  ) async {
    final api = apiFor(
      (_) => <String, Object?>{
        'ticker': 'JFC',
        'companyName': 'Jollibee Foods',
        'points': <Object?>[
          <String, Object?>{
            'runDate': '2026-12-10',
            'rank': 3,
            'driftStatus': 'UPGRADED',
            'entryPrice': 232.4,
            'stopLoss': 220.0,
            'targetPrice': 258.0,
          },
        ],
      },
    );

    await tester.pumpWidget(host(TickerHistoryPage(api: api)));
    await tester.pumpAndSettle();

    expect(find.text('Pick a ticker'), findsOneWidget);

    await tester.enterText(find.byType(TextField).first, 'jfc');
    await tester.tap(find.text('Read'));
    await tester.pumpAndSettle();

    expect(find.text('rank 3'), findsOneWidget);
    expect(find.text('UPGRADED'), findsOneWidget);
    expect(find.text('Jollibee Foods'), findsOneWidget);
  });

  testWidgets('an unmeasurable market call prints a dash, not 0%', (
    tester,
  ) async {
    final api = apiFor(
      (_) => <String, Object?>{
        'asOfDate': '2026-12-10',
        'overallVerdict': 'UNPROVEN',
        'overallGates': <Object?>[
          <String, Object?>{
            'gate': 'SAMPLE_SIZE',
            'status': 'FAIL',
            'detail': '31 independent ticker-sessions; the gate needs 100.',
          },
        ],
        'marketDirection': <String, Object?>{
          'measurementStatus': 'UNMEASURABLE',
          'measurementNote': 'No stored session carries a benchmark return yet.',
        },
      },
    );

    await tester.pumpWidget(host(AccuracyPage(api: api)));
    await tester.pumpAndSettle();

    expect(find.text('The market call'), findsOneWidget);
    expect(find.text('UNMEASURABLE'), findsOneWidget);
    expect(find.text('ACCURACY'), findsOneWidget);
    expect(find.text('0.00%'), findsNothing);
    expect(find.text('SAMPLE_SIZE'), findsOneWidget);
  });
}
