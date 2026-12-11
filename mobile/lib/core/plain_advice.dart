/// Plain-English copy for the desk's own codes.
///
/// Ported from the terminal's `lib/plainAdvice.ts` (the functions the Simple view
/// reads). The rule behind all of it: **the app never re-derives a verdict, a
/// call or a price** — it only translates a server code into a sentence and a
/// tone, so the phone can never disagree with the API.
library;

import 'formatters.dart';

/// The one semantic channel set the UI paints. Colour is always paired with a
/// word or a glyph, never used alone.
enum DeskTone { positive, caution, negative, info, neutral }

// ── Actionability verdict ────────────────────────────────────────────────────

class PlainVerdict {
  const PlainVerdict({
    required this.label,
    required this.explanation,
    required this.tone,
    required this.buyable,
  });

  final String label;
  final String explanation;
  final DeskTone tone;

  /// True for `TRADE` and `SMALL_SIZE`; `WATCH_ONLY` carries no sized position.
  final bool buyable;
}

const Map<String, PlainVerdict> _verdictCopy = <String, PlainVerdict>{
  'TRADE': PlainVerdict(
    label: 'Qualifies (Full)',
    explanation:
        'The setup clears the fee-adjusted edge test at the model’s full size.',
    tone: DeskTone.positive,
    buyable: true,
  ),
  'SMALL_SIZE': PlainVerdict(
    label: 'Qualifies (Half)',
    explanation: 'The setup clears the edge test at half size — the margin over fees is thinner.',
    tone: DeskTone.caution,
    buyable: true,
  ),
  'WATCH_ONLY': PlainVerdict(
    label: 'Watch Only',
    explanation: 'The reward does not clear broker fees at this price, so the model sizes it at zero.',
    tone: DeskTone.neutral,
    buyable: false,
  ),
};

PlainVerdict describePlainVerdict(String? verdict) {
  return _verdictCopy[verdict?.toUpperCase()] ?? _verdictCopy['WATCH_ONLY']!;
}

/// Plain-English downgrade explanation for a `WATCH_ONLY` row.
String describeWatchOnlyReason(String? verdict, String? verdictReason) {
  final reason = verdictReason?.trim();
  final fallback = describePlainVerdict(verdict).explanation;

  if (reason == null || reason.isEmpty) {
    return fallback;
  }

  final lower = reason.toLowerCase();
  if (lower.contains('cash-preservation')) {
    return 'Market breadth is too weak right now — staying in cash protects your capital.';
  }
  if (lower.contains('before llm conviction')) {
    return 'The setup did not clear the fee-adjusted edge hurdle on its own numbers.';
  }
  if (lower.contains('noise floor')) {
    return 'The estimated edge is too small to clear normal market noise after broker fees.';
  }
  if (lower.contains('non-positive')) {
    return fallback;
  }

  return reason;
}

// ── Market call ──────────────────────────────────────────────────────────────

class MarketCallCopy {
  const MarketCallCopy({
    required this.label,
    required this.instruction,
    required this.tone,
  });

  /// "Green light" / "Amber light" / "Red light".
  final String label;

  /// One-line instruction that matches the server's call.
  final String instruction;

  final DeskTone tone;
}

const Map<String, MarketCallCopy> _marketCallCopy = <String, MarketCallCopy>{
  'RIDE_THE_WAVE': MarketCallCopy(
    label: 'Green light',
    instruction: 'The model favours the strongest names on the list, sized in small pieces.',
    tone: DeskTone.positive,
  ),
  'BE_SELECTIVE': MarketCallCopy(
    label: 'Amber light',
    instruction:
        'Only the clearest setups qualify; the model keeps a cash cushion.',
    tone: DeskTone.caution,
  ),
  'STAY_IN_CASH': MarketCallCopy(
    label: 'Red light',
    instruction: 'The model stands in cash at this cash level.',
    tone: DeskTone.negative,
  ),
};

MarketCallCopy describeMarketCall(String? call) {
  return _marketCallCopy[call?.toUpperCase()] ??
      const MarketCallCopy(
        label: 'Reading the market',
        instruction: 'Wait for the desk to finish today’s read.',
        tone: DeskTone.neutral,
      );
}

// ── Entry timing ─────────────────────────────────────────────────────────────

class PlainEntryTiming {
  const PlainEntryTiming({
    required this.label,
    required this.detail,
    required this.tone,
    required this.wait,
  });

  final String label;
  final String detail;
  final DeskTone tone;

  /// True when the honest answer is "wait", so the UI never nudges a chase.
  final bool wait;
}

PlainEntryTiming describeEntryTiming(
  String? status, {
  double? idealBuyPrice,
  double? maxChasePrice,
}) {
  final band = idealBuyPrice != null && maxChasePrice != null
      ? '${formatPrice(idealBuyPrice)}–${formatPrice(maxChasePrice)}'
      : null;

  switch (status?.toUpperCase()) {
    case 'READY_NOW':
      return PlainEntryTiming(
        label: 'Inside the band',
        detail: band == null
            ? 'The price is inside the model’s entry band.'
            : 'The price is inside the model’s entry band ($band).',
        tone: DeskTone.positive,
        wait: false,
      );
    case 'NEAR_ENTRY':
      return PlainEntryTiming(
        label: 'Wait for the entry',
        detail: idealBuyPrice == null
            ? 'It is still below the ideal buy. Wait for it to settle into the zone.'
            : 'It is below the ideal buy of ${formatPrice(idealBuyPrice)}. Wait for it to settle into the zone.',
        tone: DeskTone.info,
        wait: true,
      );
    case 'EXTENDED_WAIT_PULLBACK':
      return PlainEntryTiming(
        label: 'Too late to chase',
        detail: maxChasePrice == null
            ? 'It already ran past the safe chase price. Wait for a pullback instead of chasing.'
            : 'It already ran past ${formatPrice(maxChasePrice)}. Wait for a pullback instead of chasing.',
        tone: DeskTone.caution,
        wait: true,
      );
    case 'BROKEN_BELOW_STOP':
      return const PlainEntryTiming(
        label: 'Setup is broken',
        detail: 'The price fell through the cut-loss. Skip it and wait for a fresh setup.',
        tone: DeskTone.negative,
        wait: true,
      );
    case 'WAIT_WATCH_ONLY':
      return const PlainEntryTiming(
        label: 'Watch only',
        detail: 'The model sizes no position here today. The name stays on the watch list.',
        tone: DeskTone.neutral,
        wait: true,
      );
    default:
      return const PlainEntryTiming(
        label: 'Check the plan',
        detail: 'Re-run the research to price today’s entry band.',
        tone: DeskTone.neutral,
        wait: true,
      );
  }
}

// ── Small readings ───────────────────────────────────────────────────────────

const Map<String, String> _driftCopy = <String, String>{
  'NEW': 'New pick',
  'HELD': 'Steady',
  'UPGRADED': 'Moved up',
  'DOWNGRADED': 'Moved down',
};

String describeDriftStatus(String? status) =>
    _driftCopy[status?.toUpperCase()] ?? 'Updated';

String describeTrapFlag(String flag) {
  switch (flag) {
    case 'SRO_DILUTION':
      return 'New shares from a rights offer may dilute the price';
    case 'TENDER_OFFER_PIN':
      return 'A tender offer may hold the price near the offer level';
    case 'TRADING_HALT_RISK':
      return 'Trading may be suspended';
    case 'FOO_PLACEMENT_OVERHANG':
      return 'New share offering may cap the price';
    case 'EX_DIVIDEND_DROP':
      return 'Recent cash dividend adjustment (a normal drop)';
    case 'GOVERNANCE_RISK':
      return 'A governance concern appeared in recent filings';
    case 'EARNINGS_REVERSAL':
      return 'Recent earnings turned weaker';
    case 'NONE':
      return 'No company-specific caution flagged';
    default:
      return flag.replaceAll('_', ' ').toLowerCase();
  }
}

String describeWinChance(double? winProbability, double? breakEvenWinRate) {
  if (winProbability == null || winProbability <= 0) {
    return 'No estimate stored for this run — re-run the advice to price it.';
  }

  final threshold = breakEvenWinRate ?? 0;
  if (winProbability >= threshold + 0.1) {
    return 'Good odds — clearly better than break-even after fees.';
  }
  if (winProbability >= threshold) {
    return 'Slight edge over break-even after fees.';
  }

  return 'Below break-even after fees — not worth the risk right now.';
}

String describeConviction(double? score) {
  if (score == null) {
    return 'Unrated';
  }
  if (score >= 80) {
    return 'Very high confidence';
  }
  if (score >= 70) {
    return 'High confidence';
  }
  if (score >= 60) {
    return 'Moderate confidence';
  }

  return 'Low confidence';
}

// ── Market mood ──────────────────────────────────────────────────────────────

class MarketMood {
  const MarketMood({
    required this.headline,
    required this.explanation,
    required this.tone,
  });

  final String headline;
  final String explanation;
  final DeskTone tone;
}

MarketMood describeMarketMood(String? regime) {
  switch (regime?.toUpperCase()) {
    case 'BULLISH':
      return const MarketMood(
        headline: 'Healthy tape — long setups work more often',
        explanation: 'The overall PSE index is trending up, which is the friendlier backdrop for long setups. The model still ranks every name and sizes each one on its own edge.',
        tone: DeskTone.positive,
      );
    case 'BEARISH':
      return const MarketMood(
        headline: 'Downtrend — the model stands in cash',
        explanation: 'The overall PSE index is trending down. Fewer setups clear their fees in a falling market, so the model keeps more cash and sizes smaller.',
        tone: DeskTone.negative,
      );
    default:
      return const MarketMood(
        headline: 'Mixed market — only the clearest setups qualify',
        explanation: 'The PSE index is not clearly trending either way, so only the strongest setups clear their fees and the model keeps cash aside.',
        tone: DeskTone.neutral,
      );
  }
}

String describeCashAdvice(double? recommendedCashPct) {
  if (recommendedCashPct == null) {
    return 'Run today’s advice to see how much cash the desk suggests keeping.';
  }
  if (recommendedCashPct >= 75) {
    return 'The model stays mostly in cash at this level; only the very best setups qualify.';
  }
  if (recommendedCashPct >= 50) {
    return 'The model keeps more than half of the account in cash and accepts few setups.';
  }
  if (recommendedCashPct >= 25) {
    return 'The model keeps a cash buffer while the stronger setups qualify.';
  }

  return 'The model deploys most of the account into the top setups, each with its cut-loss set.';
}
