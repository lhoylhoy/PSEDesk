import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';
import 'package:psedesk_app/data/api_config.dart';
import 'package:psedesk_app/data/desk_api.dart';
import 'package:psedesk_app/ui/desk_theme.dart';
import 'package:psedesk_app/ui/reports/book_page.dart';
import 'package:psedesk_app/ui/reports/ledger_reports.dart';
import 'package:psedesk_app/ui/reports/market_reports.dart';
import 'package:psedesk_app/ui/reports/readiness_reports.dart';

/// The report screens rendered against payloads captured from the running desk
/// (`test/fixtures/*.json`, pulled from `127.0.0.1:5236` on 2026-12-11).
///
/// This is the closest an offline test gets to a live click-through: the real field names, the real
/// nested shapes and the real empty blocks, rendered at a phone width so a `RenderFlex` overflow
/// fails the suite instead of the reader's first scroll.
String fixture(String name) => File('test/fixtures/$name').readAsStringSync();

DeskApi apiFromFixture(String name) => DeskApi(
  config: const ApiConfig(baseUrl: 'http://127.0.0.1:5236'),
  client: MockClient(
    (_) async => http.Response(
      fixture(name),
      200,
      headers: <String, String>{'content-type': 'application/json'},
    ),
  ),
);

Future<void> pumpReport(WidgetTester tester, Widget page) async {
  tester.view.physicalSize = const Size(1170, 2532); // 390 × 844 at DPR 3
  tester.view.devicePixelRatio = 3;
  addTearDown(tester.view.reset);

  await tester.pumpWidget(
    MaterialApp(theme: buildDeskTheme(Brightness.light), home: page),
  );
  await tester.pumpAndSettle();
}

void main() {
  /// ListViews build lazily, so a section further down the report only exists once it is scrolled to.
  Future<void> reveal(WidgetTester tester, String text) async {
    await tester.scrollUntilVisible(
      find.text(text),
      260,
      scrollable: find.byType(Scrollable).first,
    );
    await tester.pumpAndSettle();
  }

  testWidgets('the scorecard renders the stored WEEK ledger', (tester) async {
    await pumpReport(tester, ScorecardPage(api: apiFromFixture('scorecard_week.json')));

    expect(find.text('Every published pick'), findsOneWidget);
    expect(find.text('67'), findsOneWidget);

    await reveal(tester, 'What actually ended these picks');
    expect(find.text('What actually ended these picks'), findsOneWidget);

    await reveal(tester, 'Recently graded');
    expect(find.text('Recently graded'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('the funnel renders its three cohorts', (tester) async {
    await pumpReport(tester, FunnelPage(api: apiFromFixture('funnel_week.json')));

    expect(find.text('The three cohorts'), findsOneWidget);
    expect(find.text('Bought (picked)'), findsOneWidget);
    expect(find.text('Refused by the screen'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('accuracy prints the failed gates and the unmeasured tape', (
    tester,
  ) async {
    await pumpReport(tester, AccuracyPage(api: apiFromFixture('accuracy.json')));

    expect(find.text('Overall verdict'), findsOneWidget);
    expect(find.text('FAILING'), findsOneWidget);
    expect(find.text('HOLDOUT_EDGE'), findsOneWidget);
    expect(find.text('UNMEASURABLE'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('the model cards say the prior is pricing the books', (
    tester,
  ) async {
    await pumpReport(tester, ModelPage(api: apiFromFixture('model.json')));

    expect(find.text('Model report cards'), findsOneWidget);

    await reveal(tester, 'WEEK book');
    expect(find.text('WEEK book'), findsOneWidget);
    expect(find.textContaining('deterministic prior prices this book'), findsWidgets);
    expect(tester.takeException(), isNull);
  });

  testWidgets('feed health lists every upstream', (tester) async {
    await pumpReport(tester, FeedHealthPage(api: apiFromFixture('feeds.json')));

    expect(find.text('One line per upstream'), findsOneWidget);
    expect(find.text('What is switched on'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('an untouched book says the blotter is empty', (tester) async {
    await pumpReport(tester, BookPage(api: apiFromFixture('portfolio.json')));

    expect(find.text('The blotter is empty'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('the macro calendar splits coming-up from due', (tester) async {
    await pumpReport(tester, MacroCalendarPage(api: apiFromFixture('macro.json')));

    expect(find.text('Coming up'), findsOneWidget);

    await reveal(tester, 'Due or already past');
    expect(find.text('Due or already past'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('desk memory prints sectors and factors', (tester) async {
    await pumpReport(
      tester,
      DeskMemoryPage(api: apiFromFixture('desk_memory_week.json')),
    );

    expect(find.text('Its own graded record'), findsOneWidget);
    expect(find.text('13'), findsWidgets);

    await reveal(tester, 'Factors the fit leans on');
    expect(find.text('Factors the fit leans on'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('the screener renders real rows and their sector medians', (
    tester,
  ) async {
    await pumpReport(tester, ScreenerPage(api: apiFromFixture('screener_month.json')));

    expect(find.text('Sector medians'), findsOneWidget);

    await reveal(tester, 'PNB');
    expect(find.text('PNB'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('ticker history renders a stored plan', (tester) async {
    await pumpReport(
      tester,
      TickerHistoryPage(api: apiFromFixture('ticker_history_sm.json'), initialTicker: 'SM'),
    );

    expect(find.text('SM Investments Corporation'), findsOneWidget);
    expect(find.text('rank 6'), findsOneWidget);
    expect(find.text('NEW'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });
}
