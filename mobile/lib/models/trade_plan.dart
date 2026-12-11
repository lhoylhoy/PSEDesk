import '../core/json_read.dart';

/// A disclosure headline from PSE Edge, with the server's classification.
class StockDisclosure {
  const StockDisclosure({
    required this.date,
    required this.headline,
    required this.category,
    this.source,
    this.trapFlag,
  });

  final String? date;
  final String headline;

  /// A `DisclosureCategory` wire value, e.g. `FORM_17Q`, `DIVIDEND`, `GENERAL`.
  final String category;
  final String? source;

  /// A `PseTrapFlag`; hard traps (`SRO_DILUTION`, `TENDER_OFFER_PIN`,
  /// `TRADING_HALT_RISK`) disqualify a pick server-side.
  final String? trapFlag;

  bool get isHardTrap => const <String>{
    'SRO_DILUTION',
    'TENDER_OFFER_PIN',
    'TRADING_HALT_RISK',
  }.contains(trapFlag);

  static StockDisclosure fromJson(Map<String, Object?> json) {
    return StockDisclosure(
      date: readString(json['date']),
      headline: readStringOr(json['headline'], 'Untitled filing'),
      category: readStringOr(json['category'], 'GENERAL'),
      source: readString(json['source']),
      trapFlag: readString(json['trapFlag']),
    );
  }
}

/// The four-step exit roadmap for one pick; every price is a tradeable PSE tick.
class WaveTradePlan {
  const WaveTradePlan({
    required this.idealBuyPrice,
    required this.cutLossPrice,
    required this.breakEvenStopPrice,
    required this.targetPrice,
    required this.maxChasePrice,
    required this.lockBreakEvenTriggerPrice,
    required this.trailWaveTriggerPrice,
    this.trailStopPrice,
    required this.entryStatus,
    this.maxHoldTradingDays,
  });

  final double idealBuyPrice;
  final double cutLossPrice;
  final double breakEvenStopPrice;
  final double targetPrice;
  final double maxChasePrice;
  final double lockBreakEvenTriggerPrice;
  final double trailWaveTriggerPrice;

  /// Tick-floored EMA20 when it protects a gain; null when no trail applies.
  final double? trailStopPrice;

  /// `READY_NOW`, `NEAR_ENTRY`, `EXTENDED_WAIT_PULLBACK`, `BROKEN_BELOW_STOP`,
  /// `WAIT_WATCH_ONLY`.
  final String entryStatus;
  final int? maxHoldTradingDays;

  static WaveTradePlan? fromJson(Object? value) {
    final json = readMap(value);
    if (json == null) {
      return null;
    }

    final idealBuy = readDouble(json['idealBuyPrice']);
    final cutLoss = readDouble(json['cutLossPrice']);
    final target = readDouble(json['targetPrice']);

    // A plan missing a leg cannot be rendered as a plan: drop it rather than
    // print three prices the desk never published.
    if (idealBuy == null || cutLoss == null || target == null) {
      return null;
    }

    return WaveTradePlan(
      idealBuyPrice: idealBuy,
      cutLossPrice: cutLoss,
      breakEvenStopPrice: readDoubleOr(json['breakEvenStopPrice'], idealBuy),
      targetPrice: target,
      maxChasePrice: readDoubleOr(json['maxChasePrice'], idealBuy),
      lockBreakEvenTriggerPrice: readDoubleOr(
        json['lockBreakEvenTriggerPrice'],
        idealBuy,
      ),
      trailWaveTriggerPrice: readDoubleOr(
        json['trailWaveTriggerPrice'],
        target,
      ),
      trailStopPrice: readDouble(json['trailStopPrice']),
      entryStatus: readStringOr(json['entryStatus'], 'UNKNOWN'),
      maxHoldTradingDays: readInt(json['maxHoldTradingDays']),
    );
  }
}

/// The server-computed order ticket. The app renders these figures verbatim and
/// never re-sizes an order: board lots, the fee-paid risk and the break-even tick
/// are all decided server-side.
class OrderTicket {
  const OrderTicket({
    required this.boardLotSize,
    required this.shares,
    required this.lots,
    required this.buyOutlayPhp,
    required this.netRiskPhp,
    required this.netRewardPhp,
    required this.breakEvenStopPrice,
    required this.riskBudgetPhp,
    required this.liquidityCapped,
    required this.warnings,
    this.effectiveRiskPct,
    this.riskGovernor,
    this.drawdownPct,
    this.edgeMultiplier,
    this.slippageRatePct,
    this.estimatedSlippagePhp,
    this.netRiskAfterSlippagePhp,
    this.netRewardAfterSlippagePhp,
    this.advParticipationPct,
    this.executionGuidance,
  });

  final int boardLotSize;
  final int shares;
  final int lots;
  final double buyOutlayPhp;
  final double netRiskPhp;
  final double netRewardPhp;
  final double breakEvenStopPrice;
  final double riskBudgetPhp;
  final bool liquidityCapped;
  final List<String> warnings;

  /// Risk percentage actually used after the governor's multipliers.
  final double? effectiveRiskPct;

  /// `NORMAL`, `DEFENSIVE`, `HALTED` or `BLOCKED`; `HALTED` funds no new risk.
  final String? riskGovernor;
  final double? drawdownPct;
  final double? edgeMultiplier;
  final double? slippageRatePct;
  final double? estimatedSlippagePhp;
  final double? netRiskAfterSlippagePhp;
  final double? netRewardAfterSlippagePhp;
  final double? advParticipationPct;
  final String? executionGuidance;

  static OrderTicket? fromJson(Object? value) {
    final json = readMap(value);
    if (json == null) {
      return null;
    }

    return OrderTicket(
      boardLotSize: readInt(json['boardLotSize']) ?? 0,
      shares: readInt(json['shares']) ?? 0,
      lots: readInt(json['lots']) ?? 0,
      buyOutlayPhp: readDoubleOr(json['buyOutlayPhp'], 0),
      netRiskPhp: readDoubleOr(json['netRiskPhp'], 0),
      netRewardPhp: readDoubleOr(json['netRewardPhp'], 0),
      breakEvenStopPrice: readDoubleOr(json['breakEvenStopPrice'], 0),
      riskBudgetPhp: readDoubleOr(json['riskBudgetPhp'], 0),
      liquidityCapped: readBool(json['liquidityCapped']),
      warnings: readStringList(json['warnings']),
      effectiveRiskPct: readDouble(json['effectiveRiskPct']),
      riskGovernor: readString(json['riskGovernor']),
      drawdownPct: readDouble(json['drawdownPct']),
      edgeMultiplier: readDouble(json['edgeMultiplier']),
      slippageRatePct: readDouble(json['slippageRatePct']),
      estimatedSlippagePhp: readDouble(json['estimatedSlippagePhp']),
      netRiskAfterSlippagePhp: readDouble(json['netRiskAfterSlippagePhp']),
      netRewardAfterSlippagePhp: readDouble(json['netRewardAfterSlippagePhp']),
      advParticipationPct: readDouble(json['advParticipationPct']),
      executionGuidance: readString(json['executionGuidance']),
    );
  }
}

/// Audit provenance for one run: which model priced the book and what it cost.
class ModelProvenance {
  const ModelProvenance({
    required this.engine,
    required this.model,
    required this.retryCount,
    required this.latencyMs,
    this.promptTokens,
    this.completionTokens,
    required this.schemaConstrained,
    required this.fastExtractionApplied,
  });

  final String engine;
  final String model;
  final int retryCount;
  final int latencyMs;
  final int? promptTokens;
  final int? completionTokens;
  final bool schemaConstrained;
  final bool fastExtractionApplied;

  static ModelProvenance? fromJson(Object? value) {
    final json = readMap(value);
    if (json == null) {
      return null;
    }

    return ModelProvenance(
      engine: readStringOr(json['engine'], 'unknown'),
      model: readStringOr(json['model'], 'unknown'),
      retryCount: readInt(json['retryCount']) ?? 0,
      latencyMs: readInt(json['latencyMs']) ?? 0,
      promptTokens: readInt(json['promptTokens']),
      completionTokens: readInt(json['completionTokens']),
      schemaConstrained: readBool(json['schemaConstrained']),
      fastExtractionApplied: readBool(json['fastExtractionApplied']),
    );
  }
}
