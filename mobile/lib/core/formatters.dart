/// Value formatters, ported from the terminal's `lib/formatters.ts`.
///
/// Two rules are load-bearing and are asserted in `test/formatters_test.dart`:
///
/// 1. **A value always carries its unit** (`₱`, `%`, `R`, `bps`), so a number is
///    never read as a different quantity than it is.
/// 2. **Unreported is `—`, never `0`.** A missing foreign-flow figure, an absent
///    probability or an unreported dial prints a dash; a zero prints `0`.
library;

/// The one dash the desk prints for an unreported value.
const String dash = '—';

const List<String> _monthNames = <String>[
  'Jan',
  'Feb',
  'Mar',
  'Apr',
  'May',
  'Jun',
  'Jul',
  'Aug',
  'Sep',
  'Oct',
  'Nov',
  'Dec',
];

const List<String> _weekdayNames = <String>[
  'Mon',
  'Tue',
  'Wed',
  'Thu',
  'Fri',
  'Sat',
  'Sun',
];

bool _isNumber(num? value) => value != null && value.isFinite;

String _groupDigits(String digits) {
  final buffer = StringBuffer();

  for (var index = 0; index < digits.length; index++) {
    if (index > 0 && (digits.length - index) % 3 == 0) {
      buffer.write(',');
    }
    buffer.write(digits[index]);
  }

  return buffer.toString();
}

String _fixed(double value, int digits) {
  final text = value.abs().toStringAsFixed(digits);
  final parts = text.split('.');
  final grouped = _groupDigits(parts.first);
  final body = parts.length > 1 ? '$grouped.${parts[1]}' : grouped;
  return value < 0 ? '-$body' : body;
}

String _trimTrailingZeros(String text) {
  if (!text.contains('.')) {
    return text;
  }

  var end = text.length;
  while (end > 0 && text[end - 1] == '0') {
    end--;
  }
  if (end > 0 && text[end - 1] == '.') {
    end--;
  }

  return text.substring(0, end);
}

String _compact(double absolute) {
  const units = <(double, String)>[
    (1000000000, 'B'),
    (1000000, 'M'),
    (1000, 'K'),
  ];

  for (final (scale, suffix) in units) {
    if (absolute >= scale) {
      final scaled = absolute / scale;
      final digits = scaled >= 100 ? 0 : 2;
      return '${_trimTrailingZeros(scaled.toStringAsFixed(digits))}$suffix';
    }
  }

  return _groupDigits(absolute.toStringAsFixed(0));
}

/// A PSE price: four decimals below PHP 1 (tick-sensitive names), two above.
String formatPrice(num? value) {
  if (!_isNumber(value)) {
    return dash;
  }

  final digits = value!.abs() < 1 ? 4 : 2;
  return '₱${_fixed(value.toDouble(), digits)}';
}

/// A peso amount in thousands/millions/billions, e.g. `₱12.5M`.
String formatCompactPeso(num? value) {
  if (!_isNumber(value)) {
    return dash;
  }

  final sign = value! < 0 ? '-' : '';
  return '$sign₱${_compact(value.toDouble().abs())}';
}

String formatPercent(num? value, {int digits = 2, bool signed = true}) {
  if (!_isNumber(value)) {
    return dash;
  }

  final sign = signed && value! > 0 ? '+' : '';
  return '$sign${value!.toStringAsFixed(digits)}%';
}

String formatRatio(num? value) {
  if (!_isNumber(value)) {
    return dash;
  }

  return '${value!.toStringAsFixed(2)} : 1';
}

/// A result in R, always signed when positive: `+0.42R`, `-1.00R`, `—`.
String formatR(num? value, {int digits = 2}) {
  if (!_isNumber(value)) {
    return dash;
  }

  final sign = value! > 0 ? '+' : '';
  return '$sign${value.toStringAsFixed(digits)}R';
}

/// Direction as a glyph, so colour is never the only channel a figure carries.
String directionGlyph(num? value) {
  if (!_isNumber(value) || value == 0) {
    return '';
  }

  return value! > 0 ? '▲' : '▼';
}

/// A direction-glyphed percentage, e.g. `▼2.4%`, `0.0%`, `—`.
String formatDeltaPercent(num? value, {int digits = 1}) {
  if (!_isNumber(value)) {
    return dash;
  }

  final glyph = directionGlyph(value);
  final magnitude = value!.abs().toStringAsFixed(digits);
  return '$glyph$magnitude%';
}

/// The same convention in basis points, for a yield dial: `▲12.0bps`.
String formatDeltaBasisPoints(num? value, {int digits = 1}) {
  if (!_isNumber(value)) {
    return dash;
  }

  final glyph = directionGlyph(value);
  final magnitude = value!.abs().toStringAsFixed(digits);
  return '$glyph${magnitude}bps';
}

String formatInteger(num? value) {
  if (!_isNumber(value)) {
    return dash;
  }

  final rounded = value!.round();
  final sign = rounded < 0 ? '-' : '';
  return '$sign${_groupDigits(rounded.abs().toString())}';
}

/// A bare decimal for a unitless score (Brier, ρ, log loss): `0.244`, `—`.
///
/// It prints no unit because the quantity is dimensionless — printing `%` on a Brier score
/// would be the bug this formatter exists to prevent.
String formatDecimal(num? value, [int digits = 2]) {
  if (!_isNumber(value)) {
    return dash;
  }

  return value!.toStringAsFixed(digits);
}

/// Elapsed wall clock for a long server action: `42s`, `2m 05s`.
String formatElapsedSeconds(int totalSeconds) {
  final seconds = totalSeconds < 0 ? 0 : totalSeconds;
  final minutes = seconds ~/ 60;
  final remainder = seconds % 60;

  return minutes > 0
      ? '${minutes}m ${remainder.toString().padLeft(2, '0')}s'
      : '${remainder}s';
}

({int year, int month, int day})? _parseDateOnly(String? value) {
  final text = value?.trim();
  if (text == null || text.length < 10) {
    return null;
  }

  final parts = text.substring(0, 10).split('-');
  if (parts.length != 3) {
    return null;
  }

  final year = int.tryParse(parts[0]);
  final month = int.tryParse(parts[1]);
  final day = int.tryParse(parts[2]);

  if (year == null || month == null || day == null || month < 1 || month > 12) {
    return null;
  }

  return (year: year, month: month, day: day);
}

String _shortDate(({int year, int month, int day}) date) {
  return '${date.day.toString().padLeft(2, '0')} ${_monthNames[date.month - 1]} ${date.year}';
}

/// A trading day in Asia/Manila, e.g. `24 Nov 2026`.
///
/// A date-only string is formatted from its own components: the desk's session
/// label is a Manila calendar day, so applying the device's zone to it would be
/// the bug (a reader in UTC−5 would see the previous day).
String formatDate(String? value) {
  final date = _parseDateOnly(value);
  return date == null ? dash : _shortDate(date);
}

/// A trading day with its weekday, e.g. `Tue, 24 Nov 2026`.
String formatWeekday(String? value) {
  final date = _parseDateOnly(value);
  if (date == null) {
    return dash;
  }

  final weekday = DateTime.utc(date.year, date.month, date.day).weekday;
  return '${_weekdayNames[weekday - 1]}, ${_shortDate(date)}';
}

/// An instant in Manila time, e.g. `24 Nov 2026, 15:35`.
String formatTimestamp(String? value) {
  if (value == null || value.trim().isEmpty) {
    return dash;
  }

  final parsed = DateTime.tryParse(value.trim());
  if (parsed == null) {
    return dash;
  }

  // The desk is Manila-only (UTC+8, no DST), so the conversion is a fixed shift.
  final manila = parsed.toUtc().add(const Duration(hours: 8));
  final date = (year: manila.year, month: manila.month, day: manila.day);
  final hour = manila.hour.toString().padLeft(2, '0');
  final minute = manila.minute.toString().padLeft(2, '0');

  return '${_shortDate(date)}, $hour:$minute';
}
