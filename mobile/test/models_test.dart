import 'package:flutter_test/flutter_test.dart';
import 'package:psedesk_app/core/horizons.dart';
import 'package:psedesk_app/models/latest_signals.dart';
import 'package:psedesk_app/models/research.dart';
import 'package:psedesk_app/models/signal_item.dart';
import 'package:psedesk_app/models/signal_run.dart';
import 'package:psedesk_app/models/trade_plan.dart';

void main() {
  group('SignalItem tolerates an older payload', () {
    test(
      'missing prices become zero and missing copy becomes a placeholder',
      () {
        final item = SignalItem.fromJson(<String, Object?>{'ticker': 'SM'});

        expect(item.ticker, 'SM');
        expect(item.companyName, 'Unnamed listing');
        expect(item.entryPrice, 0);
        expect(item.edgeVerdict, 'WATCH_ONLY');
        expect(item.isBuyable, isFalse);
        expect(item.metrics, isNull);
        expect(item.wavePlan, isNull);
        expect(item.orderTicket, isNull);
        expect(item.disclosures, isEmpty);
      },
    );

    test('a full row keeps every server-owned figure', () {
      final item = SignalItem.fromJson(<String, Object?>{
        'ticker': 'SM',
        'companyName': 'SM Investments',
        'rank': 1,
        'edgeVerdict': 'TRADE',
        'entryPrice': 850.0,
        'stopLoss': 812.5,
        'targetPrice': 925.0,
        'winProbability': 0.68,
        'netRiskRewardRatio': 1.95,
        'trapFlags': <Object?>['NONE', 'SRO_DILUTION', 7],
      });

      expect(item.isBuyable, isTrue);
      expect(item.winProbability, 0.68);
      expect(item.trapFlags, <String>['NONE', 'SRO_DILUTION']);
    });

    test('non-numeric prices read as unreported instead of NaN', () {
      final item = SignalItem.fromJson(<String, Object?>{
        'ticker': 'SM',
        'entryPrice': 'not a price',
        'stopLoss': null,
      });

      expect(item.entryPrice, 0);
      expect(item.stopLoss, 0);
      expect(item.targetPrice, 0);
    });

    test(
      'a hard trap is identified from the disclosure, not the flag list',
      () {
        final item = SignalItem.fromJson(<String, Object?>{
          'ticker': 'SM',
          'disclosures': <Object?>[
            <String, Object?>{
              'headline': 'Stock rights offering',
              'trapFlag': 'SRO_DILUTION',
            },
            <String, Object?>{
              'headline': 'Quarterly report',
              'trapFlag': 'NONE',
            },
          ],
        });

        expect(item.disclosures.length, 2);
        expect(item.disclosures.first.isHardTrap, isTrue);
        expect(item.disclosures.last.isHardTrap, isFalse);
      },
    );
  });

  group('WaveTradePlan refuses to print half a plan', () {
    test('a plan missing a leg is dropped entirely', () {
      final plan = WaveTradePlan.fromJson(<String, Object?>{
        'idealBuyPrice': 12.0,
        'cutLossPrice': 11.5,
      });

      expect(plan, isNull);
    });

    test('a complete plan keeps its legs, its trail and its entry status', () {
      final plan = WaveTradePlan.fromJson(<String, Object?>{
        'idealBuyPrice': 12.0,
        'cutLossPrice': 11.5,
        'breakEvenStopPrice': 12.1,
        'targetPrice': 13.4,
        'maxChasePrice': 12.3,
        'lockBreakEvenTriggerPrice': 12.6,
        'trailWaveTriggerPrice': 12.9,
        'trailStopPrice': 12.4,
        'entryStatus': 'READY_NOW',
        'maxHoldTradingDays': 15,
      });

      expect(plan, isNotNull);
      expect(plan!.targetPrice, 13.4);
      expect(plan.trailStopPrice, 12.4);
      expect(plan.entryStatus, 'READY_NOW');
      expect(plan.maxHoldTradingDays, 15);
    });

    test('absent sub-objects are null rather than empty shells', () {
      expect(WaveTradePlan.fromJson(null), isNull);
      expect(OrderTicket.fromJson(null), isNull);
      expect(ModelProvenance.fromJson(null), isNull);
      expect(WaveTradePlan.fromJson(const <String, Object?>{}), isNull);
    });
  });

  group('SignalRun skips entries it cannot read', () {
    test('a malformed item is dropped, the readable one survives', () {
      final run = SignalRun.fromJson(<String, Object?>{
        'runDate': '2026-11-24',
        'items': <Object?>[
          'not an object',
          <String, Object?>{'ticker': 'SM'},
          42,
        ],
        'tradeCount': 1,
        'smallSizeCount': 0,
        'watchOnlyCount': 0,
      });

      expect(run, isNotNull);
      expect(run!.items.length, 1);
      expect(run.buyableCount, 1);
      expect(run.tradeCount + run.smallSizeCount, run.buyableCount);
    });

    test('an absent run is null', () {
      expect(SignalRun.fromJson(null), isNull);
    });

    test('provenance is read from modelProvenance', () {
      final run = SignalRun.fromJson(<String, Object?>{
        'runDate': '2026-11-24',
        'modelProvenance': <String, Object?>{
          'engine': 'ollama',
          'model': 'qwen3',
          'retryCount': 1,
          'latencyMs': 8200,
          'schemaConstrained': true,
        },
      });

      expect(run!.provenance?.engine, 'ollama');
      expect(run.provenance?.retryCount, 1);
    });

    test('a drop without a reason still names its category', () {
      final drop = SignalDrop.fromJson(<String, Object?>{
        'ticker': 'BDO',
        'dropCategory': 'TARGET_HIT',
      });

      expect(drop.dropCategory, 'TARGET_HIT');
      expect(drop.reason, isNotEmpty);
    });
  });

  group('LatestSignalsResponse distinguishes its empty states', () {
    test('a tape without a book is "tape only", not "nothing stored"', () {
      final response = LatestSignalsResponse.fromJson(<String, Object?>{
        'regime': <String, Object?>{
          'tradeDate': '2026-11-24',
          'regime': 'BULLISH',
        },
      });

      expect(response.hasStoredRun, isFalse);
      expect(response.hasTapeOnly, isTrue);
      expect(response.trustPulse, isNull);
    });

    test('an empty payload is neither', () {
      final response = LatestSignalsResponse.fromJson(
        const <String, Object?>{},
      );

      expect(response.hasStoredRun, isFalse);
      expect(response.hasTapeOnly, isFalse);
      expect(response.dates, isEmpty);
    });
  });

  group('research payloads', () {
    test('a position advice block is optional and parsed when present', () {
      final research = TickerResearch.fromJson(<String, Object?>{
        'ticker': 'SM',
        'plan': <String, Object?>{
          'entryPrice': 850.0,
          'stopLoss': 812.5,
          'targetPrice': 925.0,
        },
        'positionAdvice': <String, Object?>{
          'averageCost': 800.0,
          'currentPrice': 850.0,
          'breakEvenPrice': 806.0,
          'suggestedStopPrice': 812.5,
          'suggestedTargetPrice': 925.0,
          'action': 'MOVE_STOP_TO_BREAKEVEN',
          'headline': 'Move the stop to break-even',
          'explanation': 'The move has paid for fees.',
        },
      });

      expect(research.positionAdvice?.action, 'MOVE_STOP_TO_BREAKEVEN');
      expect(research.plan.entryPrice, 850.0);
    });

    test('a research payload without a plan still parses to zeroes', () {
      final research = TickerResearch.fromJson(<String, Object?>{
        'ticker': 'SM',
      });

      expect(research.plan.entryPrice, 0);
      expect(research.positionAdvice, isNull);
      expect(research.edgeVerdict, 'WATCH_ONLY');
    });
  });

  group('horizon wire values', () {
    test('the four books round-trip; unknown values fall back to week', () {
      expect(horizonFromWire('DAY'), Horizon.day);
      expect(horizonFromWire('month'), Horizon.month);
      expect(horizonFromWire('YEAR'), Horizon.year);
      expect(horizonFromWire('QUARTER'), Horizon.week);
      expect(horizonFromWire(null), Horizon.week);
    });

    test('each book carries the copy the terminal shows', () {
      for (final horizon in Horizon.values) {
        expect(horizon.meta.friendlyTab, isNotEmpty);
        expect(horizon.meta.friendlyTitle, isNotEmpty);
        expect(horizon.meta.friendlySummary, isNotEmpty);
        expect(horizon.meta.holding, isNotEmpty);
        expect(horizon.wire, horizon.name.toUpperCase());
      }
    });
  });
}
