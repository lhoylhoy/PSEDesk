import '../core/json_read.dart';
import 'learned_factor.dart';

/// The desk's memory of its own results, computed from the stored ledger only:
/// `GET /api/signals/desk-memory`.
///
/// This is the block the model's own prompt reads, so the screen and the model are
/// looking at the same record — the app prints it rather than summarising it.
/// One sector's realized record in the forward ledger.
class SectorMemory {
  const SectorMemory({
    required this.sector,
    this.samples = 0,
    this.winRate,
    this.averageRealizedNetR,
  });

  final String sector;
  final int samples;
  final double? winRate;
  final double? averageRealizedNetR;

  static SectorMemory fromJson(Map<String, Object?> json) {
    return SectorMemory(
      sector: readStringOr(json['sector'], '—'),
      samples: readInt(json['samples']) ?? 0,
      winRate: readDouble(json['winRate']),
      averageRealizedNetR: readDouble(json['averageRealizedNetR']),
    );
  }
}

/// One resolved stop-out, kept as a post-mortem line.
class LossPostMortem {
  const LossPostMortem({
    required this.ticker,
    this.runDate = '',
    this.entryPrice,
    this.stopLoss,
    this.realizedNetR,
    this.barsHeld = 0,
    this.thesis,
    this.bearCase,
  });

  final String ticker;
  final String runDate;
  final double? entryPrice;
  final double? stopLoss;
  final double? realizedNetR;
  final int barsHeld;
  final String? thesis;
  final String? bearCase;

  static LossPostMortem fromJson(Map<String, Object?> json) {
    return LossPostMortem(
      ticker: readStringOr(json['ticker'], '—'),
      runDate: readStringOr(json['runDate'], ''),
      entryPrice: readDouble(json['entryPrice']),
      stopLoss: readDouble(json['stopLoss']),
      realizedNetR: readDouble(json['realizedNetR']),
      barsHeld: readInt(json['barsHeld']) ?? 0,
      thesis: readString(json['thesis']),
      bearCase: readString(json['bearCase']),
    );
  }
}

/// One resolved winner, kept as a positive-feedback anchor.
class WinPostMortem {
  const WinPostMortem({
    required this.ticker,
    this.runDate = '',
    this.entryPrice,
    this.exitPrice,
    this.realizedNetR,
    this.barsHeld = 0,
    this.outcomeStatus = '',
    this.thesis,
  });

  final String ticker;
  final String runDate;
  final double? entryPrice;
  final double? exitPrice;
  final double? realizedNetR;
  final int barsHeld;
  final String outcomeStatus;
  final String? thesis;

  static WinPostMortem fromJson(Map<String, Object?> json) {
    return WinPostMortem(
      ticker: readStringOr(json['ticker'], '—'),
      runDate: readStringOr(json['runDate'], ''),
      entryPrice: readDouble(json['entryPrice']),
      exitPrice: readDouble(json['exitPrice']),
      realizedNetR: readDouble(json['realizedNetR']),
      barsHeld: readInt(json['barsHeld']) ?? 0,
      outcomeStatus: readStringOr(json['outcomeStatus'], ''),
      thesis: readString(json['thesis']),
    );
  }
}

/// One book's memory.
class DeskMemorySummary {
  const DeskMemorySummary({
    required this.horizon,
    this.resolvedCount = 0,
    this.winRate,
    this.expectancyR,
    this.brierScore,
    this.calibrationBiasPct,
    this.bestSectors = const <SectorMemory>[],
    this.worstSectors = const <SectorMemory>[],
    this.topFactors = const <LearnedFactorWeight>[],
    this.recentStopOuts = const <LossPostMortem>[],
    this.recentWinners = const <WinPostMortem>[],
  });

  final String horizon;
  final int resolvedCount;
  final double? winRate;
  final double? expectancyR;
  final double? brierScore;

  /// Predicted minus realized win rate, in points; positive means the desk over-promises.
  final double? calibrationBiasPct;
  final List<SectorMemory> bestSectors;
  final List<SectorMemory> worstSectors;
  final List<LearnedFactorWeight> topFactors;
  final List<LossPostMortem> recentStopOuts;
  final List<WinPostMortem> recentWinners;

  /// True when the ledger has nothing resolved yet, so the memory is empty rather than bad.
  bool get isEmpty => resolvedCount == 0;

  static DeskMemorySummary fromJson(Map<String, Object?> json) {
    return DeskMemorySummary(
      horizon: readStringOr(json['horizon'], ''),
      resolvedCount: readInt(json['resolvedCount']) ?? 0,
      winRate: readDouble(json['winRate']),
      expectancyR: readDouble(json['expectancyR']),
      brierScore: readDouble(json['brierScore']),
      calibrationBiasPct: readDouble(json['calibrationBiasPct']),
      bestSectors: readObjectList(json['bestSectors'], SectorMemory.fromJson),
      worstSectors: readObjectList(json['worstSectors'], SectorMemory.fromJson),
      topFactors: readObjectList(
        json['topFactors'],
        LearnedFactorWeight.fromJson,
      ),
      recentStopOuts: readObjectList(
        json['recentStopOuts'],
        LossPostMortem.fromJson,
      ),
      recentWinners: readObjectList(
        json['recentWinners'],
        WinPostMortem.fromJson,
      ),
    );
  }
}
