import 'package:flutter/foundation.dart';

import '../core/horizons.dart';
import '../data/desk_api.dart';
import '../data/desk_api_exception.dart';
import '../models/latest_signals.dart';
import '../models/signal_run.dart';

/// The state one horizon's book can be in.
///
/// A refresh over data that already loaded stays [LoadedBook] and reports the
/// failure separately ([DeskController.refreshFailure]) — the terminal's rule that
/// waiting or failing never blanks the screen.
sealed class Loadable<T> {
  const Loadable();
}

final class LoadingBook<T> extends Loadable<T> {
  const LoadingBook();
}

final class LoadedBook<T> extends Loadable<T> {
  const LoadedBook(this.value, this.fetchedAt);

  final T value;
  final DateTime fetchedAt;
}

final class FailedBook<T> extends Loadable<T> {
  const FailedBook(this.error);

  final DeskApiException error;
}

/// Owns the selected horizon, the four books' load state, the chosen session and the
/// one scan the app can start.
///
/// Reads are `GET`s. The single write is [scan] — the paid `run-now` the reader
/// confirms first — and even that only says "price it now": the desk downloads the
/// tape, ranks it and stores the book, and every number still arrives from the API.
class DeskController extends ChangeNotifier {
  DeskController(this._api, {Horizon horizon = Horizon.week})
    // A named private field formal is not expressible, so the horizon is
    // initialised in the list rather than in the parameter.
    // ignore: prefer_initializing_formals
    : _horizon = horizon;

  DeskApi _api;

  Horizon _horizon;
  String? _selectedDate;
  bool _busy = false;
  bool _scanning = false;
  DateTime? _scanStartedAt;
  DeskApiException? _scanFailure;
  final Map<Horizon, Loadable<LatestSignalsResponse>> _books = {};
  final Map<Horizon, DeskApiException> _refreshFailures = {};

  DeskApi get api => _api;

  Horizon get horizon => _horizon;
  bool get busy => _busy;

  /// True while the desk is pricing this horizon; the screen shows a clock, not a
  /// guess about which stage the server is in.
  bool get scanning => _scanning;

  /// When the current scan started, so elapsed time is wall clock and not a fake
  /// progress bar.
  DateTime? get scanStartedAt => _scanStartedAt;

  /// A scan that did not finish. The book on screen is untouched and the screen says
  /// so, exactly like a failed refresh.
  DeskApiException? get scanFailure => _scanFailure;

  /// A scan may not start while one is running or a read is in flight: the desk owns a
  /// single-job gate, and the app should not race it.
  bool get canScan => !_scanning && !_busy;
  String? get selectedDate => _selectedDate;
  String get baseUrl => _api.config.baseUrl;

  Loadable<LatestSignalsResponse> get book =>
      _books[_horizon] ?? const LoadingBook<LatestSignalsResponse>();

  /// A failed refresh that must be shown above the last good payload.
  DeskApiException? get refreshFailure => _refreshFailures[_horizon];

  void selectHorizon(Horizon horizon) {
    if (horizon == _horizon) {
      return;
    }

    _horizon = horizon;
    notifyListeners();

    if (!_books.containsKey(horizon)) {
      unawaited(load());
    }
  }

  /// Loads the selected horizon. `force` re-reads even when a book is stored, which
  /// is what pull-to-refresh does.
  Future<void> load({bool force = false, Horizon? horizon}) async {
    if (_scanning) {
      return;
    }

    final target = horizon ?? _horizon;
    final existing = _books[target];

    if (!force && existing is LoadedBook<LatestSignalsResponse>) {
      return;
    }

    if (_busy) {
      return;
    }

    _busy = true;
    _refreshFailures.remove(target);
    if (existing is! LoadedBook<LatestSignalsResponse>) {
      _books[target] = const LoadingBook<LatestSignalsResponse>();
    }
    notifyListeners();

    try {
      final date = _selectedDate;
      final data = date == null
          ? await _api.latest(target)
          : await _api.byDate(date, target);
      _books[target] = LoadedBook<LatestSignalsResponse>(data, DateTime.now());
    } on DeskApiException catch (error) {
      final fallback = _books[target];
      if (fallback is LoadedBook<LatestSignalsResponse>) {
        _refreshFailures[target] = error;
      } else {
        _books[target] = FailedBook<LatestSignalsResponse>(error);
      }
    } finally {
      _busy = false;
      notifyListeners();
    }
  }

  /// Opens a stored session, or `null` to return to the newest one.
  Future<void> selectDate(String? date) async {
    _selectedDate = date;
    await load(force: true);
  }

  /// Asks the desk to price the selected horizon from the live tape, then reads the
  /// book it stored.
  ///
  /// This is the app's one write (`POST run-now`, forced), and the only call that
  /// spends model credit — the caller must confirm it first. The method never parses
  /// a price itself: after the scan lands it re-reads the stored envelope, so the
  /// call, the exits and the record are the same fields the terminal prints. A
  /// failure leaves the last good book on screen and reports why in [scanFailure].
  Future<SignalRun?> scan() async {
    if (!canScan) {
      return null;
    }

    _scanning = true;
    _scanFailure = null;
    _scanStartedAt = DateTime.now();
    notifyListeners();

    SignalRun? run;
    try {
      run = await _api.runNow(_horizon);
    } on DeskApiException catch (error) {
      _scanFailure = error;
    } finally {
      _scanning = false;
      _scanStartedAt = null;
      notifyListeners();
    }

    if (run == null) {
      return null;
    }

    // The scan priced the newest session, so a stored session the reader had open is
    // history now, and every other horizon's cached book predates this tape.
    _selectedDate = null;
    _books.removeWhere((horizon, _) => horizon != _horizon);
    _refreshFailures.removeWhere((horizon, _) => horizon != _horizon);
    await load(force: true);

    return run;
  }

  /// Clears the scan failure line without starting another (paid) scan.
  void clearScanFailure() {
    if (_scanFailure == null) {
      return;
    }

    _scanFailure = null;
    notifyListeners();
  }

  /// Replaces the API client after the reader edits the base URL, and forgets the
  /// books loaded from the old origin so nothing is shown against the wrong desk.
  void replaceApi(DeskApi api) {
    _api = api;
    _books.clear();
    _refreshFailures.clear();
    _scanFailure = null;
    notifyListeners();
    unawaited(load());
  }
}

/// Small helper so the controller can fire a load without awaiting it.
void unawaited(Future<void> future) {
  future.ignore();
}
