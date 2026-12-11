import 'package:material_ui/material_ui.dart';

import 'desk_theme.dart';
import 'widgets/desk_widgets.dart';

/// The first-run gate. It blocks the desk until the reader accepts five plain facts,
/// and it cannot be dismissed by tapping outside or swiping — there is no "later".
///
/// It mirrors the terminal's `LegalDisclaimerGate`: research tooling, not advice; the
/// reader makes the decisions; results in this app are hypothetical; what leaves the
/// machine is the prompt to the configured model plus the prices read from the public
/// feeds; and the desk is not built to hold personal data.
///
/// Acceptance lives for the app session only. Persisting it needs a platform store
/// (`shared_preferences` or a file), which this client deliberately does not add —
/// that keeps the dependency list at one package and the app free of plugins.
class LegalGatePage extends StatefulWidget {
  const LegalGatePage({super.key, required this.onAccept});

  final VoidCallback onAccept;

  @override
  State<LegalGatePage> createState() => _LegalGatePageState();
}

class _LegalGatePageState extends State<LegalGatePage> {
  bool _accepted = false;

  static const List<({String title, String body})>
  _points = <({String title, String body})>[
    (
      title: 'This is research tooling, not investment advice',
      body:
          'No one here is your adviser. The desk ranks and explains; it does not tell you '
          'what to buy with money you cannot afford to lose.',
    ),
    (
      title: 'You make the decisions',
      body:
          'Every order you place is yours: the price, the size, the broker and the timing. '
          'The app is a reader — it never places, routes or cancels an order.',
    ),
    (
      title: 'Results shown are hypothetical',
      body:
          'The desk grades its own calls against stored prices. A paper result is not a '
          'promise about the next trade, and a backtest can always flatter itself.',
    ),
    (
      title: 'What leaves this machine',
      body:
          'The desk sends retrieved playbook passages and the candidate table to the '
          'configured cloud model when a run is priced, and reads prices from Yahoo Finance '
          'and PSE Edge. Nothing about you is sent, because nothing about you is collected.',
    ),
    (
      title: 'Keep personal data out',
      body:
          'Do not type client names, account numbers, TINs or ID scans into anything here. '
          'The desk is not designed to hold personal information.',
    ),
  ];

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Scaffold(
      body: SafeArea(
        child: Column(
          children: <Widget>[
            _GateHeader(desk: desk),
            Expanded(
              child: ListView(
                padding: const EdgeInsets.fromLTRB(20, 8, 20, 20),
                children: <Widget>[
                  Text(
                    'Before you use the desk',
                    style: TextStyle(
                      fontSize: 24,
                      height: 1.2,
                      fontWeight: FontWeight.w600,
                      letterSpacing: -0.4,
                      color: desk.textPrimary,
                    ),
                  ),
                  const SizedBox(height: 8),
                  Text(
                    'Five things to agree to. They are the whole deal — accepting them is how '
                    'this app stays a research tool instead of a tip sheet.',
                    style: TextStyle(
                      fontSize: 13,
                      height: 1.55,
                      color: desk.textMuted,
                    ),
                  ),
                  const SizedBox(height: 16),
                  for (final point in _points) ...<Widget>[
                    _GatePoint(title: point.title, body: point.body),
                    const SizedBox(height: 10),
                  ],
                ],
              ),
            ),
            _GateFooter(
              accepted: _accepted,
              onToggle: () => setState(() => _accepted = !_accepted),
              onAccept: widget.onAccept,
            ),
          ],
        ),
      ),
    );
  }
}

class _GateHeader extends StatelessWidget {
  const _GateHeader({required this.desk});

  final DeskColors desk;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.fromLTRB(20, 20, 20, 8),
      child: Row(
        children: <Widget>[
          const DeskMark(size: 34),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: <Widget>[
                Text(
                  'PSE Signal Desk',
                  style: TextStyle(
                    fontSize: 18,
                    fontWeight: FontWeight.w600,
                    color: desk.textPrimary,
                  ),
                ),
                Text(
                  'Research terminal · Manila time',
                  style: TextStyle(fontSize: 11, color: desk.textFaint),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _GatePoint extends StatelessWidget {
  const _GatePoint({required this.title, required this.body});

  final String title;
  final String body;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return SectionCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Text(
            title,
            style: TextStyle(
              fontSize: 14,
              fontWeight: FontWeight.w600,
              height: 1.3,
              color: desk.textPrimary,
            ),
          ),
          const SizedBox(height: 6),
          Text(
            body,
            style: TextStyle(fontSize: 13, height: 1.55, color: desk.textMuted),
          ),
        ],
      ),
    );
  }
}

class _GateFooter extends StatelessWidget {
  const _GateFooter({
    required this.accepted,
    required this.onToggle,
    required this.onAccept,
  });

  final bool accepted;
  final VoidCallback onToggle;
  final VoidCallback onAccept;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Container(
      padding: const EdgeInsets.fromLTRB(20, 10, 20, 8),
      decoration: BoxDecoration(
        color: desk.surface,
        border: Border(top: BorderSide(color: desk.line)),
      ),
      child: Column(
        children: <Widget>[
          InkWell(
            onTap: onToggle,
            borderRadius: BorderRadius.circular(8),
            child: Padding(
              padding: const EdgeInsets.symmetric(vertical: 4),
              child: Row(
                children: <Widget>[
                  Checkbox(
                    value: accepted,
                    onChanged: (value) => value == accepted ? null : onToggle(),
                    visualDensity: VisualDensity.compact,
                  ),
                  const SizedBox(width: 4),
                  Expanded(
                    child: Text(
                      'I understand and accept these terms.',
                      style: TextStyle(fontSize: 13, color: desk.textMuted),
                    ),
                  ),
                ],
              ),
            ),
          ),
          const SizedBox(height: 6),
          SizedBox(
            width: double.infinity,
            child: FilledButton(
              onPressed: accepted ? onAccept : null,
              child: const Padding(
                padding: EdgeInsets.symmetric(vertical: 10),
                child: Text('Open the desk'),
              ),
            ),
          ),
          const SizedBox(height: 6),
          Text(
            'Research tooling only, not investment advice. Prices read from Yahoo Finance and '
            'PSE Edge under a personal, non-commercial posture.',
            textAlign: TextAlign.center,
            style: TextStyle(fontSize: 10, height: 1.4, color: desk.textFaint),
          ),
        ],
      ),
    );
  }
}
