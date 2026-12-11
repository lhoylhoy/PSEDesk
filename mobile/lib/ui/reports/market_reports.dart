import 'package:material_ui/material_ui.dart';

import '../../core/formatters.dart';
import '../../core/horizons.dart';
import '../../core/plain_advice.dart';
import '../../data/desk_api.dart';
import '../../models/macro_event.dart';
import '../../models/screener.dart';
import '../../models/ticker_history.dart';
import '../desk_theme.dart';
import '../widgets/desk_widgets.dart';
import 'report_widgets.dart';

/// The events the run prompt was told are coming: `GET /api/signals/macro-calendar`.
///
/// The calendar is read by the model, so this screen exists to show the reader the same thing the
/// model was handed — not a separate macro feed with its own opinions.
class MacroCalendarPage extends StatelessWidget {
  const MacroCalendarPage({super.key, required this.api});

  final DeskApi api;

  @override
  Widget build(BuildContext context) {
    return ReportPage<List<MacroCalendarEvent>>(
      title: 'Macro calendar',
      subtitle: 'What the desk knew was coming',
      load: api.macroCalendar,
      buildBody: (context, events) => _body(context, events),
    );
  }

  List<Widget> _body(BuildContext context, List<MacroCalendarEvent> events) {
    if (events.isEmpty) {
      return <Widget>[
        const EmptyPanel(
          title: 'Nothing on the calendar',
          message:
              'The desk ran with an empty calendar, which means no scheduled print influenced '
              'the book. Add events from the terminal if this looks wrong.',
        ),
      ];
    }

    final upcoming = events.where((event) => event.daysUntil > 0).toList();
    final due = events.where((event) => event.daysUntil <= 0).toList();

    return <Widget>[
      if (upcoming.isNotEmpty) ...<Widget>[
        ReportSection(
          title: 'Coming up',
          icon: Icons.event_outlined,
          note: 'The days-until figure is counted against the Manila trading day on the server.',
          child: Column(
            children: <Widget>[
              for (final event in upcoming) _MacroRow(event: event),
            ],
          ),
        ),
        const SizedBox(height: 12),
      ],
      if (due.isNotEmpty)
        ReportSection(
          title: 'Due or already past',
          icon: Icons.event_available_outlined,
          note:
              'Kept on the list because a print that landed inside the holding window still '
              'explains the tape.',
          child: Column(
            children: <Widget>[
              for (final event in due) _MacroRow(event: event),
            ],
          ),
        ),
    ];
  }
}

class _MacroRow extends StatelessWidget {
  const _MacroRow({required this.event});

  final MacroCalendarEvent event;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final high = event.impact.toUpperCase() == 'HIGH';

    return Padding(
      padding: const EdgeInsets.only(bottom: 12),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: <Widget>[
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: <Widget>[
                    Text(
                      event.title.isEmpty ? event.category : event.title,
                      style: TextStyle(
                        fontSize: 13,
                        fontWeight: FontWeight.w600,
                        height: 1.35,
                        color: desk.textPrimary,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      '${formatWeekday(event.eventDate)}'
                      '${event.category.isEmpty ? '' : ' · ${event.category}'}'
                      '${event.source.isEmpty ? '' : ' · ${event.source}'}',
                      style: TextStyle(fontSize: 11, color: desk.textFaint),
                    ),
                  ],
                ),
              ),
              const SizedBox(width: 8),
              DeskPill(
                label: event.daysUntil > 0
                    ? 'in ${event.daysUntil}d'
                    : (event.daysUntil == 0 ? 'today' : '${-event.daysUntil}d ago'),
                tone: high ? DeskTone.caution : DeskTone.neutral,
              ),
            ],
          ),
          if (event.notes.isNotEmpty) ...<Widget>[
            const SizedBox(height: 5),
            Text(
              event.notes,
              style: TextStyle(fontSize: 11, height: 1.5, color: desk.textMuted),
            ),
          ],
        ],
      ),
    );
  }
}

/// The valuation-and-factor universe for one session: `GET /api/research/screener`.
///
/// A lookup table, not a book: no verdict, no size, no rank requirement. The desk publishes the
/// rows with the sector medians it read them against, so nothing here is recomputed on the phone.
class ScreenerPage extends StatefulWidget {
  const ScreenerPage({
    super.key,
    required this.api,
    this.initialHorizon = Horizon.month,
  });

  final DeskApi api;
  final Horizon initialHorizon;

  @override
  State<ScreenerPage> createState() => _ScreenerPageState();
}

class _ScreenerPageState extends State<ScreenerPage> {
  late Horizon _horizon = widget.initialHorizon;
  final TextEditingController _query = TextEditingController();
  String? _sector;

  @override
  void dispose() {
    _query.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return ReportPage<ScreenerUniverseResponse>(
      key: ValueKey<String>('screener-${_horizon.wire}'),
      title: 'Screener',
      subtitle: '${_horizon.meta.label} book · valuations and factors, unranked',
      header: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          HorizonStrip(
            selected: _horizon,
            onChanged: (horizon) => setState(() => _horizon = horizon),
          ),
          const SizedBox(height: 8),
          TextField(
            controller: _query,
            onChanged: (_) => setState(() {}),
            textInputAction: TextInputAction.search,
            decoration: InputDecoration(
              isDense: true,
              hintText: 'Filter by ticker or company',
              prefixIcon: const Icon(Icons.filter_list, size: 18),
              suffixIcon: _query.text.isEmpty
                  ? null
                  : IconButton(
                      onPressed: () => setState(_query.clear),
                      icon: const Icon(Icons.close, size: 16),
                      tooltip: 'Clear filter',
                    ),
            ),
          ),
        ],
      ),
      load: () => widget.api.screener(_horizon),
      buildBody: (context, universe) => _body(universe),
    );
  }

  List<Widget> _body(ScreenerUniverseResponse universe) {
    if (universe.isEmpty) {
      return <Widget>[
        const EmptyPanel(
          title: 'No screener rows for this session',
          message:
              'The screen publishes rows only for a session that has stored fundamentals and a '
              'close. An empty table means the session is not stored yet.',
        ),
      ];
    }

    final needle = _query.text.trim().toLowerCase();
    final rows = universe.rows.where((row) {
      final matchesSector = _sector == null || row.sector == _sector;
      final matchesText =
          needle.isEmpty ||
          row.ticker.toLowerCase().contains(needle) ||
          row.companyName.toLowerCase().contains(needle);
      return matchesSector && matchesText;
    }).toList(growable: false);

    return <Widget>[
      ReportSection(
        title: 'Session',
        icon: Icons.table_chart_outlined,
        note:
            '${formatInteger(universe.rows.length)} names in the universe, '
            '${formatInteger(rows.length)} shown. Sector medians travel with the rows.',
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: <Widget>[
            MetricWrap(
              stats: <DeskStat>[
                DeskStat(label: 'As of', value: formatDate(universe.asOfDate)),
                DeskStat(
                  label: 'Sectors',
                  value: formatInteger(universe.sectors.length),
                ),
                DeskStat(
                  label: 'Foreign flow',
                  value: universe.foreignFlowSource ?? dash,
                  hint: universe.foreignFlowSource == null
                      ? 'no upstream reported'
                      : null,
                ),
              ],
            ),
            if (universe.sectors.isNotEmpty) ...<Widget>[
              const SizedBox(height: 10),
              _SectorFilter(
                sectors: universe.sectors,
                selected: _sector,
                onChanged: (sector) => setState(() => _sector = sector),
              ),
            ],
          ],
        ),
      ),
      if (universe.sectorMedians.isNotEmpty) ...<Widget>[
        const SizedBox(height: 12),
        ReportSection(
          title: 'Sector medians',
          icon: Icons.balance,
          note: 'What each name’s valuation tag was measured against.',
          child: Column(
            children: <Widget>[
              for (final median in universe.sectorMedians)
                KeyValueRow(
                  label:
                      '${median.sector} · ${formatInteger(median.stockCount)} names'
                      '${median.sectorQuadrant == null ? '' : ' · ${median.sectorQuadrant}'}',
                  value:
                      'PE ${formatDecimal(median.medianPeRatio, 1)} · '
                      'PB ${formatDecimal(median.medianPbRatio, 2)}',
                  note:
                      'ROE ${formatPercent(median.medianRoePct, signed: false)} · yield '
                      '${formatPercent(median.medianDividendYieldPct, signed: false)} · '
                      '63d RS ${formatPercent(median.medianRs63dPct)}',
                ),
            ],
          ),
        ),
      ],
      if (rows.isEmpty)
        const Padding(
          padding: EdgeInsets.only(top: 12),
          child: EmptyPanel(
            title: 'Nothing matches that filter',
            message:
                'The table is stored; the filter is the reason the list is empty. Clear it to '
                'see the whole universe.',
          ),
        )
      else
        for (final row in rows) ...<Widget>[
          const SizedBox(height: 12),
          _ScreenerCard(row: row),
        ],
    ];
  }
}

/// Sector chips plus an "all" chip, so the filter is always reversible.
class _SectorFilter extends StatelessWidget {
  const _SectorFilter({
    required this.sectors,
    required this.selected,
    required this.onChanged,
  });

  final List<String> sectors;
  final String? selected;
  final ValueChanged<String?> onChanged;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    Widget chip(String label, bool isSelected, VoidCallback onTap) {
      return ChoiceChip(
        label: Text(label),
        selected: isSelected,
        showCheckmark: false,
        onSelected: (_) => onTap(),
        labelStyle: TextStyle(
          fontSize: 11,
          color: isSelected ? desk.page : desk.textMuted,
        ),
        selectedColor: desk.textPrimary,
        backgroundColor: desk.surface,
        side: BorderSide(color: isSelected ? desk.textPrimary : desk.line),
        visualDensity: VisualDensity.compact,
      );
    }

    return SizedBox(
      height: 32,
      child: ListView(
        scrollDirection: Axis.horizontal,
        children: <Widget>[
          chip('All sectors', selected == null, () => onChanged(null)),
          const SizedBox(width: 6),
          for (final sector in sectors) ...<Widget>[
            chip(sector, selected == sector, () => onChanged(sector)),
            const SizedBox(width: 6),
          ],
        ],
      ),
    );
  }
}

/// One screener name. Everything printed is a stored figure with its own unit.
class _ScreenerCard extends StatelessWidget {
  const _ScreenerCard({required this.row});

  final ScreenerStockRow row;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return SectionCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: <Widget>[
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: <Widget>[
                    Row(
                      children: <Widget>[
                        Text(
                          row.ticker,
                          style: TextStyle(
                            fontSize: 14,
                            fontWeight: FontWeight.w700,
                            letterSpacing: 0.2,
                            color: desk.textPrimary,
                          ),
                        ),
                        const SizedBox(width: 8),
                        Flexible(
                          child: Wrap(
                            spacing: 6,
                            runSpacing: 4,
                            crossAxisAlignment: WrapCrossAlignment.center,
                            children: <Widget>[
                              if (row.latestRank != null)
                                DeskPill(
                                  label: 'rank ${row.latestRank}',
                                  tone: DeskTone.info,
                                ),
                              DeskPill(
                                label: row.relativeValuationTag,
                                tone: switch (row.relativeValuationTag) {
                                  'DISCOUNT' => DeskTone.positive,
                                  'PREMIUM' => DeskTone.caution,
                                  _ => DeskTone.neutral,
                                },
                              ),
                            ],
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 3),
                    Text(
                      '${row.companyName}'
                      '${row.sector.isEmpty ? '' : ' · ${row.sector}'}',
                      style: TextStyle(fontSize: 11, color: desk.textFaint),
                    ),
                  ],
                ),
              ),
              const SizedBox(width: 8),
              Column(
                crossAxisAlignment: CrossAxisAlignment.end,
                children: <Widget>[
                  Text(
                    formatPrice(row.closePrice),
                    style: TextStyle(
                      fontSize: 14,
                      fontWeight: FontWeight.w600,
                      color: desk.textPrimary,
                      fontFeatures: const <FontFeature>[
                        FontFeature.tabularFigures(),
                      ],
                    ),
                  ),
                  Text(
                    formatDeltaPercent(row.changePct),
                    style: TextStyle(
                      fontSize: 11,
                      fontWeight: FontWeight.w600,
                      color: desk.tone(toneForPercent(row.changePct)),
                    ),
                  ),
                ],
              ),
            ],
          ),
          const SizedBox(height: 10),
          MetricWrap(
            minWidth: 78,
            stats: <DeskStat>[
              DeskStat(
                label: 'PE',
                value: formatDecimal(row.peRatio, 1),
                hint: row.peVsSectorMedianPct == null
                    ? null
                    : '${formatDeltaPercent(row.peVsSectorMedianPct)} vs sector',
              ),
              DeskStat(
                label: 'PB',
                value: formatDecimal(row.pbRatio, 2),
                hint: row.pbVsSectorMedianPct == null
                    ? null
                    : '${formatDeltaPercent(row.pbVsSectorMedianPct)} vs sector',
              ),
              DeskStat(
                label: 'ROE',
                value: formatPercent(row.roePct, signed: false),
              ),
              DeskStat(
                label: '63d RS',
                value: formatPercent(row.relativeStrength63d),
                tone: toneForPercent(row.relativeStrength63d),
              ),
              DeskStat(label: 'RSI 14', value: formatDecimal(row.rsi14, 1)),
              DeskStat(
                label: 'Turnover 20d',
                value: formatCompactPeso(row.avgTurnover20dPhp),
                tone: row.passesLiquidityFloor
                    ? DeskTone.neutral
                    : DeskTone.caution,
                hint: row.passesLiquidityFloor ? 'above floor' : 'below floor',
              ),
            ],
          ),
          const SizedBox(height: 8),
          Text(
            <String>[
              if (row.weinsteinStage != null) row.weinsteinStage!,
              if (row.sectorQuadrant != null) row.sectorQuadrant!,
              if (row.trailingDividendYieldPct != null)
                'yield ${formatPercent(row.trailingDividendYieldPct, signed: false)}',
              if (row.trapFlags.isNotEmpty) row.trapFlags.join(' · '),
            ].join(' · '),
            style: TextStyle(fontSize: 10, height: 1.5, color: desk.textFaint),
          ),
        ],
      ),
    );
  }
}

/// Every session a name was published in: `GET /api/signals/ticker/{symbol}/history`.
///
/// Plans are stored as they were published, so a row is a point-in-time record — which is what
/// makes the drift column mean something.
class TickerHistoryPage extends StatefulWidget {
  const TickerHistoryPage({
    super.key,
    required this.api,
    this.initialTicker,
    this.initialHorizon = Horizon.week,
  });

  final DeskApi api;
  final String? initialTicker;
  final Horizon initialHorizon;

  @override
  State<TickerHistoryPage> createState() => _TickerHistoryPageState();
}

class _TickerHistoryPageState extends State<TickerHistoryPage> {
  late Horizon _horizon = widget.initialHorizon;
  late final TextEditingController _field = TextEditingController(
    text: widget.initialTicker ?? '',
  );
  String? _ticker;

  @override
  void initState() {
    super.initState();
    final initial = widget.initialTicker?.trim().toUpperCase();
    _ticker = initial == null || initial.isEmpty ? null : initial;
  }

  @override
  void dispose() {
    _field.dispose();
    super.dispose();
  }

  void _submit() {
    final value = _field.text.trim().toUpperCase();
    if (value.isEmpty) {
      return;
    }

    FocusScope.of(context).unfocus();
    setState(() => _ticker = value);
  }

  @override
  Widget build(BuildContext context) {
    final ticker = _ticker;

    return Scaffold(
      appBar: AppBar(titleSpacing: 0, title: const Text('Ticker history')),
      body: ticker == null
          ? ListView(
              padding: const EdgeInsets.fromLTRB(14, 8, 14, 28),
              children: <Widget>[
                _searchField(),
                const SizedBox(height: 16),
                const EmptyPanel(
                  title: 'Pick a ticker',
                  message:
                      'Type a ticker to see every session the desk published it in, with the '
                      'plan as it was written and how it ended.',
                ),
              ],
            )
          : ReportPage<TickerHistory>(
              key: ValueKey<String>('history-$ticker-${_horizon.wire}'),
              title: 'Ticker history',
              subtitle: '$ticker · ${_horizon.meta.label} book',
              embedded: true,
              header: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: <Widget>[
                  _searchField(),
                  const SizedBox(height: 8),
                  HorizonStrip(
                    selected: _horizon,
                    onChanged: (horizon) => setState(() => _horizon = horizon),
                  ),
                ],
              ),
              load: () => widget.api.tickerHistory(ticker, _horizon),
              buildBody: (context, history) => _body(history),
            ),
    );
  }

  Widget _searchField() {
    return TextField(
      controller: _field,
      onSubmitted: (_) => _submit(),
      textCapitalization: TextCapitalization.characters,
      textInputAction: TextInputAction.search,
      decoration: InputDecoration(
        isDense: true,
        hintText: 'Ticker, e.g. JFC',
        prefixIcon: const Icon(Icons.tag, size: 18),
        suffixIcon: TextButton(
          onPressed: _submit,
          child: const Text('Read'),
        ),
      ),
    );
  }

  List<Widget> _body(TickerHistory history) {
    if (history.points.isEmpty) {
      return <Widget>[
        EmptyPanel(
          title: '${history.ticker} was never published in this book',
          message:
              'The desk has no stored pick for this name and horizon. That is a complete '
              'answer — the screen ranked the market and did not publish it.',
        ),
      ];
    }

    return <Widget>[
      ReportSection(
        title: history.companyName,
        icon: Icons.business_outlined,
        note:
            '${formatInteger(history.points.length)} stored session'
            '${history.points.length == 1 ? '' : 's'}'
            '${history.sector.isEmpty ? '' : ' · ${history.sector}'}',
        child: const SizedBox.shrink(),
      ),
      for (final point in history.points) ...<Widget>[
        const SizedBox(height: 10),
        _HistoryRow(point: point),
      ],
    ];
  }
}

/// One published session: the plan as written, the drift word, and how it ended.
class _HistoryRow extends StatelessWidget {
  const _HistoryRow({required this.point});

  final TickerHistoryPoint point;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final driftTone = switch (point.driftStatus) {
      'UPGRADED' => DeskTone.positive,
      'DOWNGRADED' => DeskTone.negative,
      'NEW' => DeskTone.info,
      _ => DeskTone.neutral,
    };

    return SectionCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Row(
            children: <Widget>[
              Text(
                'rank ${point.rank}',
                style: TextStyle(
                  fontSize: 13,
                  fontWeight: FontWeight.w700,
                  color: desk.textPrimary,
                ),
              ),
              const SizedBox(width: 8),
              if (point.driftStatus.isNotEmpty) ...<Widget>[
                DeskPill(label: point.driftStatus, tone: driftTone),
                const SizedBox(width: 8),
              ],
              Expanded(
                child: Text(
                  formatWeekday(point.runDate),
                  maxLines: 1,
                  textAlign: TextAlign.end,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(fontSize: 11, color: desk.textFaint),
                ),
              ),
            ],
          ),
          const SizedBox(height: 8),
          MetricWrap(
            minWidth: 74,
            stats: <DeskStat>[
              DeskStat(label: 'Entry', value: formatPrice(point.entryPrice)),
              DeskStat(label: 'Stop', value: formatPrice(point.stopLoss)),
              DeskStat(label: 'Target', value: formatPrice(point.targetPrice)),
              DeskStat(
                label: 'R:R',
                value: formatRatio(point.netRiskRewardRatio),
                hint: 'net of fees',
              ),
              DeskStat(
                label: 'Win prob',
                value: formatPercent(point.winProbability, digits: 0, signed: false),
              ),
              DeskStat(
                label: 'EV',
                value: formatR(point.expectedValueR),
                tone: toneForR(point.expectedValueR),
              ),
              DeskStat(
                label: 'Outcome',
                value: point.realizedNetR == null
                    ? point.outcomeStatus
                    : formatR(point.realizedNetR),
                tone: toneForR(point.realizedNetR),
                hint: point.edgeVerdict.isEmpty ? null : point.edgeVerdict,
              ),
            ],
          ),
        ],
      ),
    );
  }
}
