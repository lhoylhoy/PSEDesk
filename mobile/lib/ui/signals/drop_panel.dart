import 'package:material_ui/material_ui.dart';

import '../../core/plain_advice.dart';
import '../../models/signal_run.dart';
import '../desk_theme.dart';
import '../widgets/desk_widgets.dart';

/// Why each name left yesterday's Top 10.
///
/// Every ticker gets exactly one category — `INVALIDATED`, `TARGET_HIT` or
/// `DISPLACED` — and the reason is a full sentence carrying the prices that
/// triggered it. This panel is the accountability half of the desk: a buy list
/// that forgets yesterday's exits is marketing, not research.
class DropPanel extends StatelessWidget {
  const DropPanel({super.key, required this.drops});

  final List<SignalDrop> drops;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    if (drops.isEmpty) {
      return const SizedBox.shrink();
    }

    return SectionCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Row(
            children: <Widget>[
              Icon(Icons.swap_vert, size: 18, color: desk.textSubtle),
              const SizedBox(width: 8),
              Text(
                'Dropped from yesterday',
                style: TextStyle(
                  fontSize: 14,
                  fontWeight: FontWeight.w600,
                  color: desk.textPrimary,
                ),
              ),
              const Spacer(),
              Text(
                '${drops.length}',
                style: TextStyle(fontSize: 12, color: desk.textFaint),
              ),
            ],
          ),
          const SizedBox(height: 10),
          for (var index = 0; index < drops.length; index++) ...<Widget>[
            if (index > 0) Divider(height: 18, color: desk.line),
            _DropRow(drop: drops[index]),
          ],
        ],
      ),
    );
  }
}

class _DropRow extends StatelessWidget {
  const _DropRow({required this.drop});

  final SignalDrop drop;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final tone = switch (drop.dropCategory) {
      'TARGET_HIT' => DeskTone.positive,
      'INVALIDATED' => DeskTone.negative,
      _ => DeskTone.neutral,
    };

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: <Widget>[
        Row(
          children: <Widget>[
            Expanded(
              child: Text(
                drop.companyName,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(
                  fontSize: 13,
                  fontWeight: FontWeight.w600,
                  color: desk.textPrimary,
                ),
              ),
            ),
            const SizedBox(width: 8),
            DeskPill(
              label: drop.dropCategory.replaceAll('_', ' ').toLowerCase(),
              tone: tone,
            ),
          ],
        ),
        const SizedBox(height: 4),
        Text(
          drop.previousRank == null
              ? drop.ticker
              : '${drop.ticker} · was rank ${drop.previousRank}',
          style: TextStyle(fontSize: 11, color: desk.textFaint),
        ),
        const SizedBox(height: 4),
        Text(
          drop.reason,
          style: TextStyle(fontSize: 12, height: 1.45, color: desk.textMuted),
        ),
      ],
    );
  }
}
