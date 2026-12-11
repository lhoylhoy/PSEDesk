import 'package:material_ui/material_ui.dart';

import '../../core/formatters.dart';
import '../../core/plain_advice.dart';
import '../../models/signal_item.dart';
import '../desk_theme.dart';
import '../widgets/desk_widgets.dart';
import 'signal_row_copy.dart';

/// One ranked name, collapsed to the five things a reader acts on: which company,
/// whether it qualifies, the three prices, where the mark sits and the session
/// close. Tapping opens the whole plan — the list itself never expands in place,
/// so it stays a list.
class SignalCard extends StatelessWidget {
  const SignalCard({super.key, required this.item, required this.onTap});

  final SignalItem item;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final row = describeSignalRow(item);
    final verdict = describePlainVerdict(item.edgeVerdict);

    return Semantics(
      button: true,
      label:
          '${item.companyName}, rank ${item.rank}, ${row.verdictLabel}. ${row.headline}.',
      child: SectionCard(
        padding: EdgeInsets.zero,
        child: InkWell(
          onTap: onTap,
          borderRadius: BorderRadius.circular(14),
          child: Padding(
            padding: const EdgeInsets.fromLTRB(14, 12, 12, 12),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: <Widget>[
                Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: <Widget>[
                    SizedBox(
                      width: 24,
                      child: Text(
                        '${item.rank}',
                        style: TextStyle(
                          fontSize: 15,
                          fontWeight: FontWeight.w600,
                          color: desk.textFaint,
                          fontFeatures: const <FontFeature>[
                            FontFeature.tabularFigures(),
                          ],
                        ),
                      ),
                    ),
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: <Widget>[
                          Text(
                            item.companyName,
                            maxLines: 2,
                            overflow: TextOverflow.ellipsis,
                            style: TextStyle(
                              fontSize: 15,
                              fontWeight: FontWeight.w600,
                              height: 1.25,
                              color: desk.textPrimary,
                            ),
                          ),
                          const SizedBox(height: 4),
                          Text(
                            item.sector.isEmpty
                                ? item.ticker
                                : '${item.ticker} · ${item.sector}',
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: TextStyle(
                              fontSize: 11,
                              color: desk.textFaint,
                            ),
                          ),
                        ],
                      ),
                    ),
                    const SizedBox(width: 8),
                    Column(
                      crossAxisAlignment: CrossAxisAlignment.end,
                      children: <Widget>[
                        DeskPill(label: row.verdictLabel, tone: row.tone),
                        if (item.driftStatus != 'HELD') ...<Widget>[
                          const SizedBox(height: 4),
                          Text(
                            describeDriftStatus(item.driftStatus),
                            style: TextStyle(
                              fontSize: 10,
                              color: desk.textFaint,
                            ),
                          ),
                        ],
                      ],
                    ),
                  ],
                ),
                const SizedBox(height: 10),
                Text(
                  row.headline,
                  style: TextStyle(
                    fontSize: 13,
                    fontWeight: FontWeight.w500,
                    height: 1.4,
                    color: desk.textMuted,
                    fontFeatures: const <FontFeature>[
                      FontFeature.tabularFigures(),
                    ],
                  ),
                ),
                const SizedBox(height: 6),
                Text(
                  row.subline,
                  style: TextStyle(
                    fontSize: 12,
                    height: 1.45,
                    color: desk.textSubtle,
                  ),
                ),
                const SizedBox(height: 10),
                Wrap(
                  spacing: 6,
                  runSpacing: 6,
                  crossAxisAlignment: WrapCrossAlignment.center,
                  children: <Widget>[
                    if (row.entryChip != null)
                      DeskPill(label: row.entryChip!, tone: DeskTone.positive),
                    if (item.winProbability != null)
                      DeskPill(
                        label:
                            '${formatPercent(item.winProbability! * 100, digits: 0, signed: false)} chance',
                        tone: DeskTone.info,
                      ),
                    if (item.netRiskRewardRatio != null)
                      DeskPill(
                        label:
                            '${formatRatio(item.netRiskRewardRatio)} after fees',
                        tone: DeskTone.neutral,
                      ),
                    if (item.trapFlags.isNotEmpty)
                      DeskPill(
                        label: describeTrapFlag(item.trapFlags.first),
                        tone: DeskTone.caution,
                        icon: Icons.warning_amber_rounded,
                      ),
                  ],
                ),
                const SizedBox(height: 10),
                Row(
                  children: <Widget>[
                    if (row.closePriceLabel != null) ...<Widget>[
                      Text(
                        row.closePriceLabel!,
                        style: TextStyle(
                          fontSize: 12,
                          color: desk.textMuted,
                          fontFeatures: const <FontFeature>[
                            FontFeature.tabularFigures(),
                          ],
                        ),
                      ),
                      if (row.changePctLabel != null) ...<Widget>[
                        const SizedBox(width: 6),
                        Text(
                          row.changePctLabel!,
                          style: TextStyle(
                            fontSize: 12,
                            fontWeight: FontWeight.w600,
                            color: (item.metrics?.changePct ?? 0) >= 0
                                ? desk.positive
                                : desk.negative,
                          ),
                        ),
                      ],
                    ],
                    const Spacer(),
                    Text(
                      'Read the plan',
                      style: TextStyle(
                        fontSize: 12,
                        fontWeight: FontWeight.w600,
                        color: desk.info,
                      ),
                    ),
                    Icon(Icons.chevron_right, size: 16, color: desk.info),
                  ],
                ),
                if (verdict.buyable && item.outcomeStatus != 'OPEN')
                  Padding(
                    padding: const EdgeInsets.only(top: 8),
                    child: Text(
                      'Graded: ${item.outcomeStatus.replaceAll('_', ' ').toLowerCase()} '
                      '${formatR(item.realizedNetR)}',
                      style: TextStyle(fontSize: 11, color: desk.textFaint),
                    ),
                  ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
