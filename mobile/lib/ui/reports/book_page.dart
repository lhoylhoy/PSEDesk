import 'package:material_ui/material_ui.dart';

import '../../core/formatters.dart';
import '../../core/plain_advice.dart';
import '../../data/desk_api.dart';
import '../../models/portfolio_summary.dart';
import '../desk_theme.dart';
import '../widgets/desk_widgets.dart';
import 'report_widgets.dart';

/// The paper book, marked to the latest stored session: `GET /api/portfolio`.
///
/// Read-only here by design: this screen reports the blotter and the desk's own exit
/// instructions. Recording, trimming and closing a trade stay on the operator console, where the
/// write is deliberate.
class BookPage extends StatelessWidget {
  const BookPage({super.key, required this.api});

  final DeskApi api;

  @override
  Widget build(BuildContext context) {
    return ReportPage<PortfolioSummary>(
      title: 'The book',
      subtitle: 'Paper blotter · marked to the latest stored close',
      load: api.portfolio,
      buildBody: (context, book) => _body(context, book),
    );
  }

  List<Widget> _body(BuildContext context, PortfolioSummary book) {
    final desk = DeskColors.of(context);

    if (book.isUntouched) {
      return <Widget>[
        EmptyPanel(
          title: 'The blotter is empty',
          message:
              'No paper position has been recorded on this desk yet. Starting capital is '
              '${formatCompactPeso(book.account.startingCapitalPhp)} and every peso is still cash. '
              'Recording a trade is an operator action, so it stays on the terminal.',
        ),
      ];
    }

    return <Widget>[
      ReportSection(
        title: 'Risk posture',
        icon: Icons.shield_outlined,
        trailing: DeskPill(
          label: book.riskPosture,
          tone: statusTone(book.riskPosture),
        ),
        note:
            'The posture is the server’s own read of the drawdown from the equity high-water '
            'mark, not a client guess. NORMAL funds new risk; DEFENSIVE halves it; HALTED stops it.',
        child: MetricWrap(
          stats: <DeskStat>[
            DeskStat(
              label: 'Equity',
              value: formatCompactPeso(book.totalEquityPhp),
            ),
            DeskStat(
              label: 'Drawdown',
              value: formatPercent(book.drawdownPct, signed: false),
              tone: (book.drawdownPct ?? 0) > 0
                  ? DeskTone.caution
                  : DeskTone.neutral,
            ),
            DeskStat(
              label: 'Peak equity',
              value: formatCompactPeso(book.peakEquityPhp),
            ),
            DeskStat(
              label: 'Open heat',
              value: formatPercent(book.openHeatPct, signed: false),
              tone: (book.openHeatPct ?? 0) > 6
                  ? DeskTone.caution
                  : DeskTone.neutral,
              hint:
                  'cap ${formatPercent(book.account.maxPortfolioHeatPct, signed: false)}',
            ),
            DeskStat(
              label: 'Cash',
              value: formatCompactPeso(book.account.cashBalancePhp),
            ),
            DeskStat(
              label: 'Invested',
              value: formatCompactPeso(book.investedCapitalPhp),
            ),
            DeskStat(
              label: 'Open risk',
              value: formatCompactPeso(book.openRiskPhp),
            ),
          ],
        ),
      ),
      if (book.alerts.isNotEmpty) ...<Widget>[
        const SizedBox(height: 12),
        ReportSection(
          title: 'Exit alerts for this session',
          icon: Icons.notification_important_outlined,
          note: 'Written by the desk from the session’s OHLC, not by this screen.',
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: <Widget>[
              for (final alert in book.alerts)
                Padding(
                  padding: const EdgeInsets.only(bottom: 4),
                  child: Text(
                    '· $alert',
                    style: TextStyle(
                      fontSize: 12,
                      height: 1.5,
                      color: desk.textMuted,
                    ),
                  ),
                ),
            ],
          ),
        ),
      ],
      const SizedBox(height: 12),
      _RealizedSection(book: book),
      ..._positionsAndClosed(book),
    ];
  }
}

/// The settled record. An em dash means the figure does not exist yet, not that it is zero.
class _RealizedSection extends StatelessWidget {
  const _RealizedSection({required this.book});

  final PortfolioSummary book;

  @override
  Widget build(BuildContext context) {
    return ReportSection(
      title: 'Realized record',
      icon: Icons.account_balance_wallet_outlined,
      note: 'Every peso here is net of both legs.',
      child: MetricWrap(
        stats: <DeskStat>[
          DeskStat(
            label: 'Realized P&L',
            value: formatCompactPeso(book.realizedNetPnlPhp),
            tone: toneForR(book.realizedNetPnlPhp),
          ),
          DeskStat(
            label: 'Unrealized P&L',
            value: formatCompactPeso(book.unrealizedNetPnlPhp),
            tone: toneForR(book.unrealizedNetPnlPhp),
          ),
          DeskStat(
            label: 'Closed trades',
            value: formatInteger(book.closedTrades),
          ),
          DeskStat(
            label: 'Win rate',
            value: formatPercent(book.winRate, digits: 0, signed: false),
            tone: toneForPercent(
              book.winRate == null ? null : book.winRate! - 50,
            ),
          ),
          DeskStat(
            label: 'Expectancy',
            value: formatR(book.expectancyR),
            tone: toneForR(book.expectancyR),
          ),
          DeskStat(
            label: 'Profit factor',
            value: formatRatio(book.profitFactor),
          ),
          DeskStat(
            label: 'Payoff',
            value: formatRatio(book.payoffRatio),
            hint: 'avg win ÷ avg loss',
          ),
        ],
      ),
    );
  }
}

List<Widget> _positionsAndClosed(PortfolioSummary book) {
  return <Widget>[
    if (book.sectorExposure != null && book.sectorExposure!.isNotEmpty) ...<Widget>[
      const SizedBox(height: 12),
      _ExposureSection(exposure: book.sectorExposure!),
    ],
    if (book.positions.isNotEmpty) ...<Widget>[
      const SizedBox(height: 12),
      for (final position in book.positions) ...<Widget>[
        PositionCard(position: position),
        const SizedBox(height: 10),
      ],
    ],
    if (book.closed.isNotEmpty) ...<Widget>[
      const SizedBox(height: 2),
      ReportSection(
        title: 'Closed trades',
        icon: Icons.receipt_long_outlined,
        note: 'Newest first, as stored.',
        child: Column(
          children: <Widget>[
            for (final trade in book.closed.take(20))
              KeyValueRow(
                label:
                    '${trade.ticker} · opened ${formatDate(trade.openedDate)} · '
                    'closed ${formatDate(trade.closedDate)}',
                value: formatCompactPeso(trade.realizedNetPnlPhp),
                tone: toneForR(trade.realizedNetPnlPhp),
                note:
                    '${formatInteger(trade.shares)} sh · '
                    '${formatPrice(trade.entryPrice)} → ${formatPrice(trade.exitPrice)}'
                    '${trade.realizedNetR == null ? '' : ' · ${formatR(trade.realizedNetR)}'}'
                    '${trade.notes.isEmpty ? '' : '\n${trade.notes}'}',
              ),
          ],
        ),
      ),
    ],
  ];
}

/// One sector against its caps.
class _ExposureSection extends StatelessWidget {
  const _ExposureSection({required this.exposure});

  final List<SectorExposure> exposure;

  @override
  Widget build(BuildContext context) {
    return ReportSection(
      title: 'Sector exposure',
      icon: Icons.pie_chart_outline,
      note:
          'The desk caps a single sector on both pesos and name count, so a cluster cannot become '
          'the whole book by accident.',
      child: Column(
        children: <Widget>[
          for (final sector in exposure)
            BarRow(
              label:
                  '${sector.sector} · ${formatInteger(sector.positionCount)} of '
                  '${sector.maxPositionsPerSector ?? dash} names',
              value:
                  '${formatPercent(sector.exposurePct, signed: false)} / '
                  '${formatPercent(sector.maxSectorExposurePct, signed: false)}',
              fraction: sector.capUsed,
              tone: (sector.capUsed ?? 0) >= 1
                  ? DeskTone.negative
                  : ((sector.capUsed ?? 0) >= 0.8
                        ? DeskTone.caution
                        : DeskTone.neutral),
            ),
        ],
      ),
    );
  }
}

/// One open position, marked to the last stored close, with the desk's exit instruction.
class PositionCard extends StatelessWidget {
  const PositionCard({super.key, required this.position});

  final OpenPosition position;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final actionTone = switch (position.action) {
      'STOP_BREACHED' => DeskTone.negative,
      'TARGET_REACHED' => DeskTone.positive,
      'MOVE_STOP_TO_BREAKEVEN' || 'TRAIL_STOP_EMA20' || 'TRAIL_STOP_SMA50' =>
        DeskTone.caution,
      'TIME_STOP_DUE' => DeskTone.negative,
      _ => DeskTone.neutral,
    };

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
                          position.ticker,
                          style: TextStyle(
                            fontSize: 14,
                            fontWeight: FontWeight.w700,
                            letterSpacing: 0.2,
                            color: desk.textPrimary,
                          ),
                        ),
                        const SizedBox(width: 8),
                        DeskPill(
                          label: position.edgeVerdict,
                          tone: position.edgeVerdict == 'TRADE'
                              ? DeskTone.positive
                              : DeskTone.caution,
                        ),
                      ],
                    ),
                    const SizedBox(height: 3),
                    Text(
                      '${formatInteger(position.shares)} sh @ '
                      '${formatPrice(position.entryPrice)} · '
                      '${formatDate(position.openedDate)} · '
                      '${position.sessionsHeld} session'
                      '${position.sessionsHeld == 1 ? '' : 's'} held',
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
                    formatR(position.unrealizedNetR),
                    style: TextStyle(
                      fontSize: 15,
                      fontWeight: FontWeight.w700,
                      color: desk.tone(toneForR(position.unrealizedNetR)),
                      fontFeatures: const <FontFeature>[
                        FontFeature.tabularFigures(),
                      ],
                    ),
                  ),
                  Text(
                    formatCompactPeso(position.unrealizedNetPnlPhp),
                    style: TextStyle(
                      fontSize: 11,
                      color: desk.tone(toneForR(position.unrealizedNetPnlPhp)),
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
              DeskStat(label: 'Last', value: formatPrice(position.lastPrice)),
              DeskStat(
                label: 'Stop now',
                value: formatPrice(position.currentStopLoss),
                hint: 'initial ${formatPrice(position.initialStopLoss)}',
              ),
              DeskStat(
                label: 'Break-even',
                value: formatPrice(position.breakEvenStopPrice),
                hint: 'fee-paid',
              ),
              DeskStat(label: 'Target', value: formatPrice(position.targetPrice)),
              DeskStat(
                label: 'EMA20',
                value: formatPrice(position.ema20),
                hint: position.pyramidCount == 0
                    ? null
                    : '${position.pyramidCount} pyramid add(s)',
              ),
            ],
          ),
          if (position.action.isNotEmpty && position.action != 'HOLD') ...<Widget>[
            const SizedBox(height: 8),
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: <Widget>[
                DeskPill(label: position.action, tone: actionTone),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    position.actionNote,
                    style: TextStyle(
                      fontSize: 11,
                      height: 1.5,
                      color: desk.textMuted,
                    ),
                  ),
                ),
              ],
            ),
          ],
          if (position.recommendedTrimShares > 0) ...<Widget>[
            const SizedBox(height: 6),
            Text(
              'A legal half-trim is ${formatInteger(position.recommendedTrimShares)} shares '
              '(whole board lots on both legs). Trimming happens on the terminal.',
              style: TextStyle(fontSize: 10, height: 1.5, color: desk.textFaint),
            ),
          ],
        ],
      ),
    );
  }
}
