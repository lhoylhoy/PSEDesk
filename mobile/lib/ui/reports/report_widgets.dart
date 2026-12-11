import 'package:material_ui/material_ui.dart';

import '../../core/formatters.dart';
import '../../core/horizons.dart';
import '../../core/plain_advice.dart';
import '../../data/desk_api_exception.dart';
import '../desk_theme.dart';
import '../widgets/desk_widgets.dart';

/// One report screen: fetch, explain the failure, print the payload, allow a re-read.
///
/// Every dashboard in `lib/ui/reports/` is a list of widgets over one typed payload, so the
/// loading, offline, retry and pull-to-refresh behaviour is written once. Nothing here writes
/// to the desk: a re-read is a `GET`, which is what keeps a stray tap from buying a model call.
class ReportPage<T> extends StatefulWidget {
  const ReportPage({
    super.key,
    required this.title,
    required this.load,
    required this.buildBody,
    this.subtitle,
    this.header,
    this.embedded = false,
  });

  final String title;
  final String? subtitle;

  /// When true the page renders only its body, for a screen that already owns a scaffold.
  final bool embedded;

  /// Fired on open and on pull-to-refresh. The page owns no cache: the desk is the truth.
  final Future<T> Function() load;

  /// The payload rendered as a list of cards, in reading order.
  final List<Widget> Function(BuildContext context, T value) buildBody;

  /// Extra chrome under the title — a horizon selector, a ticker field, a filter.
  final Widget? header;

  @override
  State<ReportPage<T>> createState() => _ReportPageState<T>();
}

class _ReportPageState<T> extends State<ReportPage<T>> {
  late Future<T> _future;
  DateTime? _readAt;

  @override
  void initState() {
    super.initState();
    _future = _read();
  }

  Future<T> _read() {
    final future = widget.load();
    future.then((_) {
      if (mounted) {
        setState(() => _readAt = DateTime.now());
      }
    }, onError: (Object _) {});
    return future;
  }

  Future<void> _refresh() async {
    final future = _read();
    setState(() => _future = future);
    await future.then<void>((_) {}, onError: (Object _) {});
  }

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    final content = RefreshIndicator(
      onRefresh: _refresh,
      child: FutureBuilder<T>(
        future: _future,
        builder: (context, snapshot) {
          final waiting = snapshot.connectionState == ConnectionState.waiting;
          final error = snapshot.error;

          return ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.fromLTRB(14, 8, 14, 28),
            children: <Widget>[
              if (widget.header != null) ...<Widget>[
                widget.header!,
                const SizedBox(height: 12),
              ],
              if (waiting && !snapshot.hasData)
                const Padding(
                  padding: EdgeInsets.only(top: 48),
                  child: Center(child: CircularProgressIndicator()),
                )
              else if (error != null && !snapshot.hasData)
                FailurePanel(
                  error: error is DeskApiException
                      ? error
                      : DeskApiException.malformed(
                          baseUrl: '',
                          detail: error.toString(),
                        ),
                  onRetry: _refresh,
                )
              else if (snapshot.hasData) ...<Widget>[
                ...widget.buildBody(context, snapshot.data as T),
                const SizedBox(height: 14),
                Text(
                  'Read at ${_readAt == null ? dash : formatTimestamp(_readAt!.toUtc().toIso8601String())} '
                  'Manila · this screen only reads.',
                  style: TextStyle(
                    fontSize: 10,
                    height: 1.4,
                    color: desk.textFaint,
                  ),
                ),
              ],
            ],
          );
        },
      ),
    );

    if (widget.embedded) {
      return content;
    }

    return Scaffold(
      appBar: AppBar(
        titleSpacing: 0,
        title: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          mainAxisSize: MainAxisSize.min,
          children: <Widget>[
            Text(widget.title, style: const TextStyle(fontSize: 16)),
            if (widget.subtitle != null)
              Text(
                widget.subtitle!,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(fontSize: 11, color: desk.textFaint),
              ),
          ],
        ),
        actions: <Widget>[
          IconButton(
            onPressed: _refresh,
            tooltip: 'Read again',
            icon: const Icon(Icons.refresh, size: 20),
          ),
          const SizedBox(width: 4),
        ],
      ),
      body: content,
    );
  }
}

/// A titled card. The icon is decoration; the words carry the meaning.
class ReportSection extends StatelessWidget {
  const ReportSection({
    super.key,
    required this.title,
    required this.child,
    this.icon,
    this.note,
    this.trailing,
  });

  final String title;
  final Widget child;
  final IconData? icon;

  /// One plain sentence under the title, when the figures need a rule to be read correctly.
  final String? note;
  final Widget? trailing;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return SectionCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Row(
            children: <Widget>[
              if (icon != null) ...<Widget>[
                Icon(icon, size: 16, color: desk.textSubtle),
                const SizedBox(width: 8),
              ],
              Expanded(
                child: Text(
                  title,
                  style: TextStyle(
                    fontSize: 13,
                    fontWeight: FontWeight.w600,
                    color: desk.textPrimary,
                  ),
                ),
              ),
              ?trailing,
            ],
          ),
          if (note != null) ...<Widget>[
            const SizedBox(height: 5),
            Text(
              note!,
              style: TextStyle(fontSize: 11, height: 1.45, color: desk.textFaint),
            ),
          ],
          const SizedBox(height: 10),
          child,
        ],
      ),
    );
  }
}

/// A grid of label/value pairs that wraps at any width instead of overflowing.
class MetricWrap extends StatelessWidget {
  const MetricWrap({super.key, required this.stats, this.minWidth = 96});

  final List<DeskStat> stats;
  final double minWidth;

  @override
  Widget build(BuildContext context) {
    return Wrap(
      spacing: 18,
      runSpacing: 12,
      children: <Widget>[
        for (final stat in stats)
          ConstrainedBox(
            constraints: BoxConstraints(minWidth: minWidth),
            child: stat,
          ),
      ],
    );
  }
}

/// A labelled bar: the fraction is a second channel for a figure already printed as words.
class BarRow extends StatelessWidget {
  const BarRow({
    super.key,
    required this.label,
    required this.value,
    this.fraction,
    this.tone = DeskTone.neutral,
    this.note,
  });

  final String label;
  final String value;

  /// Position on the 0..1 track; null draws an empty track rather than a zero-length bar.
  final double? fraction;
  final DeskTone tone;
  final String? note;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final width = fraction?.clamp(0.0, 1.0);

    return Padding(
      padding: const EdgeInsets.only(bottom: 10),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Row(
            children: <Widget>[
              Expanded(
                child: Text(
                  label,
                  maxLines: 2,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(fontSize: 12, color: desk.textMuted),
                ),
              ),
              const SizedBox(width: 10),
              Text(
                value,
                style: TextStyle(
                  fontSize: 12,
                  fontWeight: FontWeight.w600,
                  color: desk.tone(tone),
                  fontFeatures: const <FontFeature>[FontFeature.tabularFigures()],
                ),
              ),
            ],
          ),
          const SizedBox(height: 4),
          ClipRRect(
            borderRadius: BorderRadius.circular(3),
            child: LinearProgressIndicator(
              value: width ?? 0,
              minHeight: 4,
              backgroundColor: desk.surfaceHigh,
              valueColor: AlwaysStoppedAnimation<Color>(
                width == null ? desk.line : desk.tone(tone),
              ),
            ),
          ),
          if (note != null) ...<Widget>[
            const SizedBox(height: 3),
            Text(
              note!,
              style: TextStyle(fontSize: 10, height: 1.4, color: desk.textFaint),
            ),
          ],
        ],
      ),
    );
  }
}

/// One label/value line, for figures that do not deserve a tile of their own.
class KeyValueRow extends StatelessWidget {
  const KeyValueRow({
    super.key,
    required this.label,
    required this.value,
    this.tone,
    this.note,
  });

  final String label;
  final String value;
  final DeskTone? tone;
  final String? note;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 4),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: <Widget>[
                Text(
                  label,
                  style: TextStyle(fontSize: 12, color: desk.textMuted),
                ),
                if (note != null)
                  Text(
                    note!,
                    style: TextStyle(
                      fontSize: 10,
                      height: 1.4,
                      color: desk.textFaint,
                    ),
                  ),
              ],
            ),
          ),
          const SizedBox(width: 10),
          Text(
            value,
            style: TextStyle(
              fontSize: 12,
              fontWeight: FontWeight.w600,
              color: tone == null ? desk.textPrimary : desk.tone(tone!),
              fontFeatures: const <FontFeature>[FontFeature.tabularFigures()],
            ),
          ),
        ],
      ),
    );
  }
}

/// The tone a server-owned status word carries. Never the only channel: the word is printed.
DeskTone statusTone(String status) {
  return switch (status.toUpperCase()) {
    'PASS' || 'PROVEN' || 'LEARNED' || 'OK' || 'MEASURED' || 'NORMAL' => DeskTone.positive,
    'FAIL' || 'FAILING' || 'FAILED' || 'HALTED' => DeskTone.negative,
    'PENDING' || 'UNPROVEN' || 'UNMEASURABLE' || 'DEGRADED' || 'DEFENSIVE' || 'PRIOR_FALLBACK' =>
      DeskTone.caution,
    'UNTRAINED' || 'UNKNOWN' => DeskTone.neutral,
    _ => DeskTone.neutral,
  };
}

/// A result in R carries its sign in colour and in the glyph printed beside it.
DeskTone toneForR(double? value) {
  if (value == null || value == 0) {
    return DeskTone.neutral;
  }

  return value > 0 ? DeskTone.positive : DeskTone.negative;
}

DeskTone toneForPercent(double? value) {
  return toneForR(value);
}

/// The four books as chips. Same words and order as the home screen and the web terminal.
class HorizonStrip extends StatelessWidget {
  const HorizonStrip({
    super.key,
    required this.selected,
    required this.onChanged,
  });

  final Horizon selected;
  final ValueChanged<Horizon> onChanged;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return SizedBox(
      height: 34,
      child: ListView.separated(
        scrollDirection: Axis.horizontal,
        itemCount: Horizon.values.length,
        separatorBuilder: (context, index) => const SizedBox(width: 6),
        itemBuilder: (context, index) {
          final horizon = Horizon.values[index];
          final isSelected = horizon == selected;

          return ChoiceChip(
            label: Text(horizon.meta.friendlyTab),
            selected: isSelected,
            showCheckmark: false,
            onSelected: (_) => onChanged(horizon),
            labelStyle: TextStyle(
              fontSize: 12,
              fontWeight: isSelected ? FontWeight.w600 : FontWeight.w500,
              color: isSelected ? desk.page : desk.textMuted,
            ),
            selectedColor: desk.textPrimary,
            backgroundColor: desk.surface,
            side: BorderSide(color: isSelected ? desk.textPrimary : desk.line),
            visualDensity: VisualDensity.compact,
          );
        },
      ),
    );
  }
}

/// A plain statement of what a report cannot tell you yet — never a zero pretending to be one.
class ReportCaveat extends StatelessWidget {
  const ReportCaveat({super.key, required this.message, this.icon});

  final String message;
  final IconData? icon;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Container(
      padding: const EdgeInsets.fromLTRB(12, 10, 12, 10),
      decoration: BoxDecoration(
        color: desk.caution.withValues(alpha: 0.09),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: desk.caution.withValues(alpha: 0.32)),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Icon(icon ?? Icons.info_outline, size: 15, color: desk.caution),
          const SizedBox(width: 8),
          Expanded(
            child: Text(
              message,
              style: TextStyle(
                fontSize: 11,
                height: 1.5,
                color: desk.textMuted,
              ),
            ),
          ),
        ],
      ),
    );
  }
}
