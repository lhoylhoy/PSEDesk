import 'package:material_ui/material_ui.dart';

import '../../core/formatters.dart';
import '../../core/plain_advice.dart';
import '../../models/signal_item.dart';
import '../../models/trade_plan.dart';
import '../desk_theme.dart';
import '../widgets/desk_widgets.dart';

/// Opens the whole why for one signal: the thesis, the four-step plan, the server's
/// order ticket, the odds, the pre-mortem, the technicals and the filings.
///
/// A sheet rather than a page, so the list stays behind it and a reader keeps their
/// place. Every figure printed here is server-owned; the app only lays it out.
Future<void> showSignalDetailSheet(BuildContext context, SignalItem item) {
  return showModalBottomSheet<void>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    showDragHandle: true,
    builder: (sheetContext) => DraggableScrollableSheet(
      expand: false,
      initialChildSize: 0.92,
      minChildSize: 0.5,
      maxChildSize: 0.97,
      builder: (scrollContext, controller) => ListView(
        controller: controller,
        padding: const EdgeInsets.fromLTRB(18, 0, 18, 32),
        children: _sheetSections(scrollContext, item),
      ),
    ),
  );
}

List<Widget> _sheetSections(BuildContext context, SignalItem item) {
  return <Widget>[
    _SheetHeader(item: item),
    const SizedBox(height: 14),
    if (item.thesis.isNotEmpty)
      _Section(
        title: 'Why the desk likes it',
        child: Text(item.thesis, style: _prose(context)),
      ),
    _PlanBlock(item: item),
    if (item.orderTicket != null) _TicketBlock(ticket: item.orderTicket!),
    _OddsBlock(item: item),
    if (item.bearCase.isNotEmpty)
      _Section(
        title: 'What would prove this wrong',
        child: Text(item.bearCase, style: _prose(context)),
      ),
    if (item.metrics != null) _MetricsBlock(item: item),
    if (item.disclosures.isNotEmpty) _DisclosuresBlock(item: item),
    if (item.citations.isNotEmpty)
      _Section(
        title: 'Playbook sections cited',
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: <Widget>[
            for (final citation in item.citations)
              Padding(
                padding: const EdgeInsets.only(bottom: 4),
                child: Text('· $citation', style: _prose(context, size: 12)),
              ),
          ],
        ),
      ),
    Text(
      'Research tooling only, not investment advice. This app is a reader: nothing here '
      'places an order, and every level comes from the desk, not from the phone.',
      style: _prose(context, size: 11, color: DeskColors.of(context).textFaint),
    ),
  ];
}

/// Muted prose at the desk's reading size, so the sheet keeps one voice.
TextStyle _prose(BuildContext context, {double size = 13, Color? color}) {
  return TextStyle(
    fontSize: size,
    height: 1.55,
    color: color ?? DeskColors.of(context).textMuted,
  );
}

/// Tabular figures, so a column of prices lines up.
TextStyle _figure(BuildContext context, {double size = 14, Color? color}) {
  return TextStyle(
    fontSize: size,
    fontWeight: FontWeight.w600,
    color: color ?? DeskColors.of(context).textPrimary,
    fontFeatures: const <FontFeature>[FontFeature.tabularFigures()],
  );
}

/// One titled card. The bottom margin lives here so every section breathes equally.
class _Section extends StatelessWidget {
  const _Section({required this.title, required this.child});

  final String title;
  final Widget child;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Padding(
      padding: const EdgeInsets.only(bottom: 12),
      child: SectionCard(
        child: Column(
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
            const SizedBox(height: 8),
            child,
          ],
        ),
      ),
    );
  }
}

/// The name, the book it came from, and the verdict the server already decided.
class _SheetHeader extends StatelessWidget {
  const _SheetHeader({required this.item});

  final SignalItem item;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final verdict = describePlainVerdict(item.edgeVerdict);
    final where = <String>[
      item.ticker,
      if (item.sector.isNotEmpty) item.sector,
      'rank ${item.rank}',
      describeDriftStatus(item.driftStatus).toLowerCase(),
    ].join(' · ');

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: <Widget>[
        Text(
          item.companyName,
          style: TextStyle(
            fontSize: 20,
            fontWeight: FontWeight.w600,
            height: 1.25,
            letterSpacing: -0.3,
            color: desk.textPrimary,
          ),
        ),
        const SizedBox(height: 4),
        Text(where, style: TextStyle(fontSize: 12, color: desk.textFaint)),
        const SizedBox(height: 10),
        Wrap(
          spacing: 6,
          runSpacing: 6,
          children: <Widget>[
            DeskPill(label: verdict.label, tone: verdict.tone),
            if (item.trapFlags.isNotEmpty)
              DeskPill(
                label: describeTrapFlag(item.trapFlags.first),
                tone: DeskTone.caution,
                icon: Icons.warning_amber_rounded,
              ),
            if (item.outcomeStatus != 'OPEN')
              DeskPill(
                label:
                    '${item.outcomeStatus.replaceAll('_', ' ').toLowerCase()} '
                    '${formatR(item.realizedNetR)}',
                tone: item.outcomeStatus.contains('WIN')
                    ? DeskTone.positive
                    : DeskTone.negative,
              ),
          ],
        ),
        const SizedBox(height: 8),
        Text(
          verdict.explanation,
          style: _prose(context, size: 12, color: desk.textSubtle),
        ),
      ],
    );
  }
}

/// The four steps in the order a reader uses them.
class _PlanBlock extends StatelessWidget {
  const _PlanBlock({required this.item});

  final SignalItem item;

  @override
  Widget build(BuildContext context) {
    final plan = item.wavePlan;
    final timing = plan == null
        ? null
        : describeEntryTiming(
            plan.entryStatus,
            idealBuyPrice: plan.idealBuyPrice,
            maxChasePrice: plan.maxChasePrice,
          );

    return _Section(
      title: 'The plan, in four steps',
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          _Leg(
            index: 1,
            label: 'Buy in this band',
            value: plan == null
                ? formatPrice(item.entryPrice)
                : '${formatPrice(plan.idealBuyPrice)} – ${formatPrice(plan.maxChasePrice)}',
            detail: timing?.detail,
          ),
          _Leg(
            index: 2,
            label: 'Cut the loss here',
            value: formatPrice(plan?.cutLossPrice ?? item.stopLoss),
            detail:
                'If it closes below this the setup failed. No averaging down.',
          ),
          _Leg(
            index: 3,
            label: 'Lock break-even at',
            value: formatPrice(plan?.lockBreakEvenTriggerPrice),
            detail: 'When the price gets here, raise the stop to the fee-paid break-even.',
          ),
          _Leg(
            index: 4,
            label: 'Ride or trail to the target',
            value: formatPrice(plan?.targetPrice ?? item.targetPrice),
            detail: plan?.trailStopPrice == null
                ? null
                : 'Trail the stop at ${formatPrice(plan!.trailStopPrice)} once the wave is in place.',
            last: true,
          ),
          if (timing != null) ...<Widget>[
            const SizedBox(height: 10),
            DeskPill(label: timing.label, tone: timing.tone),
          ],
        ],
      ),
    );
  }
}

class _Leg extends StatelessWidget {
  const _Leg({
    required this.index,
    required this.label,
    required this.value,
    this.detail,
    this.last = false,
  });

  final int index;
  final String label;
  final String value;
  final String? detail;
  final bool last;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Padding(
      padding: EdgeInsets.only(bottom: last ? 0 : 10),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Container(
            width: 20,
            height: 20,
            alignment: Alignment.center,
            decoration: BoxDecoration(
              color: desk.surfaceHigh,
              shape: BoxShape.circle,
              border: Border.all(color: desk.line),
            ),
            child: Text(
              '$index',
              style: TextStyle(
                fontSize: 11,
                fontWeight: FontWeight.w600,
                color: desk.textSubtle,
              ),
            ),
          ),
          const SizedBox(width: 10),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: <Widget>[
                Text(
                  label,
                  style: TextStyle(
                    fontSize: 12,
                    height: 1.4,
                    color: desk.textSubtle,
                  ),
                ),
                const SizedBox(height: 2),
                Text(value, style: _figure(context)),
                if (detail != null) ...<Widget>[
                  const SizedBox(height: 2),
                  Text(
                    detail!,
                    style: _prose(context, size: 11, color: desk.textFaint),
                  ),
                ],
              ],
            ),
          ),
        ],
      ),
    );
  }
}

/// The server's ticket, rendered verbatim but explained: what the order costs, what
/// it risks after both legs of fees, and how the desk wants it worked.
class _TicketBlock extends StatelessWidget {
  const _TicketBlock({required this.ticket});

  final OrderTicket ticket;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final shares = ticket.shares;
    final headline = shares == 0
        ? 'The account has no size for this plan right now, so the ticket funds zero shares.'
        : 'Buy ${formatInteger(shares)} shares '
              '(${formatInteger(ticket.lots)} × ${formatInteger(ticket.boardLotSize)} board lot) '
              'for about ${formatPrice(ticket.buyOutlayPhp)} including fees.';

    return _Section(
      title: 'The order, sized by the desk',
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Text(headline, style: _prose(context, color: desk.textPrimary)),
          const SizedBox(height: 12),
          Wrap(
            spacing: 18,
            runSpacing: 12,
            children: <Widget>[
              DeskStat(
                label: 'Cash needed',
                value: formatPrice(ticket.buyOutlayPhp),
              ),
              DeskStat(
                label: 'Risk after fees',
                value: formatPrice(ticket.netRiskPhp),
                tone: DeskTone.negative,
              ),
              DeskStat(
                label: 'Reward after fees',
                value: formatPrice(ticket.netRewardPhp),
                tone: DeskTone.positive,
              ),
              DeskStat(
                label: 'Break-even stop',
                value: formatPrice(ticket.breakEvenStopPrice),
              ),
              DeskStat(
                label: 'Risk budget',
                value: formatPrice(ticket.riskBudgetPhp),
              ),
              if (ticket.effectiveRiskPct != null)
                DeskStat(
                  label: 'Risk used',
                  value: formatPercent(
                    ticket.effectiveRiskPct,
                    digits: 2,
                    signed: false,
                  ),
                  hint: ticket.riskGovernor?.toLowerCase(),
                ),
              if (ticket.advParticipationPct != null)
                DeskStat(
                  label: 'Of daily volume',
                  value: formatPercent(
                    ticket.advParticipationPct,
                    digits: 2,
                    signed: false,
                  ),
                ),
            ],
          ),
          if (ticket.executionGuidance != null) ...<Widget>[
            const SizedBox(height: 12),
            Text(
              'Working the order: ${ticket.executionGuidance!.replaceAll('_', ' ').toLowerCase()}.',
              style: _prose(context, size: 12, color: desk.textSubtle),
            ),
          ],
          for (final warning in ticket.warnings) ...<Widget>[
            const SizedBox(height: 6),
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: <Widget>[
                Icon(Icons.info_outline, size: 14, color: desk.caution),
                const SizedBox(width: 6),
                Expanded(
                  child: Text(
                    warning,
                    style: _prose(context, size: 12, color: desk.textSubtle),
                  ),
                ),
              ],
            ),
          ],
        ],
      ),
    );
  }
}

/// The odds the desk computed — never the model's own confidence.
class _OddsBlock extends StatelessWidget {
  const _OddsBlock({required this.item});

  final SignalItem item;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final expectedValue = item.expectedValueR;

    return _Section(
      title: 'The odds',
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Text(
            describeWinChance(item.winProbability, item.breakEvenWinRate),
            style: _prose(context, color: desk.textPrimary),
          ),
          const SizedBox(height: 12),
          Wrap(
            spacing: 18,
            runSpacing: 12,
            children: <Widget>[
              DeskStat(
                label: 'Chance it pays',
                value: item.winProbability == null
                    ? dash
                    : formatPercent(
                        item.winProbability! * 100,
                        digits: 0,
                        signed: false,
                      ),
              ),
              DeskStat(
                label: 'Break-even chance',
                value: item.breakEvenWinRate == null
                    ? dash
                    : formatPercent(
                        item.breakEvenWinRate! * 100,
                        digits: 0,
                        signed: false,
                      ),
              ),
              DeskStat(
                label: 'Expected value',
                value: formatR(expectedValue),
                tone: (expectedValue ?? 0) > 0
                    ? DeskTone.positive
                    : DeskTone.negative,
              ),
              DeskStat(
                label: 'Net R:R',
                value: formatRatio(item.netRiskRewardRatio),
                hint: item.riskRewardRatio == null
                    ? null
                    : '${formatRatio(item.riskRewardRatio)} before fees',
              ),
              if (item.quarterKellyFraction != null)
                DeskStat(
                  label: 'Kelly stake',
                  value: formatPercent(
                    item.quarterKellyFraction! * 100,
                    digits: 2,
                    signed: false,
                  ),
                ),
              if (item.convictionScore > 0)
                DeskStat(
                  label: 'Conviction',
                  value: item.convictionScore.toStringAsFixed(0),
                  hint: describeConviction(item.convictionScore),
                ),
            ],
          ),
        ],
      ),
    );
  }
}

/// The deterministic technical picture, folded one level down.
class _MetricsBlock extends StatelessWidget {
  const _MetricsBlock({required this.item});

  final SignalItem item;

  @override
  Widget build(BuildContext context) {
    final metrics = item.metrics!;

    return _Section(
      title: 'The technical picture',
      child: Wrap(
        spacing: 18,
        runSpacing: 12,
        children: <Widget>[
          DeskStat(label: 'Close', value: formatPrice(metrics.closePrice)),
          DeskStat(
            label: 'Today',
            value: formatDeltaPercent(metrics.changePct, digits: 2),
            tone: (metrics.changePct ?? 0) >= 0
                ? DeskTone.positive
                : DeskTone.negative,
          ),
          DeskStat(
            label: 'RSI (14)',
            value: metrics.rsi14?.toStringAsFixed(1) ?? dash,
          ),
          DeskStat(label: 'EMA 20', value: formatPrice(metrics.ema20)),
          DeskStat(label: 'SMA 50', value: formatPrice(metrics.sma50)),
          DeskStat(label: 'SMA 150', value: formatPrice(metrics.sma150)),
          DeskStat(label: 'SMA 200', value: formatPrice(metrics.sma200)),
          DeskStat(label: 'ATR (14)', value: formatPrice(metrics.atr14)),
          DeskStat(
            label: '52-week high',
            value: formatPrice(metrics.week52High),
          ),
          DeskStat(
            label: 'Weinstein stage',
            value: orDash(metrics.weinsteinStage),
          ),
          DeskStat(
            label: '20-day turnover',
            value: formatCompactPeso(metrics.avgTurnover20dPhp),
            hint: 'The desk requires at least ₱5M',
          ),
          DeskStat(
            label: 'Volume vs 20d',
            value: metrics.volumeRatioVs20d == null
                ? dash
                : '${metrics.volumeRatioVs20d!.toStringAsFixed(2)}×',
          ),
          DeskStat(
            label: 'Foreign flow today',
            value: metrics.netForeignTodayPhp == null
                ? dash
                : formatCompactPeso(metrics.netForeignTodayPhp),
            hint: metrics.netForeignTodayPhp == null ? 'unreported' : null,
          ),
          if (metrics.trailingDividendYieldPct != null)
            DeskStat(
              label: 'Dividend yield',
              value: formatPercent(
                metrics.trailingDividendYieldPct,
                digits: 2,
                signed: false,
              ),
            ),
        ],
      ),
    );
  }
}

/// Classified PSE Edge filings, with the trap badges that matter.
class _DisclosuresBlock extends StatelessWidget {
  const _DisclosuresBlock({required this.item});

  final SignalItem item;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final shown = item.disclosures.take(8).toList(growable: false);

    return _Section(
      title: 'Recent filings',
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          for (final disclosure in shown)
            Padding(
              padding: const EdgeInsets.only(bottom: 10),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: <Widget>[
                  Text(disclosure.headline, style: _prose(context, size: 12)),
                  const SizedBox(height: 3),
                  Wrap(
                    spacing: 8,
                    runSpacing: 4,
                    crossAxisAlignment: WrapCrossAlignment.center,
                    children: <Widget>[
                      Text(
                        formatDate(disclosure.date),
                        style: _metaStyle(desk),
                      ),
                      Text(
                        disclosure.category.replaceAll('_', ' ').toLowerCase(),
                        style: _metaStyle(desk),
                      ),
                      if (disclosure.trapFlag != null &&
                          disclosure.trapFlag != 'NONE')
                        DeskPill(
                          label: describeTrapFlag(disclosure.trapFlag!),
                          tone: disclosure.isHardTrap
                              ? DeskTone.negative
                              : DeskTone.caution,
                        ),
                    ],
                  ),
                ],
              ),
            ),
          if (item.disclosures.length > shown.length)
            Text(
              '+ ${item.disclosures.length - shown.length} more in the stored session',
              style: _metaStyle(desk),
            ),
        ],
      ),
    );
  }
}

TextStyle _metaStyle(DeskColors desk) {
  return TextStyle(fontSize: 11, color: desk.textFaint);
}
