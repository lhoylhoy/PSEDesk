import 'package:material_ui/material_ui.dart';

import '../core/formatters.dart';
import '../core/horizons.dart';
import '../core/plain_advice.dart';
import '../data/desk_api.dart';
import '../data/desk_api_exception.dart';
import '../models/research.dart';
import '../models/trade_plan.dart';
import '../state/desk_controller.dart' show unawaited;
import 'desk_theme.dart';
import 'widgets/desk_widgets.dart';

/// On-demand research for one name: the same plan the screen would price, read
/// without waiting for the nightly run.
///
/// Two things this page deliberately does not do: it never guesses a ticker the
/// catalog does not list, and it never turns an unreported level into a level. If the
/// desk has no plan for the name, the page says so in a sentence.
class ResearchPage extends StatefulWidget {
  const ResearchPage({super.key, required this.api});

  final DeskApi api;

  @override
  State<ResearchPage> createState() => _ResearchPageState();
}

class _ResearchPageState extends State<ResearchPage> {
  final TextEditingController _query = TextEditingController();
  final TextEditingController _averageCost = TextEditingController();
  final TextEditingController _shares = TextEditingController();

  Horizon _horizon = Horizon.week;
  List<CatalogStock> _catalog = const <CatalogStock>[];
  bool _catalogLoading = true;
  bool _catalogFailed = false;
  bool _busy = false;
  String? _searched;
  TickerResearch? _result;
  DeskApiException? _error;

  @override
  void initState() {
    super.initState();
    unawaited(_loadCatalog());
  }

  @override
  void dispose() {
    _query.dispose();
    _averageCost.dispose();
    _shares.dispose();
    super.dispose();
  }

  /// The catalog is a convenience, not a requirement: if it fails, ticker search
  /// still works and the page simply offers no name suggestions.
  Future<void> _loadCatalog() async {
    try {
      final stocks = await widget.api.catalog();
      if (!mounted) {
        return;
      }
      setState(() {
        _catalog = stocks;
        _catalogLoading = false;
        _catalogFailed = false;
      });
    } on DeskApiException {
      if (!mounted) {
        return;
      }
      setState(() {
        _catalogLoading = false;
        _catalogFailed = true;
      });
    }
  }

  Future<void> _search([String? symbol]) async {
    final text = (symbol ?? _query.text).trim();
    if (text.isEmpty) {
      setState(() {
        _error = null;
        _result = null;
        _searched = null;
      });
      return;
    }

    if (symbol != null) {
      _query.text = symbol;
    }

    setState(() {
      _busy = true;
      _error = null;
      _searched = text.toUpperCase();
    });

    try {
      final research = await widget.api.research(
        text,
        horizon: _horizon,
        averageCost: double.tryParse(_averageCost.text.trim()),
        shares: int.tryParse(_shares.text.trim()),
      );
      if (!mounted) {
        return;
      }
      setState(() => _result = research);
    } on DeskApiException catch (error) {
      if (!mounted) {
        return;
      }
      setState(() {
        _result = null;
        _error = error;
      });
    } finally {
      if (mounted) {
        setState(() => _busy = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Scaffold(
      appBar: AppBar(
        title: const Text('Research a name'),
        leading: const BackButton(),
      ),
      body: ListView(
        padding: const EdgeInsets.fromLTRB(14, 8, 14, 28),
        children: <Widget>[
          _QueryCard(
            query: _query,
            averageCost: _averageCost,
            shares: _shares,
            horizon: _horizon,
            busy: _busy,
            onHorizon: (horizon) => setState(() => _horizon = horizon),
            onSearch: () => _search(),
          ),
          const SizedBox(height: 12),
          if (_error != null) ...<Widget>[
            FailurePanel(error: _error!, onRetry: () => _search(_searched)),
            const SizedBox(height: 12),
          ],
          if (_result != null) ...<Widget>[
            _ResearchResult(result: _result!),
            const SizedBox(height: 12),
          ],
          if (_result == null && _error == null) ...<Widget>[
            _Suggestions(
              catalog: _catalog,
              catalogLoading: _catalogLoading,
              catalogFailed: _catalogFailed,
              onPick: (ticker) => _search(ticker),
            ),
            const SizedBox(height: 12),
          ],
          Text(
            'Research tooling only, not investment advice. Levels are priced from the desk’s own '
            'series; the app adds no number of its own.',
            style: TextStyle(fontSize: 11, height: 1.5, color: desk.textFaint),
          ),
        ],
      ),
    );
  }
}

/// The form: what to look up, which book to price it for, and the optional
/// "I already own it" pair (average cost and share count).
class _QueryCard extends StatelessWidget {
  const _QueryCard({
    required this.query,
    required this.averageCost,
    required this.shares,
    required this.horizon,
    required this.busy,
    required this.onHorizon,
    required this.onSearch,
  });

  final TextEditingController query;
  final TextEditingController averageCost;
  final TextEditingController shares;
  final Horizon horizon;
  final bool busy;
  final ValueChanged<Horizon> onHorizon;
  final VoidCallback onSearch;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return SectionCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          TextField(
            controller: query,
            textCapitalization: TextCapitalization.characters,
            autocorrect: false,
            textInputAction: TextInputAction.search,
            onSubmitted: (_) => onSearch(),
            decoration: InputDecoration(
              hintText: 'Ticker or company name, e.g. SM or Ayala',
              prefixIcon: const Icon(Icons.search, size: 18),
              suffixIcon: IconButton(
                tooltip: 'Look it up',
                icon: const Icon(Icons.arrow_forward, size: 18),
                onPressed: busy ? null : onSearch,
              ),
            ),
          ),
          const SizedBox(height: 10),
          SizedBox(
            height: 32,
            child: ListView.separated(
              scrollDirection: Axis.horizontal,
              itemCount: Horizon.values.length,
              separatorBuilder: (context, index) => const SizedBox(width: 6),
              itemBuilder: (context, index) {
                final option = Horizon.values[index];
                final selected = option == horizon;

                return ChoiceChip(
                  label: Text(option.meta.label),
                  selected: selected,
                  showCheckmark: false,
                  onSelected: (_) => onHorizon(option),
                  labelStyle: TextStyle(
                    fontSize: 12,
                    color: selected ? desk.page : desk.textMuted,
                  ),
                  selectedColor: desk.textPrimary,
                  backgroundColor: desk.surfaceHigh,
                  side: BorderSide(
                    color: selected ? desk.textPrimary : desk.line,
                  ),
                  visualDensity: VisualDensity.compact,
                );
              },
            ),
          ),
          const SizedBox(height: 6),
          Text(
            '${horizon.meta.friendlyTitle} · ${horizon.meta.holding}',
            style: TextStyle(fontSize: 11, height: 1.4, color: desk.textFaint),
          ),
          const SizedBox(height: 12),
          Row(
            children: <Widget>[
              Expanded(
                child: TextField(
                  controller: averageCost,
                  keyboardType: const TextInputType.numberWithOptions(
                    decimal: true,
                  ),
                  decoration: const InputDecoration(
                    labelText: 'Average cost (optional)',
                    hintText: '₱12.34',
                    isDense: true,
                  ),
                ),
              ),
              const SizedBox(width: 8),
              Expanded(
                child: TextField(
                  controller: shares,
                  keyboardType: TextInputType.number,
                  decoration: const InputDecoration(
                    labelText: 'Shares (optional)',
                    hintText: '1000',
                    isDense: true,
                  ),
                ),
              ),
            ],
          ),
          const SizedBox(height: 6),
          Text(
            'Add your average cost and the desk answers the holder’s question — hold, cut, '
            'move the stop to break-even, or trim.',
            style: TextStyle(fontSize: 11, height: 1.4, color: desk.textFaint),
          ),
          if (busy) ...<Widget>[
            const SizedBox(height: 12),
            Row(
              children: <Widget>[
                const SizedBox(
                  width: 14,
                  height: 14,
                  child: CircularProgressIndicator(strokeWidth: 2),
                ),
                const SizedBox(width: 8),
                Text(
                  'Pricing the plan from the live series…',
                  style: TextStyle(fontSize: 12, color: desk.textMuted),
                ),
              ],
            ),
          ],
        ],
      ),
    );
  }
}

/// The answer: levels, odds, the AI thesis, and — when a cost was supplied — the
/// holder's exit instruction.
class _ResearchResult extends StatelessWidget {
  const _ResearchResult({required this.result});

  final TickerResearch result;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final plan = result.plan;
    final verdict = describePlainVerdict(result.edgeVerdict);
    final where = <String>[
      result.ticker,
      if (result.sector.isNotEmpty) result.sector,
      horizonFromWire(result.horizon).meta.label,
    ].join(' · ');

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: <Widget>[
        SectionCard(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: <Widget>[
              Text(
                result.companyName,
                style: TextStyle(
                  fontSize: 18,
                  fontWeight: FontWeight.w600,
                  height: 1.25,
                  letterSpacing: -0.3,
                  color: desk.textPrimary,
                ),
              ),
              const SizedBox(height: 3),
              Text(
                '${where.isEmpty ? result.ticker : where} · as of ${formatDate(result.asOfDate)}',
                style: TextStyle(fontSize: 11, color: desk.textFaint),
              ),
              const SizedBox(height: 10),
              Wrap(
                spacing: 6,
                runSpacing: 6,
                children: <Widget>[
                  DeskPill(label: verdict.label, tone: verdict.tone),
                  DeskPill(
                    label: result.dataSource == 'live'
                        ? 'Priced live'
                        : 'From the stored session',
                    tone: result.dataSource == 'live'
                        ? DeskTone.info
                        : DeskTone.neutral,
                  ),
                  if (!result.inCatalog)
                    const DeskPill(
                      label: 'Not in the catalog',
                      tone: DeskTone.caution,
                    ),
                  if (!result.passesLiquidityFloor)
                    const DeskPill(
                      label: 'Thin volume',
                      tone: DeskTone.caution,
                    ),
                  for (final flag in result.trapFlags)
                    DeskPill(
                      label: describeTrapFlag(flag),
                      tone: DeskTone.negative,
                      icon: Icons.warning_amber_rounded,
                    ),
                ],
              ),
              const SizedBox(height: 12),
              Wrap(
                spacing: 18,
                runSpacing: 12,
                children: <Widget>[
                  DeskStat(label: 'Buy', value: formatPrice(plan.entryPrice)),
                  DeskStat(
                    label: 'Target',
                    value: formatPrice(plan.targetPrice),
                  ),
                  DeskStat(
                    label: 'Cut-loss',
                    value: formatPrice(plan.stopLoss),
                  ),
                  DeskStat(
                    label: 'Net R:R',
                    value: formatRatio(plan.netRiskRewardRatio),
                  ),
                  DeskStat(
                    label: '20-day turnover',
                    value: formatCompactPeso(result.avgTurnover20dPhp),
                  ),
                ],
              ),
              const SizedBox(height: 10),
              Text(
                describeWinChance(
                  result.winProbability,
                  result.breakEvenWinRate,
                ),
                style: TextStyle(
                  fontSize: 12,
                  height: 1.5,
                  color: desk.textSubtle,
                ),
              ),
            ],
          ),
        ),
        if (result.positionAdvice != null) ...<Widget>[
          const SizedBox(height: 12),
          _PositionCard(advice: result.positionAdvice!),
        ],
        if (result.orderTicket != null) ...<Widget>[
          const SizedBox(height: 12),
          _TicketLine(ticket: result.orderTicket!),
        ],
        if (result.aiThesis != null && result.aiThesis!.isNotEmpty) ...<Widget>[
          const SizedBox(height: 12),
          SectionCard(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: <Widget>[
                Text(
                  'WHY THE DESK LIKES IT',
                  style: TextStyle(
                    fontSize: 10,
                    fontWeight: FontWeight.w600,
                    letterSpacing: 0.6,
                    color: desk.textFaint,
                  ),
                ),
                const SizedBox(height: 8),
                Text(
                  result.aiThesis!,
                  style: TextStyle(
                    fontSize: 13,
                    height: 1.6,
                    color: desk.textMuted,
                  ),
                ),
              ],
            ),
          ),
        ],
        if (result.bearCase.isNotEmpty) ...<Widget>[
          const SizedBox(height: 12),
          SectionCard(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: <Widget>[
                Text(
                  'WHAT WOULD PROVE THIS WRONG',
                  style: TextStyle(
                    fontSize: 10,
                    fontWeight: FontWeight.w600,
                    letterSpacing: 0.6,
                    color: desk.textFaint,
                  ),
                ),
                const SizedBox(height: 8),
                Text(
                  result.bearCase,
                  style: TextStyle(
                    fontSize: 13,
                    height: 1.6,
                    color: desk.textMuted,
                  ),
                ),
              ],
            ),
          ),
        ],
        if (result.disclosures.isNotEmpty) ...<Widget>[
          const SizedBox(height: 10),
          Text(
            '${result.disclosures.length} recent filings classified for this name.',
            style: TextStyle(fontSize: 11, color: desk.textFaint),
          ),
        ],
      ],
    );
  }
}

/// The holder's answer: what to do with a position that already exists.
class _PositionCard extends StatelessWidget {
  const _PositionCard({required this.advice});

  final PositionAdvice advice;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final tone = switch (advice.action) {
      'STOP_BREACHED' => DeskTone.negative,
      'TARGET_REACHED' => DeskTone.positive,
      'MOVE_STOP_TO_BREAKEVEN' ||
      'TRAIL_STOP_EMA20' ||
      'TRAIL_STOP_SMA50' => DeskTone.caution,
      _ => DeskTone.neutral,
    };

    return SectionCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Row(
            children: <Widget>[
              Text(
                'YOUR POSITION',
                style: TextStyle(
                  fontSize: 10,
                  fontWeight: FontWeight.w600,
                  letterSpacing: 0.6,
                  color: desk.textFaint,
                ),
              ),
              const Spacer(),
              DeskPill(
                label: advice.action.replaceAll('_', ' ').toLowerCase(),
                tone: tone,
              ),
            ],
          ),
          const SizedBox(height: 8),
          Text(
            advice.headline,
            style: TextStyle(
              fontSize: 14,
              fontWeight: FontWeight.w600,
              height: 1.35,
              color: desk.textPrimary,
            ),
          ),
          if (advice.explanation.isNotEmpty) ...<Widget>[
            const SizedBox(height: 6),
            Text(
              advice.explanation,
              style: TextStyle(
                fontSize: 12,
                height: 1.5,
                color: desk.textMuted,
              ),
            ),
          ],
          const SizedBox(height: 12),
          Wrap(
            spacing: 18,
            runSpacing: 12,
            children: <Widget>[
              DeskStat(
                label: 'Average cost',
                value: formatPrice(advice.averageCost),
              ),
              DeskStat(label: 'Now', value: formatPrice(advice.currentPrice)),
              DeskStat(
                label: 'Break-even',
                value: formatPrice(advice.breakEvenPrice),
              ),
              DeskStat(
                label: 'Suggested stop',
                value: formatPrice(advice.suggestedStopPrice),
              ),
              DeskStat(
                label: 'Suggested target',
                value: formatPrice(advice.suggestedTargetPrice),
              ),
              DeskStat(
                label: 'Net return',
                value: formatPercent(advice.netReturnPct, digits: 2),
                tone: (advice.netReturnPct ?? 0) >= 0
                    ? DeskTone.positive
                    : DeskTone.negative,
              ),
              DeskStat(label: 'Unrealised', value: formatR(advice.unrealizedR)),
              if (advice.recommendedTrimShares > 0)
                DeskStat(
                  label: 'Trim',
                  value:
                      '${formatInteger(advice.recommendedTrimShares)} shares',
                  tone: DeskTone.caution,
                ),
            ],
          ),
        ],
      ),
    );
  }
}

/// One condensed line of the server's ticket, so the reader sees the size and the
/// cash it consumes without opening the full plan.
class _TicketLine extends StatelessWidget {
  const _TicketLine({required this.ticket});

  final OrderTicket ticket;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final text = ticket.shares == 0
        ? 'The desk would size this at zero shares at the current price and band.'
        : 'At the desk’s size: ${formatInteger(ticket.shares)} shares for about '
              '${formatPrice(ticket.buyOutlayPhp)}, risking '
              '${formatPrice(ticket.netRiskPhp)} after fees.';

    return SectionCard(
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Icon(Icons.receipt_long_outlined, size: 16, color: desk.textSubtle),
          const SizedBox(width: 8),
          Expanded(
            child: Text(
              text,
              style: TextStyle(
                fontSize: 12,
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

/// Names the desk already tracks, offered as taps so nobody has to spell a ticker.
class _Suggestions extends StatelessWidget {
  const _Suggestions({
    required this.catalog,
    required this.catalogLoading,
    required this.catalogFailed,
    required this.onPick,
  });

  final List<CatalogStock> catalog;
  final bool catalogLoading;
  final bool catalogFailed;
  final ValueChanged<String> onPick;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    if (catalogFailed) {
      return const EmptyPanel(
        title: 'Name suggestions are unavailable',
        message:
            'The exchange directory could not be read, so there is no suggestion list. '
            'Typing a ticker still works — the desk looks it up directly.',
      );
    }

    if (catalogLoading && catalog.isEmpty) {
      return SectionCard(
        child: Row(
          children: <Widget>[
            const SizedBox(
              width: 14,
              height: 14,
              child: CircularProgressIndicator(strokeWidth: 2),
            ),
            const SizedBox(width: 10),
            Text(
              'Reading the exchange directory…',
              style: TextStyle(fontSize: 12, color: desk.textMuted),
            ),
          ],
        ),
      );
    }

    if (catalog.isEmpty) {
      // An empty directory is an answer, not a pending load: never leave the reader
      // watching a spinner that will not finish.
      return const EmptyPanel(
        title: 'The exchange directory is empty',
        message:
            'The desk returned no tracked names, so there is nothing to suggest. '
            'Typing a ticker still works — the desk looks it up directly.',
      );
    }

    final shown = catalog.take(12).toList(growable: false);

    return SectionCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Text(
            'TRACKED NAMES · ${catalog.length}',
            style: TextStyle(
              fontSize: 10,
              fontWeight: FontWeight.w600,
              letterSpacing: 0.6,
              color: desk.textFaint,
            ),
          ),
          const SizedBox(height: 4),
          for (final stock in shown)
            // The card paints its own background, so the tile needs its own
            // Material to keep its ink splash visible above that background.
            Material(
              type: MaterialType.transparency,
              child: ListTile(
                dense: true,
                contentPadding: EdgeInsets.zero,
                title: Text(
                  stock.companyName,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(fontSize: 13, color: desk.textPrimary),
                ),
                subtitle: Text(
                  stock.sector.isEmpty
                      ? stock.ticker
                      : '${stock.ticker} · ${stock.sector}',
                  style: TextStyle(fontSize: 11, color: desk.textFaint),
                ),
                trailing: Icon(
                  Icons.chevron_right,
                  size: 16,
                  color: desk.textFaint,
                ),
                onTap: () => onPick(stock.ticker),
              ),
            ),
          if (catalog.length > shown.length)
            Text(
              'Showing the first ${shown.length} of ${catalog.length}. Type in the box to narrow it.',
              style: TextStyle(fontSize: 11, color: desk.textFaint),
            ),
        ],
      ),
    );
  }
}
