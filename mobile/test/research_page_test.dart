import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';
import 'package:psedesk_app/data/api_config.dart';
import 'package:psedesk_app/data/desk_api.dart';
import 'package:psedesk_app/ui/desk_theme.dart';
import 'package:psedesk_app/ui/research_page.dart';

http.Response jsonResponse(Object? body, {int status = 200}) {
  return http.Response(
    jsonEncode(body),
    status,
    headers: <String, String>{'content-type': 'application/json'},
  );
}

DeskApi apiWith(MockClient client) => DeskApi(
  config: const ApiConfig(baseUrl: 'http://127.0.0.1:5236'),
  client: client,
);

Widget researchWith(DeskApi api) => MaterialApp(
  theme: buildDeskTheme(Brightness.light),
  home: ResearchPage(api: api),
);

Map<String, Object?> researchPayload() {
  return <String, Object?>{
    'ticker': 'SM',
    'companyName': 'SM Investments',
    'sector': 'Holding Firms',
    'horizon': 'WEEK',
    'asOfDate': '2026-11-24',
    'inCatalog': true,
    'passesLiquidityFloor': true,
    'avgTurnover20dPhp': 125000000,
    'dataSource': 'live',
    'edgeVerdict': 'TRADE',
    'winProbability': 0.68,
    'breakEvenWinRate': 0.45,
    'bearCase': 'A close below 812.50 breaks the pattern.',
    'plan': <String, Object?>{
      'entryPrice': 850.0,
      'stopLoss': 812.5,
      'targetPrice': 925.0,
      'netRiskRewardRatio': 1.95,
    },
    'orderTicket': <String, Object?>{
      'boardLotSize': 10,
      'shares': 110,
      'lots': 11,
      'buyOutlayPhp': 93500.0,
      'netRiskPhp': 4300.0,
      'netRewardPhp': 8300.0,
      'breakEvenStopPrice': 861.0,
      'riskBudgetPhp': 9000.0,
      'liquidityCapped': false,
    },
    'positionAdvice': <String, Object?>{
      'ticker': 'SM',
      'averageCost': 800.0,
      'currentPrice': 850.0,
      'shares': 110,
      'breakEvenPrice': 806.0,
      'suggestedStopPrice': 812.5,
      'suggestedTargetPrice': 925.0,
      'netReturnPct': 5.4,
      'unrealizedR': 1.2,
      'action': 'MOVE_STOP_TO_BREAKEVEN',
      'headline': 'Move the stop to break-even',
      'explanation': 'The position has paid for fees.',
    },
  };
}

MockClient researchClient({required List<Uri> requests, Object? catalog}) {
  return MockClient((request) async {
    requests.add(request.url);
    if (request.url.path == '/api/research/catalog') {
      return jsonResponse(
        catalog ??
            <Object?>[
              <String, Object?>{
                'ticker': 'SM',
                'companyName': 'SM Investments',
                'sector': 'Holding Firms',
              },
            ],
      );
    }
    return jsonResponse(researchPayload());
  });
}

/// A tall viewport so the whole answer builds without scrolling in the test.
void useTallViewport(WidgetTester tester) {
  tester.view.physicalSize = const Size(1200, 3200);
  tester.view.devicePixelRatio = 1.0;
  addTearDown(tester.view.reset);
}

void main() {
  testWidgets('a lookup shows the plan, the ticket and the holder answer', (
    tester,
  ) async {
    useTallViewport(tester);
    final requests = <Uri>[];
    final api = apiWith(researchClient(requests: requests));

    await tester.pumpWidget(researchWith(api));
    await tester.pumpAndSettle();

    // The catalog renders as suggestions before anything is typed.
    expect(find.text('TRACKED NAMES · 1'), findsOneWidget);

    await tester.enterText(find.byType(TextField).first, 'sm');
    await tester.tap(find.byTooltip('Look it up'));
    await tester.pumpAndSettle();

    expect(requests.last.path, '/api/research/SM');
    expect(find.text('SM Investments'), findsOneWidget);
    expect(find.text('Qualifies (Full)'), findsOneWidget);
    expect(find.text('Priced live'), findsOneWidget);
    expect(find.text('Move the stop to break-even'), findsOneWidget);
    expect(find.textContaining('110 shares'), findsOneWidget);
  });

  testWidgets('a holder query carries the average cost and share count', (
    tester,
  ) async {
    useTallViewport(tester);
    final requests = <Uri>[];
    final api = apiWith(
      researchClient(requests: requests, catalog: const <Object?>[]),
    );

    await tester.pumpWidget(researchWith(api));
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField).first, 'SM');
    await tester.enterText(find.byType(TextField).at(1), '800');
    await tester.enterText(find.byType(TextField).at(2), '110');
    await tester.tap(find.byTooltip('Look it up'));
    await tester.pumpAndSettle();

    expect(requests.last.queryParameters['averageCost'], '800.0');
    expect(requests.last.queryParameters['shares'], '110');
    expect(find.text('YOUR POSITION'), findsOneWidget);
    expect(find.text('Move the stop to break-even'), findsWidgets);
  });

  testWidgets('a failed catalog hides suggestions without blocking search', (
    tester,
  ) async {
    useTallViewport(tester);
    final requests = <Uri>[];
    final api = apiWith(
      researchClient(
        requests: requests,
        catalog: const <String, Object?>{'unexpected': true},
      ),
    );

    await tester.pumpWidget(researchWith(api));
    await tester.pumpAndSettle();

    expect(find.text('Name suggestions are unavailable'), findsOneWidget);

    await tester.enterText(find.byType(TextField).first, 'SM');
    await tester.tap(find.byTooltip('Look it up'));
    await tester.pumpAndSettle();

    expect(find.text('SM Investments'), findsOneWidget);
  });

  testWidgets('an unknown name keeps the failure on screen with the ticker', (
    tester,
  ) async {
    useTallViewport(tester);
    final api = apiWith(
      MockClient((request) async {
        if (request.url.path == '/api/research/catalog') {
          return jsonResponse(const <Object?>[]);
        }
        return jsonResponse(<String, Object?>{
          'title': 'Not Found',
          'detail': 'No stored series for XYZ.',
        }, status: 404);
      }),
    );

    await tester.pumpWidget(researchWith(api));
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField).first, 'XYZ');
    await tester.tap(find.byTooltip('Look it up'));
    await tester.pumpAndSettle();

    expect(find.text('Nothing stored for that request yet'), findsOneWidget);
    expect(find.textContaining('No stored series for XYZ.'), findsOneWidget);
  });
}
