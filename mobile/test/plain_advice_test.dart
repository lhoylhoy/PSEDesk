import 'package:flutter_test/flutter_test.dart';
import 'package:psedesk_app/core/plain_advice.dart';

void main() {
  group('verdict copy', () {
    test('the three server verdicts map to plain labels', () {
      expect(describePlainVerdict('TRADE').label, 'Qualifies (Full)');
      expect(describePlainVerdict('SMALL_SIZE').label, 'Qualifies (Half)');
      expect(describePlainVerdict('WATCH_ONLY').label, 'Watch Only');
    });

    test('only TRADE and SMALL_SIZE carry a sized position', () {
      expect(describePlainVerdict('TRADE').buyable, isTrue);
      expect(describePlainVerdict('SMALL_SIZE').buyable, isTrue);
      expect(describePlainVerdict('WATCH_ONLY').buyable, isFalse);
    });

    test(
      'an unknown or missing verdict reads as watch-only, never buyable',
      () {
        expect(describePlainVerdict(null).buyable, isFalse);
        expect(describePlainVerdict('SOMETHING_NEW').label, 'Watch Only');
      },
    );

    test('watch-only reasons are translated, but only when recognised', () {
      expect(
        describeWatchOnlyReason(
          'WATCH_ONLY',
          'Blocked by cash-preservation guard',
        ),
        contains('breadth'),
      );
      expect(
        describeWatchOnlyReason(
          'WATCH_ONLY',
          'Reward is below the noise floor',
        ),
        contains('noise'),
      );
      expect(
        describeWatchOnlyReason(
          'WATCH_ONLY',
          'A novel reason from a newer build',
        ),
        'A novel reason from a newer build',
      );
      expect(
        describeWatchOnlyReason('WATCH_ONLY', null),
        describePlainVerdict('WATCH_ONLY').explanation,
      );
    });
  });

  group('market call copy', () {
    test('the three calls become traffic lights', () {
      expect(describeMarketCall('RIDE_THE_WAVE').label, 'Green light');
      expect(describeMarketCall('BE_SELECTIVE').label, 'Amber light');
      expect(describeMarketCall('STAY_IN_CASH').label, 'Red light');
      expect(describeMarketCall('STAY_IN_CASH').tone, DeskTone.negative);
    });

    test('a missing call waits instead of inventing one', () {
      final copy = describeMarketCall(null);
      expect(copy.label, 'Reading the market');
      expect(copy.tone, DeskTone.neutral);
    });
  });

  group('entry timing copy', () {
    test('inside the band names the band', () {
      final timing = describeEntryTiming(
        'READY_NOW',
        idealBuyPrice: 12.0,
        maxChasePrice: 12.5,
      );
      expect(timing.label, 'Inside the band');
      expect(timing.detail, contains('₱12.00'));
      expect(timing.wait, isFalse);
    });

    test('an extended name tells the reader to wait, never to chase', () {
      final timing = describeEntryTiming(
        'EXTENDED_WAIT_PULLBACK',
        maxChasePrice: 12.5,
      );
      expect(timing.wait, isTrue);
      expect(timing.tone, DeskTone.caution);
      expect(timing.detail, contains('₱12.50'));
    });

    test('a broken setup is negative and explicit', () {
      final timing = describeEntryTiming('BROKEN_BELOW_STOP');
      expect(timing.label, 'Setup is broken');
      expect(timing.tone, DeskTone.negative);
    });

    test('an unknown status asks the reader to re-price rather than guess', () {
      expect(describeEntryTiming('SOME_NEW_STATUS').label, 'Check the plan');
      expect(describeEntryTiming(null).wait, isTrue);
    });
  });

  group('small readings', () {
    test('drift and trap codes become sentences', () {
      expect(describeDriftStatus('NEW'), 'New pick');
      expect(describeDriftStatus(null), 'Updated');
      expect(describeTrapFlag('SRO_DILUTION'), contains('dilute'));
      expect(describeTrapFlag('NONE'), contains('No company-specific caution'));
      expect(describeTrapFlag('UNSEEN_FLAG'), 'unseen flag');
    });

    test('win chance compares the estimate with its own break-even rate', () {
      expect(describeWinChance(null, 0.5), contains('No estimate'));
      expect(describeWinChance(0.72, 0.45), contains('Good odds'));
      expect(describeWinChance(0.47, 0.45), contains('Slight edge'));
      expect(describeWinChance(0.30, 0.45), contains('Below break-even'));
    });

    test('conviction is banded', () {
      expect(describeConviction(null), 'Unrated');
      expect(describeConviction(85), 'Very high confidence');
      expect(describeConviction(72), 'High confidence');
      expect(describeConviction(64), 'Moderate confidence');
      expect(describeConviction(40), 'Low confidence');
    });

    test('market mood explains the regime in plain words', () {
      expect(describeMarketMood('BULLISH').tone, DeskTone.positive);
      expect(describeMarketMood('BEARISH').headline, contains('cash'));
      expect(describeMarketMood(null).tone, DeskTone.neutral);
    });

    test('cash advice escalates with the level the desk recommends', () {
      expect(describeCashAdvice(null), contains('Run today’s advice'));
      expect(describeCashAdvice(80), contains('mostly in cash'));
      expect(describeCashAdvice(55), contains('more than half'));
      expect(describeCashAdvice(30), contains('cash buffer'));
      expect(describeCashAdvice(10), contains('deploys most'));
    });
  });
}
