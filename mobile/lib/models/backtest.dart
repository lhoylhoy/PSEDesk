import '../core/json_read.dart';

/// What the horizon's own rules actually compounded on the real tape, fees paid:
/// `GET /api/signals/backtest`.
///
/// The replay is causal walk-forward with one position at a time, 1% risk, board lots and
/// the full round-trip fee, so the curve is what the rules would have done — not a fit.
/// One simulated round trip.
class BacktestTrade {
  const BacktestTrade({
    required this.ticker,
    this.entryDate = '',
    this.entryPrice,
    this.exitDate = '',
    this.exitPrice,
    this.shares = 0,
    this.netPnlPhp,
    this.netR,
    this.exitReason = '',
    this.barsHeld = 0,
    this.slippagePhp,
  });

  final String ticker;
  final String entryDate;
  final double? entryPrice;
  final String exitDate;
  final double? exitPrice;
  final int shares;
  final double? netPnlPhp;
  final double? netR;

  /// `STOP`, `TARGET`, `TIME`, or the ladder exits `BREAKEVEN` / `TRAIL_EMA20`.
  final String exitReason;
  final int barsHeld;

  /// Tick-spread and impact paid on both legs; already inside [netPnlPhp].
  final double? slippagePhp;

  static BacktestTrade fromJson(Map<String, Object?> json) {
    return BacktestTrade(
      ticker: readStringOr(json['ticker'], '—'),
      entryDate: readStringOr(json['entryDate'], ''),
      entryPrice: readDouble(json['entryPrice']),
      exitDate: readStringOr(json['exitDate'], ''),
      exitPrice: readDouble(json['exitPrice']),
      shares: readInt(json['shares']) ?? 0,
      netPnlPhp: readDouble(json['netPnlPhp']),
      netR: readDouble(json['netR']),
      exitReason: readStringOr(json['exitReason'], ''),
      barsHeld: readInt(json['barsHeld']) ?? 0,
      slippagePhp: readDouble(json['slippagePhp']),
    );
  }
}

/// One session of the replayed curve.
class BacktestEquityPoint {
  const BacktestEquityPoint({
    required this.date,
    this.equityPhp,
    this.drawdownPct,
    this.benchmarkEquityPhp,
  });

  final String date;
  final double? equityPhp;
  final double? drawdownPct;

  /// The same starting capital held in the index from the first replay session.
  final double? benchmarkEquityPhp;

  static BacktestEquityPoint fromJson(Map<String, Object?> json) {
    return BacktestEquityPoint(
      date: readStringOr(json['date'], ''),
      equityPhp: readDouble(json['equityPhp']),
      drawdownPct: readDouble(json['drawdownPct']),
      benchmarkEquityPhp: readDouble(json['benchmarkEquityPhp']),
    );
  }
}

/// One book's replay.
class BacktestResult {
  const BacktestResult({
    required this.horizon,
    this.startDate = '',
    this.endDate = '',
    this.startingCapitalPhp,
    this.endingEquityPhp,
    this.netReturnPct,
    this.maxDrawdownPct,
    this.totalTrades = 0,
    this.winRate,
    this.expectancyR,
    this.profitFactor,
    this.totalFeesPaidPhp,
    this.sessionsEvaluated = 0,
    this.equityCurve = const <BacktestEquityPoint>[],
    this.trades = const <BacktestTrade>[],
    this.benchmarkReturnPct,
    this.excessReturnPct,
    this.cagrPct,
    this.annualizedSharpeRatio,
    this.calmarRatio,
    this.totalSlippagePhp,
    this.netReturnAfterSlippagePct,
  });

  final String horizon;
  final String startDate;
  final String endDate;
  final double? startingCapitalPhp;
  final double? endingEquityPhp;
  final double? netReturnPct;
  final double? maxDrawdownPct;
  final int totalTrades;
  final double? winRate;
  final double? expectancyR;
  final double? profitFactor;
  final double? totalFeesPaidPhp;
  final int sessionsEvaluated;
  final List<BacktestEquityPoint> equityCurve;
  final List<BacktestTrade> trades;

  /// Return of buying and holding the index over the same window, in percent.
  final double? benchmarkReturnPct;

  /// Slippage-adjusted net return minus the index's — the desk pays friction, the index does not.
  final double? excessReturnPct;
  final double? cagrPct;

  /// Annualised Sharpe of the daily curve returns (risk-free 0); null under 20 sessions.
  final double? annualizedSharpeRatio;

  /// CAGR divided by max drawdown; null when the replay never drew down.
  final double? calmarRatio;
  final double? totalSlippagePhp;
  final double? netReturnAfterSlippagePct;

  /// True when no session could be replayed, which is different from flat performance.
  bool get isEmpty => sessionsEvaluated == 0;

  static BacktestResult fromJson(Map<String, Object?> json) {
    return BacktestResult(
      horizon: readStringOr(json['horizon'], ''),
      startDate: readStringOr(json['startDate'], ''),
      endDate: readStringOr(json['endDate'], ''),
      startingCapitalPhp: readDouble(json['startingCapitalPhp']),
      endingEquityPhp: readDouble(json['endingEquityPhp']),
      netReturnPct: readDouble(json['netReturnPct']),
      maxDrawdownPct: readDouble(json['maxDrawdownPct']),
      totalTrades: readInt(json['totalTrades']) ?? 0,
      winRate: readDouble(json['winRate']),
      expectancyR: readDouble(json['expectancyR']),
      profitFactor: readDouble(json['profitFactor']),
      totalFeesPaidPhp: readDouble(json['totalFeesPaidPhp']),
      sessionsEvaluated: readInt(json['sessionsEvaluated']) ?? 0,
      equityCurve: readObjectList(
        json['equityCurve'],
        BacktestEquityPoint.fromJson,
      ),
      trades: readObjectList(json['trades'], BacktestTrade.fromJson),
      benchmarkReturnPct: readDouble(json['benchmarkReturnPct']),
      excessReturnPct: readDouble(json['excessReturnPct']),
      cagrPct: readDouble(json['cagrPct']),
      annualizedSharpeRatio: readDouble(json['annualizedSharpeRatio']),
      calmarRatio: readDouble(json['calmarRatio']),
      totalSlippagePhp: readDouble(json['totalSlippagePhp']),
      netReturnAfterSlippagePct: readDouble(
        json['netReturnAfterSlippagePct'],
      ),
    );
  }
}
