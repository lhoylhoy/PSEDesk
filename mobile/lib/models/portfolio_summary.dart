import '../core/json_read.dart';

/// Capital configuration and cash ledger of the desk's single account:
/// `GET /api/portfolio`. Every limit here is server-owned and clamped on write, so the app
/// prints them as facts rather than offering an editor.
class PortfolioAccount {
  const PortfolioAccount({
    this.startingCapitalPhp,
    this.cashBalancePhp,
    this.maxRiskPerTradePct,
    this.smallSizeRiskMultiplier,
    this.maxPositionPct,
    this.maxPortfolioHeatPct,
    this.updatedAtUtc,
    this.peakEquityPhp,
    this.maxSectorExposurePct,
    this.maxPositionsPerSector,
    this.softDrawdownThresholdPct,
    this.hardDrawdownThresholdPct,
    this.targetAnnualVolPct,
  });

  final double? startingCapitalPhp;
  final double? cashBalancePhp;
  final double? maxRiskPerTradePct;
  final double? smallSizeRiskMultiplier;
  final double? maxPositionPct;
  final double? maxPortfolioHeatPct;
  final String? updatedAtUtc;

  /// High-water mark of the book; null until the first mark-to-market.
  final double? peakEquityPhp;
  final double? maxSectorExposurePct;
  final int? maxPositionsPerSector;

  /// Drawdown at which new risk is halved.
  final double? softDrawdownThresholdPct;

  /// Drawdown at which the desk stops funding new risk.
  final double? hardDrawdownThresholdPct;
  final double? targetAnnualVolPct;

  static PortfolioAccount fromJson(Map<String, Object?>? json) {
    if (json == null) {
      return const PortfolioAccount();
    }

    return PortfolioAccount(
      startingCapitalPhp: readDouble(json['startingCapitalPhp']),
      cashBalancePhp: readDouble(json['cashBalancePhp']),
      maxRiskPerTradePct: readDouble(json['maxRiskPerTradePct']),
      smallSizeRiskMultiplier: readDouble(json['smallSizeRiskMultiplier']),
      maxPositionPct: readDouble(json['maxPositionPct']),
      maxPortfolioHeatPct: readDouble(json['maxPortfolioHeatPct']),
      updatedAtUtc: readString(json['updatedAtUtc']),
      peakEquityPhp: readDouble(json['peakEquityPhp']),
      maxSectorExposurePct: readDouble(json['maxSectorExposurePct']),
      maxPositionsPerSector: readInt(json['maxPositionsPerSector']),
      softDrawdownThresholdPct: readDouble(
        json['softDrawdownThresholdPct'],
      ),
      hardDrawdownThresholdPct: readDouble(
        json['hardDrawdownThresholdPct'],
      ),
      targetAnnualVolPct: readDouble(json['targetAnnualVolPct']),
    );
  }
}

/// Exposure of one PSE sector against its caps, for the book's gauges.
class SectorExposure {
  const SectorExposure({
    required this.sector,
    this.exposurePct,
    this.positionCount = 0,
    this.maxSectorExposurePct,
    this.maxPositionsPerSector,
  });

  final String sector;
  final double? exposurePct;
  final int positionCount;
  final double? maxSectorExposurePct;
  final int? maxPositionsPerSector;

  /// Share of the sector cap already used, clamped to [0, 1] for the bar.
  double? get capUsed {
    final cap = maxSectorExposurePct;
    final used = exposurePct;
    if (cap == null || used == null || cap <= 0) {
      return null;
    }

    return (used / cap).clamp(0.0, 1.0);
  }

  static SectorExposure fromJson(Map<String, Object?> json) {
    return SectorExposure(
      sector: readStringOr(json['sector'], '—'),
      exposurePct: readDouble(json['exposurePct']),
      positionCount: readInt(json['positionCount']) ?? 0,
      maxSectorExposurePct: readDouble(json['maxSectorExposurePct']),
      maxPositionsPerSector: readInt(json['maxPositionsPerSector']),
    );
  }
}

/// One open blotter position marked to the latest stored session, every peso fee-paid.
class OpenPosition {
  const OpenPosition({
    required this.id,
    required this.ticker,
    this.companyName = '',
    this.sector = '',
    this.horizon = '',
    this.edgeVerdict = '',
    this.openedDate = '',
    this.shares = 0,
    this.entryPrice,
    this.initialStopLoss,
    this.currentStopLoss,
    this.targetPrice,
    this.buyCostPhp,
    this.initialNetRiskPhp,
    this.lastPrice,
    this.ema20,
    this.unrealizedNetPnlPhp,
    this.unrealizedNetR,
    this.breakEvenStopPrice,
    this.action = '',
    this.actionNote = '',
    this.sessionsHeld = 0,
    this.pyramidCount = 0,
    this.recommendedTrimShares = 0,
  });

  final int id;
  final String ticker;
  final String companyName;
  final String sector;
  final String horizon;
  final String edgeVerdict;
  final String openedDate;
  final int shares;
  final double? entryPrice;
  final double? initialStopLoss;
  final double? currentStopLoss;
  final double? targetPrice;
  final double? buyCostPhp;
  final double? initialNetRiskPhp;
  final double? lastPrice;
  final double? ema20;
  final double? unrealizedNetPnlPhp;
  final double? unrealizedNetR;
  final double? breakEvenStopPrice;

  /// `HOLD`, `STOP_BREACHED`, `TARGET_REACHED`, `MOVE_STOP_TO_BREAKEVEN`, `TRAIL_STOP_*`.
  final String action;
  final String actionNote;
  final int sessionsHeld;

  /// Legal pyramid adds already taken into this position (0, 1 or 2).
  final int pyramidCount;

  /// Largest legal half-trim in whole board lots; 0 when no legal trim exists.
  final int recommendedTrimShares;

  /// True when the server says this position needs the reader's attention today.
  bool get needsAttention => action != '' && action != 'HOLD';

  static OpenPosition fromJson(Map<String, Object?> json) {
    return OpenPosition(
      id: readInt(json['id']) ?? 0,
      ticker: readStringOr(json['ticker'], '—'),
      companyName: readStringOr(json['companyName'], 'Unnamed listing'),
      sector: readStringOr(json['sector'], ''),
      horizon: readStringOr(json['horizon'], ''),
      edgeVerdict: readStringOr(json['edgeVerdict'], ''),
      openedDate: readStringOr(json['openedDate'], ''),
      shares: readInt(json['shares']) ?? 0,
      entryPrice: readDouble(json['entryPrice']),
      initialStopLoss: readDouble(json['initialStopLoss']),
      currentStopLoss: readDouble(json['currentStopLoss']),
      targetPrice: readDouble(json['targetPrice']),
      buyCostPhp: readDouble(json['buyCostPhp']),
      initialNetRiskPhp: readDouble(json['initialNetRiskPhp']),
      lastPrice: readDouble(json['lastPrice']),
      ema20: readDouble(json['ema20']),
      unrealizedNetPnlPhp: readDouble(json['unrealizedNetPnlPhp']),
      unrealizedNetR: readDouble(json['unrealizedNetR']),
      breakEvenStopPrice: readDouble(json['breakEvenStopPrice']),
      action: readStringOr(json['action'], ''),
      actionNote: readStringOr(json['actionNote'], ''),
      sessionsHeld: readInt(json['sessionsHeld']) ?? 0,
      pyramidCount: readInt(json['pyramidCount']) ?? 0,
      recommendedTrimShares: readInt(json['recommendedTrimShares']) ?? 0,
    );
  }
}

/// One settled trade in the closed ledger.
class ClosedTrade {
  const ClosedTrade({
    required this.id,
    required this.ticker,
    this.companyName = '',
    this.horizon = '',
    this.openedDate = '',
    this.closedDate,
    this.shares = 0,
    this.entryPrice,
    this.exitPrice,
    this.sellProceedsPhp,
    this.realizedNetPnlPhp,
    this.realizedNetR,
    this.notes = '',
  });

  final int id;
  final String ticker;
  final String companyName;
  final String horizon;
  final String openedDate;
  final String? closedDate;
  final int shares;
  final double? entryPrice;
  final double? exitPrice;
  final double? sellProceedsPhp;
  final double? realizedNetPnlPhp;
  final double? realizedNetR;
  final String notes;

  static ClosedTrade fromJson(Map<String, Object?> json) {
    return ClosedTrade(
      id: readInt(json['id']) ?? 0,
      ticker: readStringOr(json['ticker'], '—'),
      companyName: readStringOr(json['companyName'], 'Unnamed listing'),
      horizon: readStringOr(json['horizon'], ''),
      openedDate: readStringOr(json['openedDate'], ''),
      closedDate: readString(json['closedDate']),
      shares: readInt(json['shares']) ?? 0,
      entryPrice: readDouble(json['entryPrice']),
      exitPrice: readDouble(json['exitPrice']),
      sellProceedsPhp: readDouble(json['sellProceedsPhp']),
      realizedNetPnlPhp: readDouble(json['realizedNetPnlPhp']),
      realizedNetR: readDouble(json['realizedNetR']),
      notes: readStringOr(json['notes'], ''),
    );
  }
}

/// One session of the settled book's equity, for the curve.
class PortfolioEquityPoint {
  const PortfolioEquityPoint({
    required this.date,
    this.equityPhp,
    this.drawdownPct,
  });

  final String date;
  final double? equityPhp;
  final double? drawdownPct;

  static PortfolioEquityPoint fromJson(Map<String, Object?> json) {
    return PortfolioEquityPoint(
      date: readStringOr(json['date'], ''),
      equityPhp: readDouble(json['equityPhp']),
      drawdownPct: readDouble(json['drawdownPct']),
    );
  }
}

/// The whole book: settings, mark-to-market, heat, drawdown posture and exit alerts.
class PortfolioSummary {
  const PortfolioSummary({
    this.account = const PortfolioAccount(),
    this.totalEquityPhp,
    this.investedCapitalPhp,
    this.unrealizedNetPnlPhp,
    this.realizedNetPnlPhp,
    this.openRiskPhp,
    this.openHeatPct,
    this.openPositions = 0,
    this.closedTrades = 0,
    this.winRate,
    this.positions = const <OpenPosition>[],
    this.closed = const <ClosedTrade>[],
    this.realizedEquityCurve = const <PortfolioEquityPoint>[],
    this.alerts = const <String>[],
    this.drawdownPct,
    this.peakEquityPhp,
    this.riskPosture = 'NORMAL',
    this.sectorExposure,
    this.expectancyR,
    this.profitFactor,
    this.payoffRatio,
  });

  final PortfolioAccount account;
  final double? totalEquityPhp;
  final double? investedCapitalPhp;
  final double? unrealizedNetPnlPhp;
  final double? realizedNetPnlPhp;
  final double? openRiskPhp;
  final double? openHeatPct;
  final int openPositions;
  final int closedTrades;
  final double? winRate;
  final List<OpenPosition> positions;
  final List<ClosedTrade> closed;
  final List<PortfolioEquityPoint> realizedEquityCurve;

  /// Server-written exit alerts for this session; empty means nothing breached.
  final List<String> alerts;

  /// Current drawdown from the equity high-water mark, as a positive percentage.
  final double? drawdownPct;
  final double? peakEquityPhp;

  /// `NORMAL`, `DEFENSIVE` or `HALTED` — the desk's own risk posture from the drawdown.
  final String riskPosture;

  /// Per-sector exposure gauges; null on a book with no open positions.
  final List<SectorExposure>? sectorExposure;

  /// Average realized R per settled trade — the edge's per-trade pulse.
  final double? expectancyR;

  /// Gross winning R divided by gross losing R; 0 without closed trades.
  final double? profitFactor;

  /// Average winner R divided by average loser R; null until both sides exist.
  final double? payoffRatio;

  /// True when the book has never been traded, which is different from being flat today.
  bool get isUntouched => positions.isEmpty && closedTrades == 0;

  static PortfolioSummary fromJson(Map<String, Object?> json) {
    final exposure = json['sectorExposure'];

    return PortfolioSummary(
      account: PortfolioAccount.fromJson(readMap(json['account'])),
      totalEquityPhp: readDouble(json['totalEquityPhp']),
      investedCapitalPhp: readDouble(json['investedCapitalPhp']),
      unrealizedNetPnlPhp: readDouble(json['unrealizedNetPnlPhp']),
      realizedNetPnlPhp: readDouble(json['realizedNetPnlPhp']),
      openRiskPhp: readDouble(json['openRiskPhp']),
      openHeatPct: readDouble(json['openHeatPct']),
      openPositions: readInt(json['openPositions']) ?? 0,
      closedTrades: readInt(json['closedTrades']) ?? 0,
      winRate: readDouble(json['winRate']),
      positions: readObjectList(json['positions'], OpenPosition.fromJson),
      closed: readObjectList(json['closed'], ClosedTrade.fromJson),
      realizedEquityCurve: readObjectList(
        json['realizedEquityCurve'],
        PortfolioEquityPoint.fromJson,
      ),
      alerts: readStringList(json['alerts']),
      drawdownPct: readDouble(json['drawdownPct']),
      peakEquityPhp: readDouble(json['peakEquityPhp']),
      riskPosture: readStringOr(json['riskPosture'], 'NORMAL'),
      sectorExposure: exposure == null
          ? null
          : readObjectList(exposure, SectorExposure.fromJson),
      expectancyR: readDouble(json['expectancyR']),
      profitFactor: readDouble(json['profitFactor']),
      payoffRatio: readDouble(json['payoffRatio']),
    );
  }
}
