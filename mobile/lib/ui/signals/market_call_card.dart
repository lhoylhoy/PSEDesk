import 'package:material_ui/material_ui.dart';

import '../../core/formatters.dart';
import '../../core/plain_advice.dart';
import '../../models/regime.dart';
import '../../models/signal_run.dart';
import '../desk_theme.dart';
import '../widgets/desk_widgets.dart';

/// The one call above the list: a traffic light, one instruction and one sentence.
///
/// The score, the plain reasons and the sectors money is moving into or out of sit
/// behind *Why this call*, because a reader who only wants "what do I do" should not
/// have to read a quant report first. Everything it prints comes from the server's
/// `directionForecast`; the app never computes a call of its own.
class MarketCallCard extends StatefulWidget {
  const MarketCallCard({super.key, this.regime, this.run});

  final RegimeSnapshot? regime;
  final SignalRun? run;

  @override
  State<MarketCallCard> createState() => _MarketCallCardState();
}

class _MarketCallCardState extends State<MarketCallCard> {
  bool _expanded = false;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final forecast = widget.regime?.directionForecast;
    final copy = describeMarketCall(forecast?.call);
    final tone = desk.tone(copy.tone);
    final sentence = (forecast?.actionSummary.isNotEmpty ?? false)
        ? forecast!.actionSummary
        : copy.instruction;
    final mood = describeMarketMood(widget.regime?.regime);

    return SectionCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Row(
            children: <Widget>[
              Container(
                width: 10,
                height: 10,
                decoration: BoxDecoration(color: tone, shape: BoxShape.circle),
              ),
              const SizedBox(width: 8),
              Text(
                copy.label.toUpperCase(),
                style: TextStyle(
                  fontSize: 11,
                  fontWeight: FontWeight.w700,
                  letterSpacing: 0.8,
                  color: tone,
                ),
              ),
              const Spacer(),
              if (widget.run != null)
                Text(
                  '${widget.run!.items.length} names · '
                  '${formatPercent(widget.run!.recommendedCashPct, digits: 0, signed: false)} cash',
                  style: TextStyle(fontSize: 11, color: desk.textFaint),
                ),
            ],
          ),
          const SizedBox(height: 10),
          Text(
            sentence,
            style: TextStyle(
              fontSize: 15,
              height: 1.45,
              fontWeight: FontWeight.w500,
              color: desk.textPrimary,
            ),
          ),
          const SizedBox(height: 8),
          Text(
            mood.headline,
            style: TextStyle(
              fontSize: 12,
              height: 1.45,
              color: desk.textSubtle,
            ),
          ),
          const SizedBox(height: 4),
          Text(
            describeCashAdvice(widget.run?.recommendedCashPct),
            style: TextStyle(fontSize: 12, height: 1.45, color: desk.textFaint),
          ),
          const SizedBox(height: 8),
          Align(
            alignment: Alignment.centerLeft,
            child: TextButton.icon(
              onPressed: () => setState(() => _expanded = !_expanded),
              icon: Icon(
                _expanded ? Icons.expand_less : Icons.expand_more,
                size: 18,
              ),
              label: Text(_expanded ? 'Hide why' : 'Why this call'),
              style: TextButton.styleFrom(foregroundColor: desk.info),
            ),
          ),
          if (_expanded) ..._buildExpanded(context, desk, forecast),
        ],
      ),
    );
  }

  List<Widget> _buildExpanded(
    BuildContext context,
    DeskColors desk,
    MarketDirectionForecast? forecast,
  ) {
    return <Widget>[
      const Divider(height: 20),
      if (forecast != null) ...<Widget>[
        Row(
          children: <Widget>[
            Expanded(
              child: DeskStat(
                label: 'Direction score',
                value:
                    '${forecast.bullishScore.toStringAsFixed(0)} / 100 · '
                    '${forecast.direction.toLowerCase()}',
                hint: '10 bearish · 50 neutral · 90 bullish',
              ),
            ),
            const SizedBox(width: 12),
            DeskStat(
              label: 'Confidence',
              value: forecast.confidence.toLowerCase(),
            ),
          ],
        ),
        if (forecast.reasons.isNotEmpty) ...<Widget>[
          const SizedBox(height: 12),
          _ChipList(
            title: 'The reasons',
            items: forecast.reasons,
            tone: DeskTone.neutral,
          ),
        ],
        if (forecast.leadingSectors.isNotEmpty) ...<Widget>[
          const SizedBox(height: 10),
          _ChipList(
            title: 'Money moving into',
            items: forecast.leadingSectors,
            tone: DeskTone.positive,
          ),
        ],
        if (forecast.laggingSectors.isNotEmpty) ...<Widget>[
          const SizedBox(height: 10),
          _ChipList(
            title: 'Money moving out of',
            items: forecast.laggingSectors,
            tone: DeskTone.negative,
          ),
        ],
      ] else
        Text(
          'The desk stored the tape but not a direction read for this session, '
          'so there is no call to explain. Nothing here is guessed.',
          style: TextStyle(fontSize: 12, height: 1.5, color: desk.textMuted),
        ),
      if (widget.regime != null) ...<Widget>[
        const SizedBox(height: 12),
        Text(
          'PSEi ${formatPrice(widget.regime!.pseiClose)} · '
          'SMA50 ${widget.regime!.sma50Status.toLowerCase()} · '
          'SMA200 ${widget.regime!.sma200Status.toLowerCase()} · '
          'foreign flow ${formatCompactPeso(widget.regime!.netForeignFlowPhp)}'
          '${widget.regime!.foreignFlowSource == null ? ' (unreported)' : ''}',
          style: TextStyle(fontSize: 11, height: 1.5, color: desk.textFaint),
        ),
      ],
    ];
  }
}

class _ChipList extends StatelessWidget {
  const _ChipList({
    required this.title,
    required this.items,
    required this.tone,
  });

  final String title;
  final List<String> items;
  final DeskTone tone;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: <Widget>[
        Text(
          title.toUpperCase(),
          style: TextStyle(
            fontSize: 10,
            fontWeight: FontWeight.w600,
            letterSpacing: 0.6,
            color: desk.textFaint,
          ),
        ),
        const SizedBox(height: 6),
        Wrap(
          spacing: 6,
          runSpacing: 6,
          children: <Widget>[
            for (final item in items) DeskPill(label: item, tone: tone),
          ],
        ),
      ],
    );
  }
}
