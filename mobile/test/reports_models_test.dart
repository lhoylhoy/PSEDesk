import 'package:flutter_test/flutter_test.dart';
import 'package:psedesk_app/models/accuracy.dart';
import 'package:psedesk_app/models/backtest.dart';
import 'package:psedesk_app/models/desk_memory.dart';
import 'package:psedesk_app/models/feed_health.dart';
import 'package:psedesk_app/models/funnel.dart';
import 'package:psedesk_app/models/macro_event.dart';
import 'package:psedesk_app/models/model_report.dart';
import 'package:psedesk_app/models/portfolio_summary.dart';
import 'package:psedesk_app/models/scorecard.dart';
import 'package:psedesk_app/models/screener.dart';
import 'package:psedesk_app/models/ticker_history.dart';

/// The reports must never turn "unreported" into a zero. These tests pin that rule on the
/// fields the desk actually leaves empty.
void main() {
  group('scorecard', () {
    test('an absent figure stays null, not zero', () {
      final card = SignalScorecard.fromJson(<String, Object?>{
        'horizon': 'WEEK',
        'totalPicks': 4,
      });

      expect(card.winRate, isNull);
      expect(card.brierScore, isNull);
      expect(card.calibration, isEmpty);
      expect(card.isEmpty, isFalse);
    });

    test('a book with no picks reports itself empty', () {
      final card = SignalScorecard.fromJson(<String, Object?>{'horizon': 'DAY'});

      expect(card.isEmpty, isTrue);
      expect(card.totalPicks, 0);
    });

    test('a graded pick keeps its realized R and cause', () {
      final card = SignalScorecard.fromJson(<String, Object?>{
        'horizon': 'WEEK',
        'totalPicks': 1,
        'recentResolved': <Object?>[
          <String, Object?>{
            'ticker': 'SM',
            'runDate': '2026-11-24',
            'outcomeStatus': 'STOPPED',
            'realizedNetR': -1.02,
            'barsHeld': 3,
            'outcomeCause': 'GAP_THROUGH_STOP',
          },
        ],
      });

      final pick = card.recentResolved.single;
      expect(pick.realizedNetR, -1.02);
      expect(pick.barsHeld, 3);
      expect(pick.outcomeCause, 'GAP_THROUGH_STOP');
    });
  });

  group('funnel', () {
    test('missing cohorts default to zeros and the audit reads empty', () {
      final audit = SignalFunnelAudit.fromJson(<String, Object?>{'horizon': 'WEEK'});

      expect(audit.isEmpty, isTrue);
      expect(audit.pickedCohort.evaluatedCount, 0);
      expect(audit.pickedCohort.winRate, isNull);
    });

    test('highlights keep the reason the name was refused', () {
      final audit = SignalFunnelAudit.fromJson(<String, Object?>{
        'horizon': 'WEEK',
        'totalEvaluated': 283,
        'biggestAvoidedLosses': <Object?>[
          <String, Object?>{
            'ticker': 'AAA',
            'runDate': '2026-12-10',
            'disposition': 'EXCLUDED',
            'reason': 'Turnover below the PHP 5,000,000 floor',
            'realizedNetR': -1.4,
          },
        ],
      });

      expect(audit.isEmpty, isFalse);
      expect(
        audit.biggestAvoidedLosses.single.reason,
        'Turnover below the PHP 5,000,000 floor',
      );
    });
  });

  group('accuracy', () {
    test('an unmeasurable tape is not a zero score', () {
      final report = AccuracyReport.fromJson(<String, Object?>{
        'asOfDate': '2026-12-10',
        'overallVerdict': 'UNPROVEN',
        'marketDirection': <String, Object?>{
          'measurementStatus': 'UNMEASURABLE',
          'measurementNote': 'No stored session carries a benchmark return yet.',
        },
      });

      expect(report.marketDirection.isMeasured, isFalse);
      expect(report.marketDirection.accuracyPct, isNull);
      expect(report.overallVerdict, 'UNPROVEN');
    });

    test('a gate keeps its status and its detail', () {
      final report = AccuracyReport.fromJson(<String, Object?>{
        'overallGates': <Object?>[
          <String, Object?>{
            'gate': 'SAMPLE_SIZE',
            'status': 'FAIL',
            'detail': '31 independent ticker-sessions; the gate needs 100.',
          },
        ],
      });

      expect(report.failedGateCount, 1);
      expect(report.overallGates.single.detail, contains('100'));
    });
  });

  group('model and backtest', () {
    test('a rejected fit still reports that the prior prices', () {
      final model = TrainedModelSummary.fromJson(<String, Object?>{
        'horizon': 'WEEK',
        'status': 'PRIOR_FALLBACK',
        'isActive': false,
      });

      expect(model.priorPrices, isTrue);
      expect(model.weights, isEmpty);
    });

    test('a replay without the alpha block reads nulls, not zeros', () {
      final result = BacktestResult.fromJson(<String, Object?>{
        'horizon': 'WEEK',
        'sessionsEvaluated': 120,
        'netReturnPct': 4.2,
      });

      expect(result.isEmpty, isFalse);
      expect(result.benchmarkReturnPct, isNull);
      expect(result.annualizedSharpeRatio, isNull);
      expect(result.totalSlippagePhp, isNull);
    });
  });

  group('the book', () {
    test('a flat book with no trades is untouched, not a failure', () {
      final book = PortfolioSummary.fromJson(<String, Object?>{
        'account': <String, Object?>{'startingCapitalPhp': 200000},
      });

      expect(book.isUntouched, isTrue);
      expect(book.openPositions, 0);
      expect(book.realizedNetPnlPhp, isNull);
    });

    test('a sector at or over its cap clamps the gauge', () {
      final exposure = SectorExposure.fromJson(<String, Object?>{
        'sector': 'Banks',
        'exposurePct': 30.0,
        'maxSectorExposurePct': 25.0,
        'positionCount': 3,
        'maxPositionsPerSector': 3,
      });

      expect(exposure.capUsed, 1.0);
    });

    test('a position with a HOLD action needs no attention', () {
      final position = OpenPosition.fromJson(<String, Object?>{
        'id': 7,
        'ticker': 'SM',
        'action': 'HOLD',
        'unrealizedNetR': 0.4,
      });

      expect(position.needsAttention, isFalse);
      expect(position.unrealizedNetR, 0.4);
    });
  });

  group('market', () {
    test('a screener row keeps its trap flags and unranked state', () {
      final row = ScreenerStockRow.fromJson(<String, Object?>{
        'ticker': 'AAA',
        'closePrice': 12.5,
        'relativeValuationTag': 'DISCOUNT',
        'trapFlags': <Object?>['BELOW_FLOOR', 'THIN_TAPE'],
      });

      expect(row.isRanked, isFalse);
      expect(row.trapFlags, <String>['BELOW_FLOOR', 'THIN_TAPE']);
      expect(row.rsi14, isNull);
    });

    test('a ticker history keeps the newest point first and its drift word', () {
      final history = TickerHistory.fromJson(<String, Object?>{
        'ticker': 'SM',
        'points': <Object?>[
          <String, Object?>{'runDate': '2026-12-10', 'rank': 2, 'driftStatus': 'UPGRADED'},
          <String, Object?>{'runDate': '2026-12-09', 'rank': 5, 'driftStatus': 'NEW'},
        ],
      });

      expect(history.latest?.runDate, '2026-12-10');
      expect(history.latest?.driftStatus, 'UPGRADED');
      expect(history.points, hasLength(2));
    });

    test('an event due today is due', () {
      final event = MacroCalendarEvent.fromJson(<String, Object?>{
        'id': 1,
        'eventDate': '2026-12-10',
        'title': 'BSP policy meeting',
        'impact': 'HIGH',
        'daysUntil': 0,
      });

      expect(event.isDue, isTrue);
      expect(event.impact, 'HIGH');
    });
  });

  group('feeds', () {
    test('an unobserved feed is Unknown, which is not Failed', () {
      final report = FeedHealthReport.fromJson(<String, Object?>{
        'overallStatus': 'DEGRADED',
        'feeds': <Object?>[
          <String, Object?>{'source': 'YahooCharts', 'status': 'Unknown'},
          <String, Object?>{'source': 'PseEdgeDirectory', 'status': 'Ok'},
          <String, Object?>{'source': 'Embeddings', 'status': 'Degraded'},
        ],
      });

      expect(report.feeds.first.status, FeedStatus.unknown);
      expect(report.feeds[1].answered, isTrue);
      expect(report.feeds[2].answered, isFalse);
      expect(report.degradedFeeds, hasLength(2));
    });
  });

  group('desk memory', () {
    test('an empty ledger is empty, not a bad record', () {
      final memory = DeskMemorySummary.fromJson(<String, Object?>{'horizon': 'WEEK'});

      expect(memory.isEmpty, isTrue);
      expect(memory.recentWinners, isEmpty);
    });
  });
}
