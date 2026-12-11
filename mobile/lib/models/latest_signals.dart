import '../core/json_read.dart';
import 'regime.dart';
import 'signal_run.dart';

/// The one payload the home screen reads: the stored book, the session tape, the
/// sessions a reader can open, yesterday's exits and the desk's own record card.
class LatestSignalsResponse {
  const LatestSignalsResponse({
    this.run,
    this.regime,
    this.dates = const <DateOption>[],
    this.droppedFromYesterday = const <SignalDrop>[],
    this.trustPulse,
  });

  final SignalRun? run;
  final RegimeSnapshot? regime;
  final List<DateOption> dates;
  final List<SignalDrop> droppedFromYesterday;
  final TrustPulse? trustPulse;

  /// A session is stored when the desk priced at least one book for it.
  bool get hasStoredRun => run != null;

  /// True when the tape loaded but this horizon has not been priced yet — a
  /// different empty state from "no live session stored at all".
  bool get hasTapeOnly => run == null && regime != null;

  static LatestSignalsResponse fromJson(Map<String, Object?> json) {
    return LatestSignalsResponse(
      run: SignalRun.fromJson(json['run']),
      regime: RegimeSnapshot.fromJson(json['regime']),
      dates: readObjectList(json['dates'], DateOption.fromJson),
      droppedFromYesterday: readObjectList(
        json['droppedFromYesterday'],
        SignalDrop.fromJson,
      ),
      trustPulse: TrustPulse.fromJson(json['trustPulse']),
    );
  }
}
