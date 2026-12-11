import '../core/json_read.dart';

/// Sector medians the valuation tags are read against: `GET /api/research/screener`.
///
/// The desk compares a name with its own sector, never with the whole market, so the medians
/// travel with the rows rather than being recomputed on the client from a partial list.
class SectorMedianComps {
  const SectorMedianComps({
    required this.sector,
    this.stockCount = 0,
    this.sectorQuadrant,
    this.medianPeRatio,
    this.medianPbRatio,
    this.medianRoePct,
    this.medianDividendYieldPct,
    this.medianRs63dPct,
    this.medianAvgTurnover20dPhp,
  });

  final String sector;
  final int stockCount;
  final String? sectorQuadrant;
  final double? medianPeRatio;
  final double? medianPbRatio;
  final double? medianRoePct;
  final double? medianDividendYieldPct;
  final double? medianRs63dPct;
  final double? medianAvgTurnover20dPhp;

  static SectorMedianComps fromJson(Map<String, Object?> json) {
    return SectorMedianComps(
      sector: readStringOr(json['sector'], '—'),
      stockCount: readInt(json['stockCount']) ?? 0,
      sectorQuadrant: readString(json['sectorQuadrant']),
      medianPeRatio: readDouble(json['medianPeRatio']),
      medianPbRatio: readDouble(json['medianPbRatio']),
      medianRoePct: readDouble(json['medianRoePct']),
      medianDividendYieldPct: readDouble(json['medianDividendYieldPct']),
      medianRs63dPct: readDouble(json['medianRs63dPct']),
      medianAvgTurnover20dPhp: readDouble(json['medianAvgTurnover20dPhp']),
    );
  }
}

/// One name in the valuation-and-factor universe, unranked: the screener is a lookup table,
/// not a book, so a row carries no verdict and no position size.
class ScreenerStockRow {
  const ScreenerStockRow({
    required this.ticker,
    this.companyName = '',
    this.sector = '',
    this.sectorQuadrant,
    this.closePrice,
    this.changePct,
    this.avgTurnover20dPhp,
    this.passesLiquidityFloor = false,
    this.latestRank,
    this.peRatio,
    this.pbRatio,
    this.peVsSectorMedianPct,
    this.pbVsSectorMedianPct,
    this.relativeValuationTag = 'UNREPORTED',
    this.roePct,
    this.netMarginPct,
    this.revenueGrowthYoYPct,
    this.netIncomeGrowthYoYPct,
    this.liabilitiesToEquity,
    this.marketCapPhp,
    this.freeFloatPct,
    this.trailingDividendYieldPct,
    this.reportingCurrency,
    this.relativeStrength63d,
    this.weinsteinStage,
    this.rsi14,
    this.volatilityContractionRatio,
    this.chaikinMoneyFlow20d,
    this.upDownVolumeRatio20d,
    this.beta252d,
    this.maxDrawdown252dPct,
    this.insiderNetValue30dPhp,
    this.insiderNetValue90dPhp,
    this.insiderSignal = '',
    this.foreignNet5dPhp,
    this.foreignNet20dPhp,
    this.foreignConsecutiveDays,
    this.researchNoteCount = 0,
    this.latestNoteConviction,
    this.trapFlags = const <String>[],
  });

  final String ticker;
  final String companyName;
  final String sector;
  final String? sectorQuadrant;
  final double? closePrice;
  final double? changePct;
  final double? avgTurnover20dPhp;
  final bool passesLiquidityFloor;
  final int? latestRank;
  final double? peRatio;
  final double? pbRatio;
  final double? peVsSectorMedianPct;
  final double? pbVsSectorMedianPct;

  /// `DISCOUNT`, `INLINE`, `PREMIUM` or `UNREPORTED`.
  final String relativeValuationTag;
  final double? roePct;
  final double? netMarginPct;
  final double? revenueGrowthYoYPct;
  final double? netIncomeGrowthYoYPct;
  final double? liabilitiesToEquity;
  final double? marketCapPhp;
  final double? freeFloatPct;
  final double? trailingDividendYieldPct;
  final String? reportingCurrency;
  final double? relativeStrength63d;
  final String? weinsteinStage;
  final double? rsi14;
  final double? volatilityContractionRatio;
  final double? chaikinMoneyFlow20d;
  final double? upDownVolumeRatio20d;
  final double? beta252d;
  final double? maxDrawdown252dPct;
  final double? insiderNetValue30dPhp;
  final double? insiderNetValue90dPhp;
  final String insiderSignal;
  final double? foreignNet5dPhp;
  final double? foreignNet20dPhp;
  final int? foreignConsecutiveDays;
  final int researchNoteCount;
  final String? latestNoteConviction;

  /// Server-written trap names the screen found on this name; empty means none.
  final List<String> trapFlags;

  /// True when the row carries anything the reader could mistake for a recommendation.
  bool get isRanked => latestRank != null;

  static ScreenerStockRow fromJson(Map<String, Object?> json) {
    return ScreenerStockRow(
      ticker: readStringOr(json['ticker'], '—'),
      companyName: readStringOr(json['companyName'], 'Unnamed listing'),
      sector: readStringOr(json['sector'], ''),
      sectorQuadrant: readString(json['sectorQuadrant']),
      closePrice: readDouble(json['closePrice']),
      changePct: readDouble(json['changePct']),
      avgTurnover20dPhp: readDouble(json['avgTurnover20dPhp']),
      passesLiquidityFloor: readBool(json['passesLiquidityFloor']),
      latestRank: readInt(json['latestRank']),
      peRatio: readDouble(json['peRatio']),
      pbRatio: readDouble(json['pbRatio']),
      peVsSectorMedianPct: readDouble(json['peVsSectorMedianPct']),
      pbVsSectorMedianPct: readDouble(json['pbVsSectorMedianPct']),
      relativeValuationTag: readStringOr(
        json['relativeValuationTag'],
        'UNREPORTED',
      ),
      roePct: readDouble(json['roePct']),
      netMarginPct: readDouble(json['netMarginPct']),
      revenueGrowthYoYPct: readDouble(json['revenueGrowthYoYPct']),
      netIncomeGrowthYoYPct: readDouble(json['netIncomeGrowthYoYPct']),
      liabilitiesToEquity: readDouble(json['liabilitiesToEquity']),
      marketCapPhp: readDouble(json['marketCapPhp']),
      freeFloatPct: readDouble(json['freeFloatPct']),
      trailingDividendYieldPct: readDouble(json['trailingDividendYieldPct']),
      reportingCurrency: readString(json['reportingCurrency']),
      relativeStrength63d: readDouble(json['relativeStrength63d']),
      weinsteinStage: readString(json['weinsteinStage']),
      rsi14: readDouble(json['rsi14']),
      volatilityContractionRatio: readDouble(
        json['volatilityContractionRatio'],
      ),
      chaikinMoneyFlow20d: readDouble(json['chaikinMoneyFlow20d']),
      upDownVolumeRatio20d: readDouble(json['upDownVolumeRatio20d']),
      beta252d: readDouble(json['beta252d']),
      maxDrawdown252dPct: readDouble(json['maxDrawdown252dPct']),
      insiderNetValue30dPhp: readDouble(json['insiderNetValue30dPhp']),
      insiderNetValue90dPhp: readDouble(json['insiderNetValue90dPhp']),
      insiderSignal: readStringOr(json['insiderSignal'], ''),
      foreignNet5dPhp: readDouble(json['foreignNet5dPhp']),
      foreignNet20dPhp: readDouble(json['foreignNet20dPhp']),
      foreignConsecutiveDays: readInt(json['foreignConsecutiveDays']),
      researchNoteCount: readInt(json['researchNoteCount']) ?? 0,
      latestNoteConviction: readString(json['latestNoteConviction']),
      trapFlags: readStringList(json['trapFlags']),
    );
  }
}

/// The whole screen for one session.
class ScreenerUniverseResponse {
  const ScreenerUniverseResponse({
    this.asOfDate,
    this.horizon = '',
    this.foreignFlowSource,
    this.availableDates = const <String>[],
    this.sectors = const <String>[],
    this.sectorMedians = const <SectorMedianComps>[],
    this.rows = const <ScreenerStockRow>[],
  });

  final String? asOfDate;
  final String horizon;

  /// Which upstream supplied the foreign-flow columns; null when it did not report.
  final String? foreignFlowSource;
  final List<String> availableDates;
  final List<String> sectors;
  final List<SectorMedianComps> sectorMedians;
  final List<ScreenerStockRow> rows;

  bool get isEmpty => rows.isEmpty;

  static ScreenerUniverseResponse fromJson(Map<String, Object?> json) {
    return ScreenerUniverseResponse(
      asOfDate: readString(json['asOfDate']),
      horizon: readStringOr(json['horizon'], ''),
      foreignFlowSource: readString(json['foreignFlowSource']),
      availableDates: readStringList(json['availableDates']),
      sectors: readStringList(json['sectors']),
      sectorMedians: readObjectList(
        json['sectorMedians'],
        SectorMedianComps.fromJson,
      ),
      rows: readObjectList(json['rows'], ScreenerStockRow.fromJson),
    );
  }
}
