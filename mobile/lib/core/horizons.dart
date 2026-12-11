/// The four books the desk prices, and the copy the terminal shows for each.
///
/// The labels mirror `frontend/src/lib/horizons.ts`, which in turn mirrors the
/// server's `HorizonProfile` mandates — the app must not invent a fifth horizon
/// or rename one, because a mismatched label would imply a different mandate.
library;

enum Horizon { day, week, month, year }

extension HorizonWire on Horizon {
  /// The value the API expects in `?horizon=` and returns in payloads.
  String get wire => name.toUpperCase();

  HorizonMeta get meta => horizonMeta[this]!;
}

/// Parses the wire value; anything unrecognised falls back to `WEEK`, the desk's
/// default book (the same default the controllers use).
Horizon horizonFromWire(Object? value) {
  final text = value?.toString().trim().toUpperCase();

  for (final horizon in Horizon.values) {
    if (horizon.wire == text) {
      return horizon;
    }
  }

  return Horizon.week;
}

class HorizonMeta {
  const HorizonMeta({
    required this.label,
    required this.mandate,
    required this.stance,
    required this.holding,
    required this.friendlyTab,
    required this.friendlyTitle,
    required this.friendlySummary,
  });

  /// Short word form, e.g. "Week".
  final String label;

  /// One-line mandate under the heading.
  final String mandate;

  /// The desk stance, e.g. "Swing long".
  final String stance;

  /// Holding-period phrasing, e.g. "1–3 weeks".
  final String holding;

  /// Simple-mode tab label, e.g. "Short-Term (1–3 Wks)".
  final String friendlyTab;

  /// Simple-mode heading in plain English.
  final String friendlyTitle;

  /// Simple-mode holding guidance without quant jargon.
  final String friendlySummary;
}

const Map<Horizon, HorizonMeta> horizonMeta = <Horizon, HorizonMeta>{
  Horizon.day: HorizonMeta(
    label: 'Day',
    mandate: 'Opening-range momentum inside the 09:30–15:35 PHT session. Plans are clamped to the PSE static band and flat by the closing auction.',
    stance: 'Intraday momentum',
    holding: 'same session',
    friendlyTab: 'Quick (Today)',
    friendlyTitle: 'Intraday names screened (same day)',
    friendlySummary: 'Entries and exits land on the same trading day. This is the fastest and riskiest horizon — the model only ever sizes money you can afford to lose.',
  ),
  Horizon.week: HorizonMeta(
    label: 'Week',
    mandate: 'VCP and Stage-2 momentum holds of one to three weeks, sized for fee drag and board-lot granularity.',
    stance: 'Swing long',
    holding: '1–3 weeks',
    friendlyTab: 'Short-Term (1–3 Wks)',
    friendlyTitle: 'Short-term names screened (1–3 weeks)',
    friendlySummary: 'Planned holding is about one to three weeks. The model looks for stocks in a steady uptrend that have paused briefly and are now turning back up.',
  ),
  Horizon.month: HorizonMeta(
    label: 'Month',
    mandate: 'Quality-and-value compounders with improving estimates, rebalanced monthly around PH macro and sector rotation.',
    stance: 'Core accumulation',
    holding: '1–3 months',
    friendlyTab: 'Medium (1–3 Mos)',
    friendlyTitle: 'Medium-term names screened (1–3 months)',
    friendlySummary: 'Planned holding is one to three months. The model favours solid, well-priced companies with improving prospects and a supportive Philippine backdrop.',
  ),
  Horizon.year: HorizonMeta(
    label: 'Year',
    mandate: 'Multi-year compounders bought in Weinstein Stage 2 with dividend support, reviewed each quarter rather than each close.',
    stance: 'Compound',
    holding: '12+ months',
    friendlyTab: 'Long-Term (1+ Yr)',
    friendlyTitle: 'Long-term names screened (1+ year)',
    friendlySummary: 'Planned holding is a year or more. The model looks for strong companies in long-term uptrends that also pay dividends, reviewed every quarter rather than every close.',
  ),
};
