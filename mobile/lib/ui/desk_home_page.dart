import 'package:material_ui/material_ui.dart';

import '../core/formatters.dart';
import '../core/horizons.dart';
import '../data/desk_api.dart';
import '../data/desk_api_exception.dart';
import '../models/latest_signals.dart';
import '../models/signal_run.dart';
import '../state/desk_controller.dart';
import 'desk_theme.dart';
import 'reports/report_index_page.dart';
import 'research_page.dart';
import 'settings_sheet.dart';
import 'signals/drop_panel.dart';
import 'signals/market_call_card.dart';
import 'signals/signal_card.dart';
import 'signals/signal_detail_sheet.dart';
import 'signals/signal_row_copy.dart';
import 'widgets/desk_widgets.dart';

/// The desk's front page: the market call, then the ranked book, then yesterday's
/// exits, then the desk's own report card.
///
/// Reading order is the whole design. A reader who stops after the first card still
/// knows what the desk thinks of the tape; a reader who keeps going gets the names,
/// the reasons they left, and the honest record. Pull-to-refresh is a `GET`; the one
/// write is **Scan**, which asks for confirmation before it spends a model call.
class DeskHomePage extends StatefulWidget {
  const DeskHomePage({super.key, required this.api});

  final DeskApi api;

  @override
  State<DeskHomePage> createState() => _DeskHomePageState();
}

class _DeskHomePageState extends State<DeskHomePage> {
  late final DeskController _controller;

  @override
  void initState() {
    super.initState();
    _controller = DeskController(widget.api)..addListener(_onControllerChanged);
    unawaited(_controller.load());
  }

  @override
  void dispose() {
    _controller.removeListener(_onControllerChanged);
    _controller.dispose();
    super.dispose();
  }

  void _onControllerChanged() {
    if (mounted) {
      setState(() {});
    }
  }

  Future<void> _openSettings() {
    return showDeskSettingsSheet(
      context,
      api: _controller.api,
      onSave: _controller.replaceApi,
    );
  }

  Future<void> _openResearch() {
    return Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (routeContext) => ResearchPage(api: _controller.api),
      ),
    );
  }

  /// The grading surfaces, gathered behind one door so the home screen stays the book.
  Future<void> _openReports() {
    return Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (routeContext) => ReportIndexPage(api: _controller.api),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Scaffold(
      appBar: AppBar(
        titleSpacing: 16,
        title: Row(
          children: <Widget>[
            const DeskMark(size: 22),
            const SizedBox(width: 10),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                mainAxisSize: MainAxisSize.min,
                children: <Widget>[
                  Text(
                    'PSE Signal Desk',
                    style: TextStyle(
                      fontSize: 15,
                      fontWeight: FontWeight.w600,
                      color: desk.textPrimary,
                    ),
                  ),
                  Text(
                    _controller.horizon.meta.friendlyTab,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: TextStyle(fontSize: 11, color: desk.textFaint),
                  ),
                ],
              ),
            ),
          ],
        ),
        actions: <Widget>[
          IconButton(
            onPressed: _openReports,
            tooltip: 'Desk reports',
            icon: const Icon(Icons.insights_outlined, size: 20),
          ),
          IconButton(
            onPressed: _openResearch,
            tooltip: 'Research a ticker',
            icon: const Icon(Icons.search, size: 20),
          ),
          IconButton(
            onPressed: _openSettings,
            tooltip: 'Desk settings',
            icon: const Icon(Icons.tune, size: 20),
          ),
          const SizedBox(width: 4),
        ],
      ),
      floatingActionButton: _ScanButton(
        scanning: _controller.scanning,
        onPressed: _controller.canScan ? _confirmScan : null,
      ),
      body: RefreshIndicator(
        onRefresh: () => _controller.load(force: true),
        child: _buildBody(context, desk),
      ),
    );
  }

  Widget _buildBody(BuildContext context, DeskColors desk) {
    final book = _controller.book;

    return switch (book) {
      LoadingBook<LatestSignalsResponse>() => _framed(<Widget>[
        const SizedBox(height: 56),
        const Center(child: CircularProgressIndicator()),
        const SizedBox(height: 16),
        Center(
          child: Text(
            'Reading the stored book…',
            style: TextStyle(fontSize: 12, color: desk.textFaint),
          ),
        ),
      ]),
      FailedBook<LatestSignalsResponse>(:final error) => _framed(<Widget>[
        FailurePanel(
          error: error,
          onRetry: () => _controller.load(force: true),
          onOpenSettings: _openSettings,
        ),
      ]),
      LoadedBook<LatestSignalsResponse>(:final value, :final fetchedAt) =>
        _framed(_bookChildren(context, value, fetchedAt)),
    };
  }

  /// One scroll view for every state, so pull-to-refresh works even on a failure.
  Widget _framed(List<Widget> children) {
    final scanFailure = _controller.scanFailure;

    return ListView(
      physics: const AlwaysScrollableScrollPhysics(),
      // Room at the bottom for the scan button, which floats over the last card.
      padding: const EdgeInsets.fromLTRB(14, 6, 14, 96),
      children: <Widget>[
        if (_controller.scanning) ...<Widget>[
          _ScanBanner(startedAt: _controller.scanStartedAt),
          const SizedBox(height: 12),
        ],
        if (scanFailure != null) ...<Widget>[
          _ScanFailureNotice(
            error: scanFailure,
            onRetry: _confirmScan,
            onDismiss: _controller.clearScanFailure,
          ),
          const SizedBox(height: 12),
        ],
        _HorizonTabs(controller: _controller),
        const SizedBox(height: 12),
        ...children,
      ],
    );
  }

  List<Widget> _bookChildren(
    BuildContext context,
    LatestSignalsResponse data,
    DateTime fetchedAt,
  ) {
    final desk = DeskColors.of(context);
    final run = data.run;
    final failure = _controller.refreshFailure;

    return <Widget>[
      if (failure != null) ...<Widget>[
        _RefreshNotice(
          error: failure,
          onRetry: () => _controller.load(force: true),
        ),
        const SizedBox(height: 12),
      ],
      MarketCallCard(regime: data.regime, run: run),
      const SizedBox(height: 12),
      if (run == null)
        EmptyPanel(
          title: data.hasTapeOnly
              ? 'The tape is here, but this book has not been priced'
              : 'No session stored for this horizon yet',
          message: data.hasTapeOnly
              ? 'The desk stored today’s market snapshot but no ranked book for this horizon. '
                    'Scan and it will price one from that tape.'
              : 'The desk has not stored a book for this horizon yet. Scan asks the desk to '
                    'price it now from the live session — a paid model call that takes a few '
                    'minutes.',
          action: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: <Widget>[
              if (_controller.canScan)
                FilledButton.icon(
                  onPressed: _confirmScan,
                  icon: const Icon(Icons.radar, size: 18),
                  label: const Text('Scan the market now'),
                ),
              if (data.dates.isNotEmpty) ...<Widget>[
                const SizedBox(height: 4),
                TextButton(
                  onPressed: () => _pickDate(data.dates),
                  child: const Text('Open an earlier session'),
                ),
              ],
            ],
          ),
        )
      else
        ..._runChildren(context, run, data, fetchedAt),
      const SizedBox(height: 14),
      Row(
        children: <Widget>[
          Icon(Icons.cloud_done_outlined, size: 13, color: desk.textFaint),
          const SizedBox(width: 5),
          Expanded(
            child: Text(
              'Reading ${_controller.baseUrl} · only a scan you start writes to the desk.',
              style: TextStyle(
                fontSize: 10,
                height: 1.4,
                color: desk.textFaint,
              ),
            ),
          ),
        ],
      ),
    ];
  }

  List<Widget> _runChildren(
    BuildContext context,
    SignalRun run,
    LatestSignalsResponse data,
    DateTime fetchedAt,
  ) {
    final desk = DeskColors.of(context);

    return <Widget>[
      _BookHeader(
        run: run,
        selectedDate: _controller.selectedDate,
        onPickDate: data.dates.isEmpty ? null : () => _pickDate(data.dates),
      ),
      const SizedBox(height: 8),
      Text(
        describeNextStep(
          buyableCount: run.buyableCount,
          watchOnlyCount: run.watchOnlyCount,
        ),
        style: TextStyle(fontSize: 12, height: 1.5, color: desk.textMuted),
      ),
      const SizedBox(height: 12),
      if (run.items.isEmpty)
        const EmptyPanel(
          title: 'The book is stored but empty',
          message:
              'The desk screened the market and nothing passed its filters, so it published no '
              'names for this horizon. An empty list is a complete answer, not a failed load.',
        )
      else
        for (final item in run.items) ...<Widget>[
          SignalCard(
            item: item,
            onTap: () => showSignalDetailSheet(context, item),
          ),
          const SizedBox(height: 10),
        ],
      if (run.drops.isNotEmpty) ...<Widget>[
        const SizedBox(height: 2),
        DropPanel(drops: run.drops),
        const SizedBox(height: 12),
      ],
      if (run.dataQualityWarnings.isNotEmpty) ...<Widget>[
        _WarningsPanel(warnings: run.dataQualityWarnings),
        const SizedBox(height: 12),
      ],
      SectionCard(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: <Widget>[
            Row(
              children: <Widget>[
                Icon(Icons.verified_outlined, size: 16, color: desk.textSubtle),
                const SizedBox(width: 8),
                Text(
                  'The desk’s own record',
                  style: TextStyle(
                    fontSize: 13,
                    fontWeight: FontWeight.w600,
                    color: desk.textPrimary,
                  ),
                ),
              ],
            ),
            const SizedBox(height: 6),
            Text(
              describeTrustPulse(data.trustPulse),
              style: TextStyle(
                fontSize: 12,
                height: 1.5,
                color: desk.textMuted,
              ),
            ),
            if (data.trustPulse != null &&
                data.trustPulse!.openCount > 0) ...<Widget>[
              const SizedBox(height: 4),
              Text(
                '${data.trustPulse!.openCount} still open and not yet graded.',
                style: TextStyle(fontSize: 11, color: desk.textFaint),
              ),
            ],
          ],
        ),
      ),
      const SizedBox(height: 10),
      _ProvenanceFooter(run: run, fetchedAt: fetchedAt),
    ];
  }

  /// Asks before spending: a scan downloads the session and buys a model call.
  ///
  /// The confirmation names the horizon and the cost, because the desk replaces the
  /// stored book for today when the scan finishes. Nothing is sent until "Scan now".
  Future<void> _confirmScan() async {
    final horizon = _controller.horizon;
    final agreed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: const Text('Scan the market now?'),
        content: Text(
          'The desk will download the latest PSE session and ask its model to rank the '
          '${horizon.meta.friendlyTab} book. That is a paid model call and can take a few '
          'minutes. When it finishes, today’s stored ${horizon.wire} book is replaced and '
          'this screen reads the new one.',
        ),
        actions: <Widget>[
          TextButton(
            onPressed: () => Navigator.of(dialogContext).pop(false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.of(dialogContext).pop(true),
            child: const Text('Scan now'),
          ),
        ],
      ),
    );

    if (agreed != true || !mounted) {
      return;
    }

    final run = await _controller.scan();
    if (!mounted || run == null) {
      return;
    }

    final cleared = run.buyableCount;
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(
        SnackBar(
          content: Text(
            'Fresh ${run.horizon} scan for ${formatWeekday(run.runDate)}: $cleared '
            '${cleared == 1 ? 'name' : 'names'} cleared the fee-adjusted test, '
            '${run.watchOnlyCount} watch-only, '
            '${formatPercent(run.recommendedCashPct, digits: 0, signed: false)} in cash.',
          ),
        ),
      );
  }

  /// Opens the session picker and reads the choice.
  ///
  /// `null` from the sheet means "dismissed"; an empty string means "back to the
  /// newest session", which is a real choice and must survive the difference.
  Future<void> _pickDate(List<DateOption> dates) async {
    final chosen = await showModalBottomSheet<String>(
      context: context,
      showDragHandle: true,
      isScrollControlled: true,
      useSafeArea: true,
      builder: (sheetContext) =>
          _DateSheet(dates: dates, selected: _controller.selectedDate),
    );

    if (chosen == null || !mounted) {
      return;
    }

    await _controller.selectDate(chosen.isEmpty ? null : chosen);
  }
}

/// The four books, as chips. The labels are the terminal's Simple-mode names, so a
/// reader who also uses the web sees the same words in the same order.
class _HorizonTabs extends StatelessWidget {
  const _HorizonTabs({required this.controller});

  final DeskController controller;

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
          final selected = horizon == controller.horizon;

          return ChoiceChip(
            label: Text(horizon.meta.friendlyTab),
            selected: selected,
            showCheckmark: false,
            onSelected: (_) => controller.selectHorizon(horizon),
            labelStyle: TextStyle(
              fontSize: 12,
              fontWeight: selected ? FontWeight.w600 : FontWeight.w500,
              color: selected ? desk.page : desk.textMuted,
            ),
            selectedColor: desk.textPrimary,
            backgroundColor: desk.surface,
            side: BorderSide(color: selected ? desk.textPrimary : desk.line),
            visualDensity: VisualDensity.compact,
          );
        },
      ),
    );
  }
}

/// Which session is open, how many names qualified, and the door to older sessions.
class _BookHeader extends StatelessWidget {
  const _BookHeader({
    required this.run,
    required this.selectedDate,
    this.onPickDate,
  });

  final SignalRun run;
  final String? selectedDate;
  final VoidCallback? onPickDate;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final date = selectedDate ?? run.runDate;
    final counts = <String>[
      '${run.tradeCount} full',
      '${run.smallSizeCount} half',
      '${run.watchOnlyCount} watch-only',
    ].join(' · ');

    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: <Widget>[
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: <Widget>[
              Text(
                run.items.isEmpty
                    ? 'No names today'
                    : '${run.items.length} names, best first',
                style: TextStyle(
                  fontSize: 15,
                  fontWeight: FontWeight.w600,
                  letterSpacing: -0.2,
                  color: desk.textPrimary,
                ),
              ),
              const SizedBox(height: 3),
              Text(
                '${formatWeekday(date)} · $counts',
                style: TextStyle(fontSize: 11, color: desk.textFaint),
              ),
            ],
          ),
        ),
        if (onPickDate != null)
          TextButton.icon(
            onPressed: onPickDate,
            icon: const Icon(Icons.calendar_today_outlined, size: 15),
            label: Text(selectedDate == null ? 'Sessions' : 'Change'),
            style: TextButton.styleFrom(
              foregroundColor: desk.info,
              visualDensity: VisualDensity.compact,
            ),
          ),
      ],
    );
  }
}

/// A failed refresh, stated once, above the last good book — never instead of it.
/// The one action this screen owns: ask the desk to price the market now.
///
/// It is a floating action because a scan is the only thing a reader can *do* here;
/// the app bar keeps the three destinations (reports, research, settings).
class _ScanButton extends StatelessWidget {
  const _ScanButton({required this.scanning, required this.onPressed});

  final bool scanning;
  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) {
    return FloatingActionButton.extended(
      onPressed: onPressed,
      icon: scanning
          ? const SizedBox(
              width: 16,
              height: 16,
              child: CircularProgressIndicator(strokeWidth: 2),
            )
          : const Icon(Icons.radar),
      label: Text(scanning ? 'Scanning…' : 'Scan'),
    );
  }
}

/// A scan in flight. It reports elapsed wall clock only — it never claims a stage the
/// server did not confirm.
class _ScanBanner extends StatelessWidget {
  const _ScanBanner({required this.startedAt});

  final DateTime? startedAt;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Container(
      padding: const EdgeInsets.fromLTRB(12, 10, 12, 12),
      decoration: BoxDecoration(
        color: desk.info.withValues(alpha: 0.08),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: desk.info.withValues(alpha: 0.30)),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Row(
            children: <Widget>[
              SizedBox(
                width: 14,
                height: 14,
                child: CircularProgressIndicator(
                  strokeWidth: 2,
                  color: desk.info,
                ),
              ),
              const SizedBox(width: 9),
              Expanded(
                child: Text(
                  'Scanning the market — downloading the session and ranking it.',
                  style: TextStyle(
                    fontSize: 12,
                    fontWeight: FontWeight.w600,
                    height: 1.4,
                    color: desk.textPrimary,
                  ),
                ),
              ),
              const SizedBox(width: 8),
              StreamBuilder<int>(
                stream: Stream<int>.periodic(
                  const Duration(seconds: 1),
                  (tick) => tick,
                ),
                builder: (context, _) {
                  final started = startedAt;
                  final elapsed = started == null
                      ? 0
                      : DateTime.now().difference(started).inSeconds;

                  return Text(
                    formatElapsedSeconds(elapsed),
                    style: TextStyle(fontSize: 11, color: desk.textMuted),
                  );
                },
              ),
            ],
          ),
          const SizedBox(height: 10),
          ClipRRect(
            borderRadius: BorderRadius.circular(2),
            child: LinearProgressIndicator(minHeight: 3, color: desk.info),
          ),
        ],
      ),
    );
  }
}

/// A scan that did not finish. The book on screen is untouched, and the line says so
/// instead of implying the market moved.
class _ScanFailureNotice extends StatelessWidget {
  const _ScanFailureNotice({
    required this.error,
    required this.onRetry,
    required this.onDismiss,
  });

  final DeskApiException error;
  final VoidCallback onRetry;
  final VoidCallback onDismiss;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Container(
      padding: const EdgeInsets.fromLTRB(12, 10, 8, 6),
      decoration: BoxDecoration(
        color: desk.caution.withValues(alpha: 0.10),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: desk.caution.withValues(alpha: 0.35)),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Icon(Icons.error_outline, size: 16, color: desk.caution),
          const SizedBox(width: 8),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: <Widget>[
                Text(
                  '${error.friendlyTitle} — the scan did not finish',
                  style: TextStyle(
                    fontSize: 12,
                    fontWeight: FontWeight.w600,
                    height: 1.4,
                    color: desk.textPrimary,
                  ),
                ),
                const SizedBox(height: 2),
                Text(
                  error.friendlyMessage,
                  style: TextStyle(
                    fontSize: 11,
                    height: 1.45,
                    color: desk.textMuted,
                  ),
                ),
                Row(
                  children: <Widget>[
                    TextButton(
                      onPressed: onRetry,
                      style: TextButton.styleFrom(
                        visualDensity: VisualDensity.compact,
                      ),
                      child: const Text('Try again'),
                    ),
                    TextButton(
                      onPressed: onDismiss,
                      style: TextButton.styleFrom(
                        visualDensity: VisualDensity.compact,
                      ),
                      child: const Text('Dismiss'),
                    ),
                  ],
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _RefreshNotice extends StatelessWidget {
  const _RefreshNotice({required this.error, required this.onRetry});

  final DeskApiException error;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Container(
      padding: const EdgeInsets.fromLTRB(12, 10, 12, 10),
      decoration: BoxDecoration(
        color: desk.caution.withValues(alpha: 0.10),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: desk.caution.withValues(alpha: 0.35)),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Icon(Icons.sync_problem, size: 16, color: desk.caution),
          const SizedBox(width: 8),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: <Widget>[
                Text(
                  '${error.friendlyTitle} — showing the last book that loaded',
                  style: TextStyle(
                    fontSize: 12,
                    fontWeight: FontWeight.w600,
                    height: 1.4,
                    color: desk.textPrimary,
                  ),
                ),
                const SizedBox(height: 2),
                Text(
                  error.friendlyMessage,
                  style: TextStyle(
                    fontSize: 11,
                    height: 1.45,
                    color: desk.textMuted,
                  ),
                ),
              ],
            ),
          ),
          TextButton(
            onPressed: onRetry,
            style: TextButton.styleFrom(visualDensity: VisualDensity.compact),
            child: const Text('Retry'),
          ),
        ],
      ),
    );
  }
}

/// What the desk itself flagged about the data behind this book.
class _WarningsPanel extends StatelessWidget {
  const _WarningsPanel({required this.warnings});

  final List<String> warnings;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return SectionCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Row(
            children: <Widget>[
              Icon(Icons.report_outlined, size: 16, color: desk.caution),
              const SizedBox(width: 8),
              Text(
                'Data the desk flagged',
                style: TextStyle(
                  fontSize: 13,
                  fontWeight: FontWeight.w600,
                  color: desk.textPrimary,
                ),
              ),
            ],
          ),
          const SizedBox(height: 6),
          for (final warning in warnings)
            Padding(
              padding: const EdgeInsets.only(bottom: 4),
              child: Text(
                '· $warning',
                style: TextStyle(
                  fontSize: 12,
                  height: 1.45,
                  color: desk.textMuted,
                ),
              ),
            ),
        ],
      ),
    );
  }
}

/// Which model priced this book, and when the phone read it.
class _ProvenanceFooter extends StatelessWidget {
  const _ProvenanceFooter({required this.run, required this.fetchedAt});

  final SignalRun run;
  final DateTime fetchedAt;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final provenance = run.provenance;
    final parts = <String>[
      if (provenance != null)
        'Priced by ${provenance.engine}/${provenance.model}',
      if (provenance != null) '${provenance.retryCount} retries',
      if (provenance?.promptTokens != null)
        '${formatInteger(provenance!.promptTokens)} prompt tokens',
      if (run.reused) 'answered from the stored book',
      'read at ${formatTimestamp(fetchedAt.toUtc().toIso8601String())} Manila',
    ];

    return Text(
      parts.join(' · '),
      style: TextStyle(fontSize: 10, height: 1.5, color: desk.textFaint),
    );
  }
}

/// The stored sessions, newest first. An empty result means "newest", not "cancel".
class _DateSheet extends StatelessWidget {
  const _DateSheet({required this.dates, required this.selected});

  final List<DateOption> dates;
  final String? selected;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return ListView(
      shrinkWrap: true,
      padding: const EdgeInsets.fromLTRB(8, 0, 8, 20),
      children: <Widget>[
        Padding(
          padding: const EdgeInsets.fromLTRB(14, 4, 14, 8),
          child: Text(
            'Stored sessions',
            style: TextStyle(
              fontSize: 16,
              fontWeight: FontWeight.w600,
              color: desk.textPrimary,
            ),
          ),
        ),
        ListTile(
          title: const Text('Newest session'),
          subtitle: const Text('Follow the desk again'),
          selected: selected == null,
          onTap: () => Navigator.of(context).pop(''),
        ),
        for (final option in dates)
          ListTile(
            title: Text(formatWeekday(option.date)),
            subtitle: Text(
              <String>[
                if (option.hasSignalRun) 'book stored',
                if (option.hasMarketSnapshot) 'tape stored',
                if (!option.hasSignalRun && !option.hasMarketSnapshot)
                  'nothing stored',
              ].join(' · '),
            ),
            selected: option.date == selected,
            onTap: () => Navigator.of(context).pop(option.date),
          ),
      ],
    );
  }
}
