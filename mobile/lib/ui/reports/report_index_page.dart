import 'package:material_ui/material_ui.dart';

import '../../data/desk_api.dart';
import '../desk_theme.dart';
import 'book_page.dart';
import 'ledger_reports.dart';
import 'market_reports.dart';
import 'readiness_reports.dart';

/// The door to every report the desk publishes.
///
/// The home screen stays the book; this index gathers the grading surfaces the web terminal
/// exposes as header dialogs. Every entry is a `GET` — opening one can never spend a model call.
class ReportIndexPage extends StatelessWidget {
  const ReportIndexPage({super.key, required this.api});

  final DeskApi api;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Scaffold(
      appBar: AppBar(titleSpacing: 0, title: const Text('Desk reports')),
      body: ListView(
        padding: const EdgeInsets.fromLTRB(14, 8, 14, 28),
        children: <Widget>[
          for (final group in _groups(api)) ...<Widget>[
            Padding(
              padding: const EdgeInsets.fromLTRB(4, 12, 4, 6),
              child: Text(
                group.title.toUpperCase(),
                style: TextStyle(
                  fontSize: 10,
                  fontWeight: FontWeight.w600,
                  letterSpacing: 0.8,
                  color: desk.textFaint,
                ),
              ),
            ),
            for (final entry in group.entries) ...<Widget>[
              _ReportTile(entry: entry),
              const SizedBox(height: 8),
            ],
          ],
          const SizedBox(height: 10),
          Text(
            'Every screen here reads. Running a book, training a fit and recording a trade stay '
            'on the operator console, where the write is deliberate.',
            style: TextStyle(fontSize: 10, height: 1.5, color: desk.textFaint),
          ),
        ],
      ),
    );
  }

  List<_Group> _groups(DeskApi api) {
    return <_Group>[
      _Group(
        title: 'Is it proven?',
        entries: <_Entry>[
          _Entry(
            icon: Icons.workspace_premium_outlined,
            title: 'Accuracy & readiness',
            subtitle: 'Every gate, every book, and the market call',
            builder: (context) => AccuracyPage(api: api),
          ),
          _Entry(
            icon: Icons.fact_check_outlined,
            title: 'Scorecard',
            subtitle: 'The forward ledger, graded — endorsed picks counted apart',
            builder: (context) => ScorecardPage(api: api),
          ),
          _Entry(
            icon: Icons.alt_route,
            title: 'Screening funnel',
            subtitle: 'Every name the screen saw, refused ones included',
            builder: (context) => FunnelPage(api: api),
          ),
          _Entry(
            icon: Icons.psychology_outlined,
            title: 'Desk memory',
            subtitle: 'What the desk learned from its own results',
            builder: (context) => DeskMemoryPage(api: api),
          ),
          _Entry(
            icon: Icons.replay,
            title: 'Backtest',
            subtitle: 'The rules replayed on real tape, against the index',
            builder: (context) => BacktestPage(api: api),
          ),
          _Entry(
            icon: Icons.model_training,
            title: 'Model report cards',
            subtitle: 'Held-out fit against the prior, and the factors behind it',
            builder: (context) => ModelPage(api: api),
          ),
        ],
      ),
      _Group(
        title: 'The market',
        entries: <_Entry>[
          _Entry(
            icon: Icons.table_chart_outlined,
            title: 'Screener',
            subtitle: 'Valuations and factors against sector medians',
            builder: (context) => ScreenerPage(api: api),
          ),
          _Entry(
            icon: Icons.timeline,
            title: 'Ticker history',
            subtitle: 'Every session a name was published in',
            builder: (context) => TickerHistoryPage(api: api),
          ),
          _Entry(
            icon: Icons.event_outlined,
            title: 'Macro calendar',
            subtitle: 'What the desk knew was coming',
            builder: (context) => MacroCalendarPage(api: api),
          ),
        ],
      ),
      _Group(
        title: 'The desk',
        entries: <_Entry>[
          _Entry(
            icon: Icons.account_balance_wallet_outlined,
            title: 'The book',
            subtitle: 'Paper blotter, heat, drawdown posture and exit alerts',
            builder: (context) => BookPage(api: api),
          ),
          _Entry(
            icon: Icons.sensors,
            title: 'Feed health',
            subtitle: 'Which upstream answered, and which went quiet',
            builder: (context) => FeedHealthPage(api: api),
          ),
        ],
      ),
    ];
  }
}

class _ReportTile extends StatelessWidget {
  const _ReportTile({required this.entry});

  final _Entry entry;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Material(
      color: desk.surface,
      borderRadius: BorderRadius.circular(14),
      child: InkWell(
        borderRadius: BorderRadius.circular(14),
        onTap: () => Navigator.of(
          context,
        ).push(MaterialPageRoute<void>(builder: entry.builder)),
        child: Container(
          padding: const EdgeInsets.fromLTRB(14, 12, 10, 12),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(14),
            border: Border.all(color: desk.line),
          ),
          child: Row(
            children: <Widget>[
              Icon(entry.icon, size: 18, color: desk.textSubtle),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: <Widget>[
                    Text(
                      entry.title,
                      style: TextStyle(
                        fontSize: 13,
                        fontWeight: FontWeight.w600,
                        color: desk.textPrimary,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      entry.subtitle,
                      style: TextStyle(
                        fontSize: 11,
                        height: 1.4,
                        color: desk.textFaint,
                      ),
                    ),
                  ],
                ),
              ),
              Icon(Icons.chevron_right, size: 18, color: desk.textFaint),
            ],
          ),
        ),
      ),
    );
  }
}

class _Group {
  const _Group({required this.title, required this.entries});

  final String title;
  final List<_Entry> entries;
}

class _Entry {
  const _Entry({
    required this.icon,
    required this.title,
    required this.subtitle,
    required this.builder,
  });

  final IconData icon;
  final String title;
  final String subtitle;
  final WidgetBuilder builder;
}
