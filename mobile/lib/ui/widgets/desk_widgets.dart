import 'package:material_ui/material_ui.dart';

import '../../core/formatters.dart';
import '../../core/plain_advice.dart';
import '../../data/desk_api_exception.dart';
import '../desk_theme.dart';

/// The desk mark: three ascending candles that never touch, painted from the same
/// geometry as the web badge (`lib/deskMarkGeometry.ts`) — one full-strength candle
/// in the middle, so the badge reads as a chart rather than a bar logo.
class DeskMark extends StatelessWidget {
  const DeskMark({super.key, this.size = 26, this.color});

  final double size;
  final Color? color;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    return SizedBox(
      width: size,
      height: size,
      child: CustomPaint(
        painter: _DeskMarkPainter(color ?? desk.positive, desk.surfaceHigh),
        isComplex: false,
      ),
    );
  }
}

class _DeskMarkPainter extends CustomPainter {
  _DeskMarkPainter(this.accent, this.track);

  final Color accent;
  final Color track;

  @override
  void paint(Canvas canvas, Size size) {
    final unit = size.width / 32;
    final body = RRect.fromRectAndRadius(
      Rect.fromLTWH(0, 0, size.width, size.height),
      Radius.circular(7 * unit),
    );
    canvas.drawRRect(body, Paint()..color = track);

    // (x, wickTop, bodyTop, bodyBottom, wickBottom, opacity) in the 32-unit tile.
    const candles = <(double, double, double, double, double, double)>[
      (8, 9, 13, 23, 26, 0.55),
      (16, 5, 8, 20, 24, 1.0),
      (24, 10, 14, 22, 25, 0.75),
    ];

    final paint = Paint()..strokeCap = StrokeCap.round;

    for (final (x, wickTop, bodyTop, bodyBottom, wickBottom, opacity)
        in candles) {
      paint.color = accent.withValues(alpha: opacity);
      paint.strokeWidth = 1.6 * unit;
      final centreX = x * unit;
      canvas.drawLine(
        Offset(centreX, wickTop * unit),
        Offset(centreX, bodyTop * unit),
        paint,
      );
      canvas.drawLine(
        Offset(centreX, bodyBottom * unit),
        Offset(centreX, wickBottom * unit),
        paint,
      );

      final rect = RRect.fromRectAndRadius(
        Rect.fromLTRB(
          (x - 2.4) * unit,
          bodyTop * unit,
          (x + 2.4) * unit,
          bodyBottom * unit,
        ),
        Radius.circular(1.2 * unit),
      );
      canvas.drawRRect(rect, paint..style = PaintingStyle.fill);
      paint.style = PaintingStyle.stroke;
    }
  }

  @override
  bool shouldRepaint(_DeskMarkPainter oldDelegate) {
    return oldDelegate.accent != accent || oldDelegate.track != track;
  }
}

/// A small labelled pill. The tone is always carried by the label's words too.
class DeskPill extends StatelessWidget {
  const DeskPill({
    super.key,
    required this.label,
    this.tone = DeskTone.neutral,
    this.icon,
  });

  final String label;
  final DeskTone tone;
  final IconData? icon;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final color = desk.tone(tone);

    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
      decoration: BoxDecoration(
        color: color.withValues(alpha: 0.12),
        borderRadius: BorderRadius.circular(999),
        border: Border.all(color: color.withValues(alpha: 0.35)),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: <Widget>[
          if (icon != null) ...<Widget>[
            Icon(icon, size: 12, color: color),
            const SizedBox(width: 4),
          ],
          Flexible(
            child: Text(
              label,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(
                fontSize: 11,
                fontWeight: FontWeight.w600,
                letterSpacing: 0.2,
                color: color,
              ),
            ),
          ),
        ],
      ),
    );
  }
}

/// The card every section sits in: one hairline, one surface step above the page.
class SectionCard extends StatelessWidget {
  const SectionCard({super.key, required this.child, this.padding});

  final Widget child;
  final EdgeInsetsGeometry? padding;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Container(
      padding: padding ?? const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: desk.surface,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: desk.line),
      ),
      child: child,
    );
  }
}

/// A label/value pair. The value is tabular so a column of figures lines up.
class DeskStat extends StatelessWidget {
  const DeskStat({
    super.key,
    required this.label,
    required this.value,
    this.hint,
    this.tone,
  });

  final String label;
  final String value;
  final String? hint;
  final DeskTone? tone;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: <Widget>[
        Text(
          label.toUpperCase(),
          style: TextStyle(
            fontSize: 10,
            fontWeight: FontWeight.w600,
            letterSpacing: 0.6,
            color: desk.textFaint,
          ),
        ),
        const SizedBox(height: 2),
        Text(
          value,
          style: TextStyle(
            fontSize: 14,
            fontWeight: FontWeight.w600,
            color: tone == null ? desk.textPrimary : desk.tone(tone!),
            fontFeatures: const <FontFeature>[FontFeature.tabularFigures()],
          ),
        ),
        if (hint != null) ...<Widget>[
          const SizedBox(height: 2),
          Text(hint!, style: TextStyle(fontSize: 11, color: desk.textFaint)),
        ],
      ],
    );
  }
}

/// A failure the reader can act on. Never a stack trace, never an empty screen.
class FailurePanel extends StatelessWidget {
  const FailurePanel({
    super.key,
    required this.error,
    required this.onRetry,
    this.onOpenSettings,
  });

  final DeskApiException error;
  final VoidCallback onRetry;
  final VoidCallback? onOpenSettings;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return SectionCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Row(
            children: <Widget>[
              Icon(Icons.cloud_off_outlined, size: 18, color: desk.caution),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  error.friendlyTitle,
                  style: TextStyle(
                    fontSize: 14,
                    fontWeight: FontWeight.w600,
                    color: desk.textPrimary,
                  ),
                ),
              ),
            ],
          ),
          const SizedBox(height: 8),
          Text(
            error.friendlyMessage,
            style: TextStyle(fontSize: 13, height: 1.5, color: desk.textMuted),
          ),
          if (error.isOffline) ...<Widget>[
            const SizedBox(height: 8),
            Text(
              'API address: ${error.baseUrl.isEmpty ? 'not set' : error.baseUrl}',
              style: TextStyle(fontSize: 11, color: desk.textFaint),
            ),
          ],
          const SizedBox(height: 12),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: <Widget>[
              FilledButton.tonal(
                onPressed: onRetry,
                child: const Text('Try again'),
              ),
              if (onOpenSettings != null)
                TextButton(
                  onPressed: onOpenSettings,
                  child: const Text('Desk settings'),
                ),
              _TechnicalDetails(error: error),
            ],
          ),
        ],
      ),
    );
  }
}

class _TechnicalDetails extends StatelessWidget {
  const _TechnicalDetails({required this.error});

  final DeskApiException error;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final text = <String>[
      'status: ${error.status}',
      if (error.title != null) 'title: ${error.title}',
      if (error.detail != null) 'detail: ${error.detail}',
      if (error.retryAfterSeconds != null)
        'retry-after: ${error.retryAfterSeconds}s',
    ].join('\n');

    return TextButton(
      onPressed: () {
        showModalBottomSheet<void>(
          context: context,
          showDragHandle: true,
          builder: (sheetContext) => Padding(
            padding: const EdgeInsets.fromLTRB(20, 0, 20, 32),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: <Widget>[
                Text(
                  'Technical details',
                  style: TextStyle(
                    fontSize: 15,
                    fontWeight: FontWeight.w600,
                    color: DeskColors.of(sheetContext).textPrimary,
                  ),
                ),
                const SizedBox(height: 12),
                SelectableText(
                  text,
                  style: TextStyle(
                    fontSize: 12,
                    height: 1.5,
                    fontFamily: 'monospace',
                    color: desk.textMuted,
                  ),
                ),
              ],
            ),
          ),
        );
      },
      child: const Text('Technical details'),
    );
  }
}

/// An honest empty state: it names which of the two "nothing here" cases it is.
class EmptyPanel extends StatelessWidget {
  const EmptyPanel({
    super.key,
    required this.title,
    required this.message,
    this.action,
  });

  final String title;
  final String message;
  final Widget? action;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return SectionCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Row(
            children: <Widget>[
              Icon(Icons.hourglass_empty, size: 18, color: desk.textSubtle),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  title,
                  style: TextStyle(
                    fontSize: 14,
                    fontWeight: FontWeight.w600,
                    color: desk.textPrimary,
                  ),
                ),
              ),
            ],
          ),
          const SizedBox(height: 8),
          Text(
            message,
            style: TextStyle(fontSize: 13, height: 1.5, color: desk.textMuted),
          ),
          if (action != null) ...<Widget>[const SizedBox(height: 12), action!],
        ],
      ),
    );
  }
}

/// `—` for an unreported figure, never `0`.
String orDash(String? value) => value == null || value.isEmpty ? dash : value;
