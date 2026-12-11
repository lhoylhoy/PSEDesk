import 'package:flutter_test/flutter_test.dart';
import 'package:psedesk_app/core/formatters.dart';

void main() {
  group('unreported is a dash, never a zero', () {
    test('every formatter prints a dash for null', () {
      expect(formatPrice(null), dash);
      expect(formatCompactPeso(null), dash);
      expect(formatPercent(null), dash);
      expect(formatRatio(null), dash);
      expect(formatR(null), dash);
      expect(formatInteger(null), dash);
      expect(formatDeltaPercent(null), dash);
      expect(formatDeltaBasisPoints(null), dash);
      expect(formatDate(null), dash);
      expect(formatWeekday(null), dash);
      expect(formatTimestamp(null), dash);
    });

    test('a real zero stays a zero', () {
      expect(formatPercent(0), '0.00%');
      expect(formatR(0), '0.00R');
      expect(formatInteger(0), '0');
      expect(formatDeltaPercent(0), '0.0%');
    });

    test('an unparseable timestamp prints a dash rather than today', () {
      expect(formatTimestamp('not-a-date'), dash);
      expect(formatDate('24/11/2026'), dash);
    });
  });

  group('prices carry the peso sign and the right tick precision', () {
    test('sub-peso names keep four decimals', () {
      expect(formatPrice(0.86), '₱0.8600');
      expect(formatPrice(0.0125), '₱0.0125');
    });

    test('ordinary names use two decimals and grouped thousands', () {
      expect(formatPrice(12.3), '₱12.30');
      expect(formatPrice(1234.5), '₱1,234.50');
      expect(formatPrice(-1234.5), '₱-1,234.50');
    });

    test('compact peso amounts keep their unit', () {
      expect(formatCompactPeso(12500000), '₱12.5M');
      expect(formatCompactPeso(950), '₱950');
      expect(formatCompactPeso(-3200000), '-₱3.2M');
    });
  });

  group('percentages and R multiples are always signed consistently', () {
    test('positive percentages take a plus only when asked', () {
      expect(formatPercent(12.5), '+12.50%');
      expect(formatPercent(12.5, signed: false), '12.50%');
      expect(formatPercent(-3.25, digits: 1), '-3.3%');
    });

    test('an R multiple is signed but never carries a plus for a loss', () {
      expect(formatR(0.42), '+0.42R');
      expect(formatR(-1), '-1.00R');
    });

    test(
      'deltas carry a direction glyph so colour is never the only channel',
      () {
        expect(formatDeltaPercent(2.4), '▲2.4%');
        expect(formatDeltaPercent(-2.4), '▼2.4%');
        expect(formatDeltaBasisPoints(12), '▲12.0bps');
        expect(formatDeltaBasisPoints(-12), '▼12.0bps');
        expect(directionGlyph(0), '');
      },
    );

    test('ratios read as a pair', () {
      expect(formatRatio(2.5), '2.50 : 1');
    });
  });

  group('dates are formatted from their own components', () {
    test('a date-only session label never shifts by the device zone', () {
      expect(formatDate('2026-11-24'), '24 Nov 2026');
      expect(formatDate('2026-11-24T00:00:00Z'), '24 Nov 2026');
      expect(formatWeekday('2026-11-24'), 'Tue, 24 Nov 2026');
    });

    test('an instant is shown in Manila time (UTC+8)', () {
      expect(formatTimestamp('2026-11-24T07:35:00Z'), '24 Nov 2026, 15:35');
      expect(formatTimestamp('2026-11-24T16:30:00Z'), '25 Nov 2026, 00:30');
    });

    test('an impossible month or day is reported as unreported', () {
      expect(formatDate('2026-13-01'), dash);
      expect(formatDate('2026-11'), dash);
    });
  });

  test('integers are grouped and rounded', () {
    expect(formatInteger(1234567), '1,234,567');
    expect(formatInteger(999.6), '1,000');
    expect(formatInteger(-40), '-40');
  });

  test('elapsed seconds read like a stopwatch', () {
    expect(formatElapsedSeconds(42), '42s');
    expect(formatElapsedSeconds(125), '2m 05s');
    expect(formatElapsedSeconds(-5), '0s');
  });

  test('a unitless score prints bare, and an unreported one prints a dash', () {
    expect(formatDecimal(0.2441, 3), '0.244');
    expect(formatDecimal(0.5), '0.50');
    expect(formatDecimal(null), dash);
    // A Brier score is not a percentage: printing a unit here would be a lie about the scale.
    expect(formatDecimal(0.2441, 3).contains('%'), isFalse);
  });
}
