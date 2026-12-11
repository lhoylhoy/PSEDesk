/// Lenient readers for the desk's JSON.
///
/// The API is authoritative about types, but a client that throws on a `null`
/// where a number was expected is not a client. Every reader here treats an
/// absent, `null` or unparseable value as **unreported**, so the UI can print an
/// em dash instead of inventing a zero — the same rule the web terminal follows.
library;

/// A JSON object, or `null` when the value is not one.
Map<String, Object?>? readMap(Object? value) {
  if (value is Map<String, Object?>) {
    return value;
  }

  if (value is Map) {
    return value.map((key, entry) => MapEntry(key.toString(), entry));
  }

  return null;
}

/// A JSON array, or an empty list when the value is not one.
List<Object?> readList(Object? value) {
  return value is List ? value : const <Object?>[];
}

String? readString(Object? value) {
  if (value is String) {
    final trimmed = value.trim();
    return trimmed.isEmpty || trimmed == 'null' ? null : trimmed;
  }

  return null;
}

/// A non-blank string, falling back to [fallback] — for copy the UI must print.
String readStringOr(Object? value, String fallback) =>
    readString(value) ?? fallback;

double? readDouble(Object? value) {
  if (value is num) {
    return value.isFinite ? value.toDouble() : null;
  }

  if (value is String) {
    final parsed = double.tryParse(value.trim());
    return parsed != null && parsed.isFinite ? parsed : null;
  }

  return null;
}

double readDoubleOr(Object? value, double fallback) =>
    readDouble(value) ?? fallback;

int? readInt(Object? value) {
  if (value is int) {
    return value;
  }

  if (value is num) {
    return value.isFinite ? value.round() : null;
  }

  if (value is String) {
    return int.tryParse(value.trim());
  }

  return null;
}

bool readBool(Object? value, {bool fallback = false}) {
  if (value is bool) {
    return value;
  }

  if (value is num) {
    return value != 0;
  }

  if (value is String) {
    final normalised = value.trim().toLowerCase();
    if (normalised == 'true' || normalised == '1' || normalised == 'yes') {
      return true;
    }
    if (normalised == 'false' || normalised == '0' || normalised == 'no') {
      return false;
    }
  }

  return fallback;
}

/// Parses a list of objects, skipping entries the parser rejects.
List<T> readObjectList<T>(
  Object? value,
  T Function(Map<String, Object?> json) parse,
) {
  final items = <T>[];

  for (final element in readList(value)) {
    final json = readMap(element);
    if (json != null) {
      items.add(parse(json));
    }
  }

  return items;
}

/// Parses a list of enum-ish strings, dropping blanks and duplicates.
List<String> readStringList(Object? value) {
  final seen = <String>{};
  final items = <String>[];

  for (final element in readList(value)) {
    final text = readString(element);
    if (text != null && seen.add(text)) {
      items.add(text);
    }
  }

  return items;
}

/// True when the field carries a usable number (used to pick a unit-bearing label).
bool hasNumber(Object? value) => readDouble(value) != null;
