import 'package:material_ui/material_ui.dart';

import '../../core/formatters.dart';
import '../../core/horizons.dart';
import '../../core/plain_advice.dart';
import '../../data/desk_api.dart';
import '../../models/accuracy.dart';
import '../../models/backtest.dart';
import '../../models/feed_health.dart';
import '../../models/model_report.dart';
import '../desk_theme.dart';
import '../widgets/desk_widgets.dart';
import 'report_widgets.dart';

/// Cross-horizon accuracy and readiness: `GET /api/signals/accuracy`.
///
/// One PASS/FAIL/PENDING verdict per gate, and the distinction between "we do not know" and "we
/// were wrong" is printed rather than collapsed into a 0%.
class AccuracyPage extends StatelessWidget {
  const AccuracyPage({super.key, required this.api});

  final DeskApi api;

  @override
  Widget build(BuildContext context) {
    return ReportPage<AccuracyReport>(
      title: 'Accuracy & readiness',
      subtitle: 'Every book · is the edge proven yet?',
      load: api.accuracy,
      buildBody: _body,
    );
  }

  List<Widget> _body(BuildContext context, AccuracyReport report) {
    return <Widget>[
      ReportSection(
        title: 'Overall verdict',
        icon: Icons.workspace_premium_outlined,
        note:
            'PROVEN needs every gate to pass; FAILING means one gate failed on real evidence; '
            'UNPROVEN means nothing has been measured yet.',
        trailing: DeskPill(
          label: report.overallVerdict,
          tone: statusTone(report.overallVerdict),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: <Widget>[
            MetricWrap(
              stats: <DeskStat>[
                DeskStat(label: 'As of', value: formatDate(report.asOfDate)),
                DeskStat(
                  label: 'Gates failed',
                  value: formatInteger(report.failedGateCount),
                  tone: report.failedGateCount == 0
                      ? DeskTone.neutral
                      : DeskTone.negative,
                ),
                DeskStat(
                  label: 'Books',
                  value: formatInteger(report.horizons.length),
                ),
              ],
            ),
            if (report.overallGates.isNotEmpty) ...<Widget>[
              const SizedBox(height: 10),
              for (final gate in report.overallGates)
                KeyValueRow(
                  label: gate.gate,
                  value: gate.status,
                  tone: statusTone(gate.status),
                  note: gate.detail,
                ),
            ],
          ],
        ),
      ),
      const SizedBox(height: 12),
      _MarketDirectionSection(direction: report.marketDirection),
      for (final row in report.horizons) ...<Widget>[
        const SizedBox(height: 12),
        _HorizonAccuracySection(row: row),
      ],
    ];
  }
}

/// Did the market-direction call actually call the market?
class _MarketDirectionSection extends StatelessWidget {
  const _MarketDirectionSection({required this.direction});

  final MarketDirectionAccuracy direction;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return ReportSection(
      title: 'The market call',
      icon: Icons.public,
      trailing: DeskPill(
        label: direction.measurementStatus,
        tone: statusTone(direction.measurementStatus),
      ),
      note:
          'Each stored session is re-graded against the benchmark’s own return '
          '${direction.forwardWindowSessions} stored sessions later. An unmeasured tape prints '
          'no score, because an unmeasured tape and a losing tape would both read 0%.',
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          MetricWrap(
            stats: <DeskStat>[
              DeskStat(
                label: 'Accuracy',
                value: direction.isMeasured
                    ? formatPercent(direction.accuracyPct, signed: false)
                    : dash,
                tone: direction.isMeasured
                    ? toneForPercent(
                        direction.accuracyPct == null
                            ? null
                            : direction.accuracyPct! - 50,
                      )
                    : DeskTone.neutral,
              ),
              DeskStat(
                label: 'Resolved calls',
                value: formatInteger(direction.resolvedCalls),
              ),
              DeskStat(
                label: 'Correct',
                value: formatInteger(direction.correctCalls),
              ),
              DeskStat(
                label: 'Sessions with benchmark',
                value: formatInteger(direction.sessionsWithBenchmarkReturn),
              ),
            ],
          ),
          if (direction.measurementNote.isNotEmpty) ...<Widget>[
            const SizedBox(height: 8),
            Text(
              direction.measurementNote,
              style: TextStyle(
                fontSize: 11,
                height: 1.5,
                color: desk.textFaint,
              ),
            ),
          ],
          if (direction.calls.isNotEmpty) ...<Widget>[
            const SizedBox(height: 6),
            for (final bucket in direction.calls)
              BarRow(
                label:
                    '${bucket.call} · ${formatInteger(bucket.resolvedCalls)} of '
                    '${formatInteger(bucket.calls)} graded'
                    '${bucket.isNeutral ? ' (neutral)' : ''}',
                value: formatPercent(bucket.accuracyPct, digits: 0, signed: false),
                fraction: bucket.accuracyPct == null
                    ? null
                    : bucket.accuracyPct! / 100,
                tone: toneForPercent(
                  bucket.accuracyPct == null ? null : bucket.accuracyPct! - 50,
                ),
                note:
                    'forward return ${formatPercent(bucket.averageForwardReturnPct)}',
              ),
          ],
        ],
      ),
    );
  }
}

/// One book's readiness: the live ledger, what the endorsed subset did, and every gate.
class _HorizonAccuracySection extends StatelessWidget {
  const _HorizonAccuracySection({required this.row});

  final HorizonAccuracyRow row;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final endorsed = row.endorsed;

    return ReportSection(
      title: '${row.horizon} book',
      icon: Icons.menu_book_outlined,
      trailing: DeskPill(
        label: row.verdict,
        tone: statusTone(row.verdict),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          MetricWrap(
            stats: <DeskStat>[
              DeskStat(label: 'Picks', value: formatInteger(row.totalPicks)),
              DeskStat(label: 'Graded', value: formatInteger(row.resolvedCount)),
              DeskStat(label: 'Open', value: formatInteger(row.openCount)),
              DeskStat(
                label: 'Win rate',
                value: formatPercent(row.winRate, digits: 0, signed: false),
                tone: toneForPercent(row.winRate),
              ),
              DeskStat(
                label: 'Expectancy',
                value: formatR(row.expectancyR),
                tone: toneForR(row.expectancyR),
              ),
              DeskStat(
                label: 'Brier',
                value: formatDecimal(row.brierScore, 3),
              ),
            ],
          ),
          if (endorsed != null) ...<Widget>[
            const SizedBox(height: 10),
            Text(
              'Endorsed only: ${formatInteger(endorsed.resolvedCount)} graded · '
              '${formatPercent(endorsed.winRate, digits: 0, signed: false)} · '
              '${formatR(endorsed.averageRealizedNetR)} avg · '
              '${formatR(endorsed.totalRealizedNetR)} total'
              '${endorsed.distinctTickerSessions == null ? '' : ' · ${formatInteger(endorsed.distinctTickerSessions)} independent ticker-sessions'}',
              style: TextStyle(fontSize: 11, height: 1.5, color: desk.textMuted),
            ),
          ],
          const SizedBox(height: 8),
          for (final gate in row.gates)
            KeyValueRow(
              label: gate.gate,
              value: gate.status,
              tone: statusTone(gate.status),
              note: gate.detail,
            ),
          if (row.gates.isEmpty)
            Text(
              'No gates reported for this book.',
              style: TextStyle(fontSize: 11, color: desk.textFaint),
            ),
        ],
      ),
    );
  }
}

/// The report cards on the desk's self-trained money manager: `GET /api/signals/model`.
///
/// A rejected fit is still returned — with `isActive` false — so this screen can explain why the
/// deterministic prior prices every pick instead of implying the model is winning.
class ModelPage extends StatelessWidget {
  const ModelPage({super.key, required this.api});

  final DeskApi api;

  @override
  Widget build(BuildContext context) {
    return ReportPage<List<TrainedModelSummary>>(
      title: 'Model report cards',
      subtitle: 'All four books · held-out fit against the prior',
      load: api.models,
      buildBody: (context, models) => <Widget>[
        for (final model in models) ...<Widget>[
          _ModelSection(model: model),
          const SizedBox(height: 12),
        ],
      ],
    );
  }
}

class _ModelSection extends StatelessWidget {
  const _ModelSection({required this.model});

  final TrainedModelSummary model;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final weights = model.weights;
    final worstWeight = weights
        .map((factor) => factor.normalizedImpactPct?.abs() ?? 0)
        .fold<double>(0, (a, b) => a > b ? a : b);

    return ReportSection(
      title: '${model.horizon} book',
      icon: Icons.model_training,
      trailing: DeskPill(
        label: model.isActive ? '${model.status} · ACTIVE' : model.status,
        tone: statusTone(model.status),
      ),
      note: model.priorPrices
          ? 'The deterministic prior prices this book: ${model.isActive ? 'the fit was not promoted' : 'no fit is active'}.'
          : null,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          MetricWrap(
            stats: <DeskStat>[
              DeskStat(
                label: 'Trained',
                value: formatTimestamp(model.trainedAtUtc),
                hint: model.trainEndDate == null
                    ? null
                    : 'through ${formatDate(model.trainEndDate)}',
              ),
              DeskStat(
                label: 'Train rows',
                value: formatInteger(model.trainSampleCount),
              ),
              DeskStat(
                label: 'Validation rows',
                value: formatInteger(model.validationSampleCount),
                hint: model.validationFoldCount == null
                    ? null
                    : '${model.validationFoldCount} folds · ${model.embargoBars} bar embargo',
              ),
              DeskStat(
                label: 'Brier vs prior',
                value:
                    '${formatDecimal(model.trainedBrierScore, 3)} vs '
                    '${formatDecimal(model.baselineBrierScore, 3)}',
                tone: model.brierImprovementPct == null
                    ? null
                    : (model.brierImprovementPct! > 0
                          ? DeskTone.positive
                          : DeskTone.negative),
                hint: model.brierImprovementPct == null
                    ? null
                    : '${formatDeltaPercent(model.brierImprovementPct)} better',
              ),
              DeskStat(
                label: 'Win rate (held out)',
                value: formatPercent(model.validationWinRate, digits: 0, signed: false),
                tone: toneForPercent(
                  model.validationWinRate == null
                      ? null
                      : model.validationWinRate! - 50,
                ),
              ),
              DeskStat(
                label: 'Expectancy',
                value: formatR(model.validationExpectancyR),
                tone: toneForR(model.validationExpectancyR),
              ),
              DeskStat(
                label: 'Profit factor',
                value: formatRatio(model.validationProfitFactor),
              ),
              DeskStat(
                label: 'Kelly sizing',
                value: model.optimalKellyFractionMultiplier == null
                    ? dash
                    : '×${formatDecimal(model.optimalKellyFractionMultiplier, 2)}',
                hint: '0.25 leaves Quarter-Kelly untouched',
              ),
            ],
          ),
          if (model.summary.isNotEmpty) ...<Widget>[
            const SizedBox(height: 10),
            Text(
              model.summary,
              style: TextStyle(fontSize: 12, height: 1.5, color: desk.textMuted),
            ),
          ],
          if (weights.isNotEmpty) ...<Widget>[
            const SizedBox(height: 10),
            Text(
              'WHAT IT LEANS ON',
              style: TextStyle(
                fontSize: 10,
                fontWeight: FontWeight.w600,
                letterSpacing: 0.6,
                color: desk.textFaint,
              ),
            ),
            const SizedBox(height: 6),
            for (final factor in weights)
              BarRow(
                label: factor.label,
                value: formatDeltaPercent(factor.normalizedImpactPct),
                fraction: worstWeight == 0
                    ? null
                    : (factor.normalizedImpactPct?.abs() ?? 0) / worstWeight,
                tone: (factor.normalizedImpactPct ?? 0) >= 0
                    ? DeskTone.positive
                    : DeskTone.negative,
              ),
          ],
        ],
      ),
    );
  }
}

/// A causal walk-forward replay of the horizon's own rules: `GET /api/signals/backtest`.
///
/// What the rules compounded on the real tape, fees and slippage paid, against buying and holding
/// the index over the same window. The controls only change the window, never the rules.
class BacktestPage extends StatefulWidget {
  const BacktestPage({
    super.key,
    required this.api,
    this.initialHorizon = Horizon.week,
  });

  final DeskApi api;
  final Horizon initialHorizon;

  @override
  State<BacktestPage> createState() => _BacktestPageState();
}

class _BacktestPageState extends State<BacktestPage> {
  late Horizon _horizon = widget.initialHorizon;
  int? _lookbackDays;

  static const List<(int?, String)> _windows = <(int?, String)>[
    (null, 'Server default'),
    (120, '120 sessions'),
    (250, '250 sessions'),
    (400, '400 sessions'),
  ];

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return ReportPage<BacktestResult>(
      key: ValueKey<String>('backtest-${_horizon.wire}-$_lookbackDays'),
      title: 'Backtest',
      subtitle: '${_horizon.meta.label} book · the rules replayed on real tape',
      header: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          HorizonStrip(
            selected: _horizon,
            onChanged: (horizon) => setState(() => _horizon = horizon),
          ),
          const SizedBox(height: 8),
          Wrap(
            spacing: 6,
            runSpacing: 6,
            children: <Widget>[
              for (final (days, label) in _windows)
                ChoiceChip(
                  label: Text(label),
                  selected: _lookbackDays == days,
                  showCheckmark: false,
                  onSelected: (_) => setState(() => _lookbackDays = days),
                  labelStyle: TextStyle(
                    fontSize: 11,
                    color: _lookbackDays == days ? desk.page : desk.textMuted,
                  ),
                  selectedColor: desk.textPrimary,
                  backgroundColor: desk.surface,
                  side: BorderSide(
                    color: _lookbackDays == days ? desk.textPrimary : desk.line,
                  ),
                  visualDensity: VisualDensity.compact,
                ),
            ],
          ),
        ],
      ),
      load: () => widget.api.backtest(_horizon, lookbackDays: _lookbackDays),
      buildBody: (context, result) => _backtestBody(result, desk),
    );
  }
}

/// The replay's figures, curve and round trips.
List<Widget> _backtestBody(BacktestResult result, DeskColors desk) {
  if (result.isEmpty) {
    return <Widget>[
      const EmptyPanel(
        title: 'No session could be replayed',
        message:
            'The replay needs stored tape across the whole window. An empty replay means the '
            'feed has not stored enough history yet — the desk never backtests on synthetic '
            'data.',
      ),
    ];
  }

  return <Widget>[
    ReportSection(
      title: 'Net of fees and slippage',
      icon: Icons.replay,
      note:
          'One position at a time, 1% risk, whole board lots, full round-trip fee. '
          '${formatDate(result.startDate)} → ${formatDate(result.endDate)}, '
          '${formatInteger(result.sessionsEvaluated)} sessions.',
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          MetricWrap(
            stats: <DeskStat>[
              DeskStat(
                label: 'Net return',
                value: formatPercent(result.netReturnPct),
                tone: toneForPercent(result.netReturnPct),
              ),
              DeskStat(
                label: 'Max drawdown',
                value: formatPercent(result.maxDrawdownPct, signed: false),
                tone: DeskTone.negative,
              ),
              DeskStat(label: 'CAGR', value: formatPercent(result.cagrPct)),
              DeskStat(
                label: 'Sharpe',
                value: formatDecimal(result.annualizedSharpeRatio, 2),
                hint: 'annualised, risk-free 0',
              ),
              DeskStat(
                label: 'Calmar',
                value: formatDecimal(result.calmarRatio, 2),
              ),
              DeskStat(
                label: 'Index return',
                value: formatPercent(result.benchmarkReturnPct),
                tone: toneForPercent(result.benchmarkReturnPct),
                hint: 'buy and hold',
              ),
              DeskStat(
                label: 'Excess',
                value: formatPercent(result.excessReturnPct),
                tone: toneForPercent(result.excessReturnPct),
                hint: 'after slippage',
              ),
              DeskStat(
                label: 'After slippage',
                value: formatPercent(result.netReturnAfterSlippagePct),
                tone: toneForPercent(result.netReturnAfterSlippagePct),
              ),
            ],
          ),
          const SizedBox(height: 12),
          MetricWrap(
            stats: <DeskStat>[
              DeskStat(label: 'Trades', value: formatInteger(result.totalTrades)),
              DeskStat(
                label: 'Win rate',
                value: formatPercent(result.winRate, digits: 0, signed: false),
                tone: toneForPercent(result.winRate),
              ),
              DeskStat(
                label: 'Expectancy',
                value: formatR(result.expectancyR),
                tone: toneForR(result.expectancyR),
              ),
              DeskStat(
                label: 'Profit factor',
                value: formatRatio(result.profitFactor),
              ),
              DeskStat(
                label: 'Fees paid',
                value: formatCompactPeso(result.totalFeesPaidPhp),
              ),
              DeskStat(
                label: 'Slippage',
                value: formatCompactPeso(result.totalSlippagePhp),
              ),
              DeskStat(
                label: 'Ending equity',
                value: formatCompactPeso(result.endingEquityPhp),
                hint: 'from ${formatCompactPeso(result.startingCapitalPhp)}',
              ),
            ],
          ),
        ],
      ),
    ),
    ..._curveAndTrades(result, desk),
  ];
}

/// The curve and the round trips beneath the headline figures.
List<Widget> _curveAndTrades(BacktestResult result, DeskColors desk) {
  return <Widget>[
    if (result.equityCurve.length > 1) ...<Widget>[
      const SizedBox(height: 12),
      ReportSection(
        title: 'The curve',
        icon: Icons.show_chart,
        note:
            'Solid is the replay, dashed is the same capital held in the index. Both start at '
            'the same point.',
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: <Widget>[
            SizedBox(
              height: 120,
              child: EquityCurve(
                equity: <double?>[
                  for (final point in result.equityCurve) point.equityPhp,
                ],
                benchmark: <double?>[
                  for (final point in result.equityCurve) point.benchmarkEquityPhp,
                ],
              ),
            ),
            const SizedBox(height: 6),
            Row(
              children: <Widget>[
                Expanded(
                  child: Text(
                    '${formatDate(result.startDate)} → ${formatDate(result.endDate)}',
                    style: TextStyle(fontSize: 10, color: desk.textFaint),
                  ),
                ),
                Text(
                  formatCompactPeso(result.endingEquityPhp),
                  style: TextStyle(
                    fontSize: 11,
                    fontWeight: FontWeight.w600,
                    color: desk.textPrimary,
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    ],
    if (result.trades.isNotEmpty) ...<Widget>[
      const SizedBox(height: 12),
      ReportSection(
        title: 'Round trips',
        icon: Icons.receipt_long_outlined,
        note: 'Newest first, net of both legs.',
        child: Column(
          children: <Widget>[
            for (final trade in result.trades.reversed.take(20))
              KeyValueRow(
                label:
                    '${trade.ticker} · ${formatDate(trade.entryDate)} → '
                    '${formatDate(trade.exitDate)} · ${trade.exitReason}',
                value: formatR(trade.netR),
                tone: toneForR(trade.netR),
                note:
                    '${formatInteger(trade.shares)} sh · '
                    '${formatCompactPeso(trade.netPnlPhp)} · held ${trade.barsHeld}',
              ),
          ],
        ),
      ),
    ],
  ];
}

/// A two-line equity chart: the replay solid, the benchmark dashed, one shared scale.
///
/// Painted rather than plotted: the app carries no charting dependency, and a curve that cannot
/// hide a drawdown is a few lines of geometry.
class EquityCurve extends StatelessWidget {
  const EquityCurve({super.key, required this.equity, this.benchmark});

  final List<double?> equity;
  final List<double?>? benchmark;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return CustomPaint(
      painter: _EquityCurvePainter(
        equity: equity,
        benchmark: benchmark,
        line: desk.info,
        benchmarkLine: desk.textFaint,
        grid: desk.line,
      ),
      child: const SizedBox.expand(),
    );
  }
}

class _EquityCurvePainter extends CustomPainter {
  _EquityCurvePainter({
    required this.equity,
    required this.benchmark,
    required this.line,
    required this.benchmarkLine,
    required this.grid,
  });

  final List<double?> equity;
  final List<double?>? benchmark;
  final Color line;
  final Color benchmarkLine;
  final Color grid;

  @override
  void paint(Canvas canvas, Size size) {
    final values = <double>[
      for (final value in equity) ?value,
      for (final value in benchmark ?? const <double?>[]) ?value,
    ];
    if (values.length < 2) {
      return;
    }

    var low = values.first;
    var high = values.first;
    for (final value in values) {
      if (value < low) low = value;
      if (value > high) high = value;
    }
    final span = (high - low).abs() < 0.01 ? 1.0 : high - low;

    // Two hairline guides, so a flat stretch reads as flat rather than ambiguous.
    final guide = Paint()
      ..color = grid
      ..strokeWidth = 1;
    canvas.drawLine(
      Offset(0, size.height),
      Offset(size.width, size.height),
      guide,
    );
    canvas.drawLine(Offset(0, 0), Offset(size.width, 0), guide);

    void drawSeries(List<double?> series, Paint paint, bool dashed) {
      final path = Path();
      var started = false;

      for (var index = 0; index < series.length; index++) {
        final value = series[index];
        if (value == null) {
          continue;
        }

        final dx = series.length == 1
            ? 0.0
            : size.width * (index / (series.length - 1));
        final dy = size.height - ((value - low) / span) * size.height;

        if (started) {
          path.lineTo(dx, dy);
        } else {
          path.moveTo(dx, dy);
          started = true;
        }
      }

      if (dashed) {
        _drawDashed(canvas, path, paint);
        return;
      }

      canvas.drawPath(path, paint);
    }

    final bench = benchmark;
    if (bench != null && bench.length > 1) {
      drawSeries(
        bench,
        Paint()
          ..color = benchmarkLine
          ..style = PaintingStyle.stroke
          ..strokeWidth = 1.2,
        true,
      );
    }

    drawSeries(
      equity,
      Paint()
        ..color = line
        ..style = PaintingStyle.stroke
        ..strokeWidth = 2
        ..strokeJoin = StrokeJoin.round,
      false,
    );
  }

  void _drawDashed(Canvas canvas, Path path, Paint paint) {
    const dash = 4.0;
    const gap = 4.0;

    for (final metric in path.computeMetrics()) {
      var distance = 0.0;
      while (distance < metric.length) {
        final next = distance + dash;
        canvas.drawPath(
          metric.extractPath(distance, next.clamp(0, metric.length)),
          paint,
        );
        distance = next + gap;
      }
    }
  }

  @override
  bool shouldRepaint(_EquityCurvePainter oldDelegate) {
    return oldDelegate.equity != equity ||
        oldDelegate.benchmark != benchmark ||
        oldDelegate.line != line;
  }
}

/// Which upstream answered, which degraded quietly, which is switched off:
/// `GET /api/health/feeds`.
///
/// Carries no prices and no theses — only per-feed counters, timestamps and a bounded message — so
/// it is the screen to open when a book looks wrong rather than merely empty.
class FeedHealthPage extends StatelessWidget {
  const FeedHealthPage({super.key, required this.api});

  final DeskApi api;

  @override
  Widget build(BuildContext context) {
    return ReportPage<FeedHealthReport>(
      title: 'Feed health',
      subtitle: 'What the desk is actually reading',
      load: api.feedHealth,
      buildBody: (context, report) => _body(context, report),
    );
  }

  List<Widget> _body(BuildContext context, FeedHealthReport report) {
    final desk = DeskColors.of(context);
    final config = report.configuration;

    return <Widget>[
      ReportSection(
        title: 'Overall',
        icon: Icons.sensors,
        trailing: DeskPill(
          label: feedStatusLabel(report.overallStatus),
          tone: feedStatusTone(report.overallStatus),
        ),
        note: 'Observed ${formatTimestamp(report.observedUtc)} Manila. Never cached.',
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: <Widget>[
            MetricWrap(
              stats: <DeskStat>[
                DeskStat(
                  label: 'Stored tape',
                  value: report.storedFactsAvailable
                      ? 'available'
                      : 'not readable',
                  tone: report.storedFactsAvailable
                      ? DeskTone.positive
                      : DeskTone.negative,
                ),
                DeskStat(
                  label: 'Latest session',
                  value: formatDate(report.latestStoredSessionDate),
                ),
                DeskStat(
                  label: 'Sessions stored',
                  value: formatInteger(report.storedSessionCount),
                ),
                DeskStat(
                  label: 'Feeds degraded',
                  value: formatInteger(report.degradedFeeds.length),
                  tone: report.degradedFeeds.isEmpty
                      ? DeskTone.neutral
                      : DeskTone.caution,
                ),
              ],
            ),
            if (report.storedFactsDetail != null) ...<Widget>[
              const SizedBox(height: 8),
              Text(
                report.storedFactsDetail!,
                style: TextStyle(
                  fontSize: 11,
                  height: 1.5,
                  color: desk.textFaint,
                ),
              ),
            ],
          ],
        ),
      ),
      const SizedBox(height: 12),
      ReportSection(
        title: 'What is switched on',
        icon: Icons.toggle_on_outlined,
        note:
            'An UNKNOWN feed is expected when it is switched off here, and a problem when it is '
            'not.',
        child: Column(
          children: <Widget>[
            KeyValueRow(
              label: 'PSE Edge history',
              value: config.pseEdgeHistoryEnabled ? 'enabled' : 'disabled',
              tone: config.pseEdgeHistoryEnabled
                  ? DeskTone.positive
                  : DeskTone.neutral,
            ),
            KeyValueRow(
              label: 'Quotation report templates',
              value: formatInteger(config.quotationReportTemplates),
              tone: config.quotationReportTemplates > 0
                  ? DeskTone.positive
                  : DeskTone.neutral,
              note: 'Zero means no official DQR can be parsed on this desk.',
            ),
            KeyValueRow(
              label: 'Embeddings',
              value: config.embeddingsConfigured
                  ? config.embeddingModel
                  : 'not configured',
              tone: config.embeddingsConfigured
                  ? DeskTone.positive
                  : DeskTone.caution,
              note: 'Optional: without it the desk ranks without the playbook.',
            ),
          ],
        ),
      ),
      const SizedBox(height: 12),
      _FeedsSection(report: report),
    ];
  }
}

/// One line per upstream, plus the degraded-feeds caveat.
class _FeedsSection extends StatelessWidget {
  const _FeedsSection({required this.report});

  final FeedHealthReport report;

  @override
  Widget build(BuildContext context) {
    return ReportSection(
      title: 'One line per upstream',
      icon: Icons.list_alt,
      note:
          'Counters reset when a run begins, so they describe the session an operator is asking '
          'about. The timestamps survive a quiet day with no run.',
      child: Column(
        children: <Widget>[
          for (final feed in report.feeds)
            KeyValueRow(
              label: feed.source,
              value: feedStatusLabel(feed.status),
              tone: feedStatusTone(feed.status),
              note: _feedNote(feed),
            ),
          if (report.degradedFeeds.isNotEmpty) ...<Widget>[
            const SizedBox(height: 8),
            ReportCaveat(
              message:
                  '${report.degradedFeeds.length} feed'
                  '${report.degradedFeeds.length == 1 ? '' : 's'} did not answer cleanly. A book '
                  'priced while these were down is thinner than it looks, so read its '
                  'data-quality warnings alongside this screen.',
              icon: Icons.report_outlined,
            ),
          ],
        ],
      ),
    );
  }
}

String _feedNote(FeedHealthEntry feed) {
  final parts = <String>[
    '${formatInteger(feed.successes)} ok · ${formatInteger(feed.failures)} failed · '
        '${formatInteger(feed.skips)} skipped',
    if (feed.lastItemCount > 0) 'last ${formatInteger(feed.lastItemCount)} items',
    if (feed.lastSuccessUtc != null)
      'last ok ${formatTimestamp(feed.lastSuccessUtc)}',
    if (feed.lastFailureUtc != null)
      'last failed ${formatTimestamp(feed.lastFailureUtc)}',
    if (feed.lastDetail != null) feed.lastDetail!,
  ];

  return parts.join('\n');
}

String feedStatusLabel(FeedStatus status) {
  return switch (status) {
    FeedStatus.ok => 'OK',
    FeedStatus.degraded => 'DEGRADED',
    FeedStatus.failed => 'FAILED',
    FeedStatus.unknown => 'UNKNOWN',
  };
}

DeskTone feedStatusTone(FeedStatus status) {
  return switch (status) {
    FeedStatus.ok => DeskTone.positive,
    FeedStatus.degraded => DeskTone.caution,
    FeedStatus.failed => DeskTone.negative,
    FeedStatus.unknown => DeskTone.neutral,
  };
}
