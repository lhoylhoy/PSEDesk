import '../../core/formatters.dart';
import '../../core/plain_advice.dart';
import '../../models/signal_item.dart';
import '../../models/signal_run.dart';

/// The one collapsed line per signal on the list.
///
/// It composes copy that already exists — the verdict label, the three tick-valid
/// prices, the server's own entry status and the calibrated odds — so a row can
/// never disagree with the sheet that opens beneath it.
class PlainSignalRow {
  const PlainSignalRow({
    required this.verdictLabel,
    required this.headline,
    required this.subline,
    required this.entryChip,
    required this.closePriceLabel,
    required this.changePctLabel,
    required this.tone,
  });

  final String verdictLabel;

  /// The three prices in the order a reader uses them.
  final String headline;

  /// Where the mark sits versus the plan's own band, or why it cannot be funded.
  final String subline;

  /// Shown only when the server says the price is already inside the band.
  final String? entryChip;

  /// The session close, or null when unreported.
  final String? closePriceLabel;

  /// A direction-glyphed session change, or null when unreported.
  final String? changePctLabel;

  final DeskTone tone;
}

PlainSignalRow describeSignalRow(SignalItem item) {
  final verdict = describePlainVerdict(item.edgeVerdict);
  final plan = item.wavePlan;
  final timing = plan == null
      ? null
      : describeEntryTiming(
          plan.entryStatus,
          idealBuyPrice: plan.idealBuyPrice,
          maxChasePrice: plan.maxChasePrice,
        );
  final rawClose = item.metrics?.closePrice;
  final hasClose = rawClose != null && rawClose.isFinite && rawClose > 0;
  final rawChange = item.metrics?.changePct;
  final hasChange = hasClose && rawChange != null && rawChange.isFinite;

  return PlainSignalRow(
    verdictLabel: verdict.label,
    headline:
        'Buy ${formatPrice(item.entryPrice)} · Target ${formatPrice(item.targetPrice)} '
        '· Cut-loss ${formatPrice(item.stopLoss)}',
    subline: verdict.buyable
        ? timing?.detail ??
              describeWinChance(item.winProbability, item.breakEvenWinRate)
        : describeWatchOnlyReason(item.edgeVerdict, item.verdictReason),
    entryChip: verdict.buyable && timing != null && !timing.wait
        ? timing.label
        : null,
    closePriceLabel: hasClose ? formatPrice(rawClose) : null,
    changePctLabel: hasChange ? formatDeltaPercent(rawChange, digits: 2) : null,
    tone: verdict.tone,
  );
}

/// One sentence under the list header answering "so what do I do now?".
///
/// It only ever points at something on the screen, and it never turns an empty
/// session into a nudge to trade: "nothing cleared" is a complete answer.
String describeNextStep({
  required int buyableCount,
  required int watchOnlyCount,
}) {
  if (buyableCount > 0) {
    return 'Next: open a name below to read its whole plan. This app is a reader — log orders in your broker, not here.';
  }

  if (watchOnlyCount > 0) {
    return 'Next: nothing is buyable today. The list below shows what the desk is tracking, and why it is waiting.';
  }

  return 'Next: nothing cleared the screen today, so there is nothing to open. The screen runs again after the next close.';
}

/// The desk's graded record in one honest line. Never hides an empty ledger.
String describeTrustPulse(TrustPulse? pulse) {
  if (pulse == null) {
    return 'The desk’s own report card could not be read right now.';
  }

  if (pulse.resolvedCount <= 0) {
    return 'No graded picks yet for this horizon — every call is tracked automatically from here.';
  }

  final winRate =
      '${formatPercent(pulse.winRate * 100, digits: 0, signed: false)} reached target';
  final expectancy = formatR(pulse.expectancyR);
  final sample = pulse.isCalibrated ? '' : ' (small sample so far)';

  return '${pulse.resolvedCount} of ${pulse.totalPicks} picks graded · $winRate · '
      '$expectancy average · profit factor ${pulse.profitFactor.toStringAsFixed(2)}$sample.';
}
