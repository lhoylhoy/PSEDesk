import '../core/json_read.dart';

/// One event on the desk's macro calendar: `GET /api/signals/macro-calendar`.
///
/// The run prompt reads these, so the phone shows exactly what the model was told was coming:
/// a BSP meeting, a CPI print, a dividend ex-date. [daysUntil] is server-computed against the
/// Manila calendar day, so the app never re-derives it from the device clock.
class MacroCalendarEvent {
  const MacroCalendarEvent({
    required this.id,
    required this.eventDate,
    this.category = '',
    this.title = '',
    this.impact = 'MEDIUM',
    this.daysUntil = 0,
    this.notes = '',
    this.source = '',
  });

  final int id;
  final String eventDate;
  final String category;
  final String title;

  /// `HIGH`, `MEDIUM` — the same severity word the prompt carries.
  final String impact;
  final int daysUntil;
  final String notes;
  final String source;

  /// Already happened or happening today.
  bool get isDue => daysUntil <= 0;

  static MacroCalendarEvent fromJson(Map<String, Object?> json) {
    return MacroCalendarEvent(
      id: readInt(json['id']) ?? 0,
      eventDate: readStringOr(json['eventDate'], ''),
      category: readStringOr(json['category'], ''),
      title: readStringOr(json['title'], ''),
      impact: readStringOr(json['impact'], 'MEDIUM'),
      daysUntil: readInt(json['daysUntil']) ?? 0,
      notes: readStringOr(json['notes'], ''),
      source: readStringOr(json['source'], ''),
    );
  }
}
