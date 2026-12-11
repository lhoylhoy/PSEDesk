import 'package:material_ui/material_ui.dart';

import '../../core/formatters.dart';
import '../../core/horizons.dart';
import '../../core/plain_advice.dart';
import '../../data/desk_api.dart';
import '../../models/desk_memory.dart';
import '../../models/funnel.dart';
import '../../models/learned_factor.dart';
import '../../models/scorecard.dart';
import '../desk_theme.dart';
import '../widgets/desk_widgets.dart';
import 'report_widgets.dart';

/// Forward-outcome scorecard: `GET /api/signals/scorecard`.
///
/// The desk grading the picks it actually published. The headline counts every pick — including
/// the `WATCH_ONLY` rows it told the reader to skip — so the endorsed-only block is printed
/// beside it: that is the only figure that answers "does following the desk make money".
class ScorecardPage extends StatefulWidget {
  const ScorecardPage({
    super.key,
    required this.api,
    this.initialHorizon = Horizon.week,
  });

  final DeskApi api;
  final Horizon initialHorizon;

  @override
  State<ScorecardPage> createState() => _ScorecardPageState();
}

class _ScorecardPageState extends State<ScorecardPage> {
  late Horizon _horizon = widget.initialHorizon;

  @override
  Widget build(BuildContext context) {
    return ReportPage<SignalScorecard>(
      key: ValueKey<String>('scorecard-${_horizon.wire}'),
      title: 'Scorecard',
      subtitle: '${_horizon.meta.label} book · graded from the stored ledger',
      header: HorizonStrip(
        selected: _horizon,
        onChanged: (horizon) => setState(() => _horizon = horizon),
      ),
      load: () => widget.api.scorecard(_horizon),
      buildBody: _body,
    );
  }

  List<Widget> _body(BuildContext context, SignalScorecard card) {
    if (card.isEmpty) {
      return <Widget>[
        EmptyPanel(
          title: 'Nothing graded for this book yet',
          message:
              'The desk grades a pick only after the tape has moved through its window, so a '
              'book priced in the last few sessions is still open. An empty scorecard is a '
              'young ledger, not a losing one.',
        ),
      ];
    }

    return <Widget>[
      ReportSection(
        title: 'Every published pick',
        icon: Icons.fact_check_outlined,
        note:
            'Counts all ${formatInteger(card.totalPicks)} picks, including the watch-only rows. '
            'Every figure is the server’s, not a re-count by this screen.',
        child: MetricWrap(
          stats: <DeskStat>[
            DeskStat(label: 'Picks', value: formatInteger(card.totalPicks)),
            DeskStat(label: 'Graded', value: formatInteger(card.resolvedCount)),
            DeskStat(label: 'Open', value: formatInteger(card.openCount)),
            DeskStat(
              label: 'Win rate',
              value: formatPercent(card.winRate, signed: false),
              tone: toneForPercent(card.winRate),
            ),
            DeskStat(
              label: 'Avg result',
              value: formatR(card.averageRealizedNetR),
              tone: toneForR(card.averageRealizedNetR),
            ),
            DeskStat(
              label: 'Expectancy',
              value: formatR(card.expectancyR),
              tone: toneForR(card.expectancyR),
            ),
            DeskStat(
              label: 'Profit factor',
              value: formatRatio(card.profitFactor),
            ),
            DeskStat(label: 'Brier', value: formatDecimal(card.brierScore, 3)),
          ],
        ),
      ),
      if (card.actionableRecord != null) ...<Widget>[
        const SizedBox(height: 12),
        _ActionableSection(record: card.actionableRecord!),
      ],
      if (card.reliability != null) ...<Widget>[
        const SizedBox(height: 12),
        _ReliabilitySection(reliability: card.reliability!),
      ],
      ..._scorecardRest(card),
    ];
  }
}

/// The lower half of the scorecard: calibration, verdicts, causes, ranking, recent picks.
List<Widget> _scorecardRest(SignalScorecard card) {
  return <Widget>[
    if (card.calibration.isNotEmpty) ...<Widget>[
      const SizedBox(height: 12),
      ReportSection(
        title: 'Did the probability mean what it said?',
        icon: Icons.percent,
        note:
            'Predicted against realized win rate per bucket, with the 95% band. At these '
            'sample sizes the band is usually wider than the gap being claimed.',
        child: Column(
          children: <Widget>[
            for (final bucket in card.calibration)
              BarRow(
                label: bucket.label,
                value:
                    '${formatPercent(bucket.predictedWinPct, digits: 0, signed: false)}'
                    ' → ${formatPercent(bucket.actualWinPct, digits: 0, signed: false)}',
                fraction: bucket.actualWinPct == null
                    ? null
                    : bucket.actualWinPct! / 100,
                tone: toneForPercent(
                  bucket.actualWinPct == null || bucket.predictedWinPct == null
                      ? null
                      : bucket.actualWinPct! - bucket.predictedWinPct!,
                ),
                note:
                    '${bucket.sampleCount} picks'
                    '${bucket.lowerBoundPct == null || bucket.upperBoundPct == null ? '' : ' · band ${formatPercent(bucket.lowerBoundPct, digits: 0, signed: false)}–${formatPercent(bucket.upperBoundPct, digits: 0, signed: false)}'}',
              ),
          ],
        ),
      ),
    ],
    if (card.verdicts.isNotEmpty) ...<Widget>[
      const SizedBox(height: 12),
      ReportSection(
        title: 'By verdict',
        icon: Icons.rule,
        note: 'The desk’s own actionability word, graded separately.',
        child: Column(
          children: <Widget>[
            for (final verdict in card.verdicts)
              KeyValueRow(
                label:
                    '${verdict.verdict} · ${formatInteger(verdict.count)} picks · '
                    '${formatInteger(verdict.resolvedCount)} graded',
                value:
                    '${formatPercent(verdict.winRate, digits: 0, signed: false)} · '
                    '${formatR(verdict.averageRealizedNetR)}',
                tone: toneForR(verdict.averageRealizedNetR),
              ),
          ],
        ),
      ),
    ],
    if (card.outcomeCauses.isNotEmpty) ...<Widget>[
      const SizedBox(height: 12),
      ReportSection(
        title: 'What actually ended these picks',
        icon: Icons.emergency_outlined,
        note: 'Worst total realized R first. The diagnosis, not a guess.',
        child: Column(
          children: <Widget>[
            for (final cause in card.outcomeCauses)
              BarRow(
                label: '${cause.cause} · ${formatInteger(cause.gradedCount)} graded',
                value: formatR(cause.totalRealizedNetR),
                fraction: _causeFraction(card.outcomeCauses, cause),
                tone: toneForR(cause.totalRealizedNetR),
                note: 'average ${formatR(cause.averageRealizedNetR)}',
              ),
          ],
        ),
      ),
    ],
    if (card.rankingQuality != null) ...<Widget>[
      const SizedBox(height: 12),
      ReportSection(
        title: 'Model order against the deterministic screen',
        icon: Icons.swap_vert,
        note:
            'Spearman compares the model’s order with the quant order among the picks it made. '
            'The top-three rows compare what each order actually earned.',
        child: Column(
          children: <Widget>[
            KeyValueRow(
              label: 'Runs measured',
              value: formatInteger(card.rankingQuality!.runsMeasured),
            ),
            KeyValueRow(
              label: 'Mean Spearman ρ',
              value: formatDecimal(card.rankingQuality!.meanSpearmanRho, 2),
            ),
            KeyValueRow(
              label:
                  'Model top 3 · ${formatInteger(card.rankingQuality!.modelTop3Resolved)} graded',
              value:
                  '${formatPercent(card.rankingQuality!.modelTop3WinRate, digits: 0, signed: false)} · '
                  '${formatR(card.rankingQuality!.modelTop3AverageRealizedNetR)}',
              tone: toneForR(card.rankingQuality!.modelTop3AverageRealizedNetR),
            ),
            KeyValueRow(
              label:
                  'Quant top 3 · ${formatInteger(card.rankingQuality!.quantTop3Resolved)} graded',
              value:
                  '${formatPercent(card.rankingQuality!.quantTop3WinRate, digits: 0, signed: false)} · '
                  '${formatR(card.rankingQuality!.quantTop3AverageRealizedNetR)}',
              tone: toneForR(card.rankingQuality!.quantTop3AverageRealizedNetR),
            ),
          ],
        ),
      ),
    ],
    if (card.recentResolved.isNotEmpty) ...<Widget>[
      const SizedBox(height: 12),
      ReportSection(
        title: 'Recently graded',
        icon: Icons.history,
        note: 'Newest first. A row graded before causes were recorded prints no cause.',
        child: Column(
          children: <Widget>[
            for (final pick in card.recentResolved.take(12))
              KeyValueRow(
                label:
                    '${pick.ticker} · ${formatDate(pick.runDate)} · ${pick.outcomeStatus}'
                    '${pick.outcomeCause.isEmpty ? '' : ' · ${pick.outcomeCause}'}',
                value: formatR(pick.realizedNetR),
                tone: toneForR(pick.realizedNetR),
                note: pick.barsHeld == null
                    ? null
                    : 'held ${pick.barsHeld} session${pick.barsHeld == 1 ? '' : 's'}'
                          '${pick.outcomeExitPrice == null ? '' : ' · exit ${formatPrice(pick.outcomeExitPrice)}'}',
              ),
          ],
        ),
      ),
    ],
    if (card.pricingRuleVersion != null || card.legacyPricingPickCount > 0) ...<Widget>[
      const SizedBox(height: 12),
      ReportCaveat(
        message:
            'Priced under rule set ${card.pricingRuleVersion ?? dash}.'
            '${card.legacyPricingPickCount == 0 ? '' : ' ${formatInteger(card.legacyPricingPickCount)} older picks stay in the headline but are history, not evidence for the current rules.'}',
        icon: Icons.straighten,
      ),
    ],
  ];
}

/// A cause's share of the worst total, so every bar shares one honest scale.
double? _causeFraction(
  List<OutcomeCauseBreakdown> causes,
  OutcomeCauseBreakdown cause,
) {
  final worst = causes
      .map((entry) => entry.totalRealizedNetR?.abs() ?? 0)
      .fold<double>(0, (a, b) => a > b ? a : b);
  final value = cause.totalRealizedNetR?.abs();

  if (value == null || worst == 0) {
    return null;
  }

  return value / worst;
}

/// The record of the picks the desk actually endorsed — the only "does it work" figure.
class _ActionableSection extends StatelessWidget {
  const _ActionableSection({required this.record});

  final ActionableRecord record;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return ReportSection(
      title: 'Endorsed picks only',
      icon: Icons.verified_outlined,
      note:
          'TRADE plus SMALL_SIZE, never WATCH_ONLY. If this block and the headline disagree, '
          'the difference is the advice the desk gave the reader to skip.',
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          MetricWrap(
            stats: <DeskStat>[
              DeskStat(label: 'Endorsed', value: formatInteger(record.picks)),
              DeskStat(label: 'Graded', value: formatInteger(record.resolvedCount)),
              DeskStat(
                label: 'Win rate',
                value: formatPercent(record.winRate, signed: false),
                tone: toneForPercent(record.winRate),
              ),
              DeskStat(
                label: 'Avg result',
                value: formatR(record.averageRealizedNetR),
                tone: toneForR(record.averageRealizedNetR),
              ),
              DeskStat(
                label: 'Total',
                value: formatR(record.totalRealizedNetR),
                tone: toneForR(record.totalRealizedNetR),
              ),
              DeskStat(
                label: 'Profit factor',
                value: formatRatio(record.profitFactor),
              ),
              DeskStat(
                label: 'Brier',
                value: formatDecimal(record.brierScore, 3),
              ),
            ],
          ),
          const SizedBox(height: 8),
          if (record.distinctTickerSessions != null)
            Text(
              '${formatInteger(record.distinctTickerSessions)} independent '
              'ticker-session${record.distinctTickerSessions == 1 ? '' : 's'}'
              '${record.distinctTickers == null ? '' : ' · ${formatInteger(record.distinctTickers)} distinct name${record.distinctTickers == 1 ? '' : 's'}'}'
              ' — a name reprinted on two sessions is two decisions; the same name twice '
              'on one session is one.',
              style: TextStyle(fontSize: 11, height: 1.5, color: desk.textFaint),
            ),
        ],
      ),
    );
  }
}

/// Does the printed probability survive contact with the tape?
class _ReliabilitySection extends StatelessWidget {
  const _ReliabilitySection({required this.reliability});

  final ForecastReliability reliability;

  @override
  Widget build(BuildContext context) {
    final value = reliability;

    return ReportSection(
      title: 'Is the forecast honest?',
      icon: Icons.science_outlined,
      note:
          'The profit Brier grades the published event: profitable after fees. The target Brier '
          'grades the narrower barrier event on the picks a barrier decided, so the gap between '
          'the two is the size of the desk’s managed-exit record.',
      child: Column(
        children: <Widget>[
          KeyValueRow(
            label: 'Forecasts graded',
            value: formatInteger(value.forecastedCount),
          ),
          KeyValueRow(
            label: 'Profit Brier (0.25 = coin flip)',
            value: formatDecimal(value.profitBrierScore, 3),
            tone: value.profitBrierScore == null
                ? null
                : (value.profitBrierScore! < 0.25
                      ? DeskTone.positive
                      : DeskTone.caution),
          ),
          KeyValueRow(
            label: 'Barrier Brier',
            value: value.targetBrierScore == null
                ? 'no barrier decisions'
                : formatDecimal(value.targetBrierScore, 3),
            tone: value.targetBrierScore == null ? null : DeskTone.neutral,
            note: value.targetBrierScore == null
                ? 'No graded pick was decided by a barrier, so there is nothing to grade.'
                : '${formatInteger(value.barrierResolvedCount)} barrier-decided picks.',
          ),
          KeyValueRow(
            label: 'Calibration error',
            value: formatDecimal(value.expectedCalibrationErrorPct, 1),
            note: 'Sample-weighted |predicted − realized| in probability points.',
          ),
          KeyValueRow(
            label: 'Realized win rate',
            value:
                '${formatPercent(value.realizedWinRate, signed: false)}'
                '${value.realizedWinRateLowerBoundPct == null || value.realizedWinRateUpperBoundPct == null ? '' : ' (${formatPercent(value.realizedWinRateLowerBoundPct, digits: 0, signed: false)}–${formatPercent(value.realizedWinRateUpperBoundPct, digits: 0, signed: false)})'}',
            tone: toneForPercent(value.realizedWinRate),
            note: 'The bracket is the 95% band; at these sizes it is usually wide.',
          ),
          KeyValueRow(
            label: 'Wins that never reached target',
            value: formatPercent(
              value.managedExitSharePct,
              digits: 0,
              signed: false,
            ),
            note: 'The managed-exit share of the record.',
          ),
        ],
      ),
    );
  }
}

/// The screening funnel: `GET /api/signals/funnel`.
///
/// Every name the screen evaluated, refused ones included, graded with the same ladder a pick is
/// graded with. A control group, never a track record: nothing here enters the scorecard.
class FunnelPage extends StatefulWidget {
  const FunnelPage({
    super.key,
    required this.api,
    this.initialHorizon = Horizon.week,
  });

  final DeskApi api;
  final Horizon initialHorizon;

  @override
  State<FunnelPage> createState() => _FunnelPageState();
}

class _FunnelPageState extends State<FunnelPage> {
  late Horizon _horizon = widget.initialHorizon;

  @override
  Widget build(BuildContext context) {
    return ReportPage<SignalFunnelAudit>(
      key: ValueKey<String>('funnel-${_horizon.wire}'),
      title: 'Screening funnel',
      subtitle: '${_horizon.meta.label} book · every name the screen saw',
      header: HorizonStrip(
        selected: _horizon,
        onChanged: (horizon) => setState(() => _horizon = horizon),
      ),
      load: () => widget.api.funnel(_horizon),
      buildBody: (context, audit) => _body(context, audit),
    );
  }

  List<Widget> _body(BuildContext context, SignalFunnelAudit audit) {
    if (audit.isEmpty) {
      return <Widget>[
        const EmptyPanel(
          title: 'No funnel stored for this book',
          message:
              'The funnel is written by a run. Until this book has been screened at least once, '
              'there is no control group to grade — which is not the same as a screen that '
              'refused everything.',
        ),
      ];
    }

    return <Widget>[
      ReportSection(
        title: 'What the screen looked at',
        icon: Icons.filter_alt_outlined,
        note:
            '${formatInteger(audit.runCount)} run${audit.runCount == 1 ? '' : 's'} stored. A name '
            'needs a reference plan on the run date to be gradable at all.',
        child: MetricWrap(
          stats: <DeskStat>[
            DeskStat(label: 'Evaluated', value: formatInteger(audit.totalEvaluated)),
            DeskStat(
              label: 'With plan',
              value: formatInteger(audit.totalWithReferencePlan),
            ),
            DeskStat(label: 'Graded', value: formatInteger(audit.totalGraded)),
            DeskStat(label: 'Open', value: formatInteger(audit.totalOpen)),
          ],
        ),
      ),
      const SizedBox(height: 12),
      ReportSection(
        title: 'The three cohorts',
        icon: Icons.alt_route,
        note:
            'The desk’s own buys are the only cohort the scorecard also counts. The other two '
            'are the control group its ranking has to beat.',
        child: Column(
          children: <Widget>[
            _CohortBlock(
              title: 'Bought (picked)',
              tone: DeskTone.positive,
              cohort: audit.pickedCohort,
            ),
            _CohortBlock(
              title: 'Ranked but not bought',
              tone: DeskTone.caution,
              cohort: audit.candidateNotPickedCohort,
            ),
            _CohortBlock(
              title: 'Refused by the screen',
              tone: DeskTone.negative,
              cohort: audit.excludedCohort,
            ),
          ],
        ),
      ),
      if (audit.byDisposition.isNotEmpty) ...<Widget>[
        const SizedBox(height: 12),
        ReportSection(
          title: 'Where names went',
          icon: Icons.call_split,
          note: 'Every disposition that actually held a name, with its commonest reasons.',
          child: Column(
            children: <Widget>[
              for (final row in audit.byDisposition)
                KeyValueRow(
                  label:
                      '${row.disposition} · ${formatInteger(row.evaluatedCount)} evaluated · '
                      '${formatInteger(row.gradedCount)} graded',
                  value:
                      '${formatPercent(row.winRate, digits: 0, signed: false)} · '
                      '${formatR(row.averageRealizedNetR)}',
                  tone: toneForR(row.averageRealizedNetR),
                  note: row.topReasons.isEmpty ? null : row.topReasons.join(' · '),
                ),
            ],
          ),
        ),
      ],
      if (audit.liquidityFloorSensitivity.isNotEmpty) ...<Widget>[
        const SizedBox(height: 12),
        ReportSection(
          title: 'Could the turnover floor move?',
          icon: Icons.waterfall_chart,
          note:
              'The same names banded by turnover, so the PHP 5,000,000 floor can be re-tested '
              'rather than assumed.',
          child: Column(
            children: <Widget>[
              for (final bucket in audit.liquidityFloorSensitivity)
                BarRow(
                  label: '${bucket.bucketLabel} · ${formatInteger(bucket.evaluatedCount)} names',
                  value: formatR(bucket.averageRealizedNetR),
                  fraction: bucket.winRate == null ? null : bucket.winRate! / 100,
                  tone: toneForR(bucket.averageRealizedNetR),
                  note: '${formatInteger(bucket.gradedCount)} graded',
                ),
            ],
          ),
        ),
      ],
      if (audit.biggestAvoidedLosses.isNotEmpty) ...<Widget>[
        const SizedBox(height: 12),
        _HighlightSection(
          title: 'Losses the screen avoided',
          icon: Icons.shield_outlined,
          rows: audit.biggestAvoidedLosses,
          note: 'Refused names that would have lost the most, worst first.',
        ),
      ],
      if (audit.biggestMissedWinners.isNotEmpty) ...<Widget>[
        const SizedBox(height: 12),
        _HighlightSection(
          title: 'Winners the screen refused',
          icon: Icons.trending_up,
          rows: audit.biggestMissedWinners,
          note: 'Refused names that would have paid the most, best first.',
        ),
      ],
    ];
  }
}

/// One funnel cohort, measured in R. An unfilled limit is counted, never scored.
class _CohortBlock extends StatelessWidget {
  const _CohortBlock({
    required this.title,
    required this.tone,
    required this.cohort,
  });

  final String title;
  final DeskTone tone;
  final FunnelCohortMetrics cohort;

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);

    return Padding(
      padding: const EdgeInsets.only(bottom: 14),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Row(
            children: <Widget>[
              Container(
                width: 6,
                height: 6,
                decoration: BoxDecoration(
                  color: desk.tone(tone),
                  shape: BoxShape.circle,
                ),
              ),
              const SizedBox(width: 7),
              Expanded(
                child: Text(
                  title,
                  style: TextStyle(
                    fontSize: 12,
                    fontWeight: FontWeight.w600,
                    color: desk.textPrimary,
                  ),
                ),
              ),
            ],
          ),
          const SizedBox(height: 6),
          MetricWrap(
            minWidth: 76,
            stats: <DeskStat>[
              DeskStat(
                label: 'Evaluated',
                value: formatInteger(cohort.evaluatedCount),
              ),
              DeskStat(label: 'Graded', value: formatInteger(cohort.gradedCount)),
              DeskStat(
                label: 'Unfilled',
                value: formatInteger(cohort.unfilledCount),
              ),
              DeskStat(
                label: 'Win rate',
                value: formatPercent(cohort.winRate, digits: 0, signed: false),
                tone: toneForPercent(cohort.winRate),
              ),
              DeskStat(
                label: 'Avg R',
                value: formatR(cohort.averageRealizedNetR),
                tone: toneForR(cohort.averageRealizedNetR),
              ),
              DeskStat(
                label: 'Total R',
                value: formatR(cohort.totalRealizedNetR),
                tone: toneForR(cohort.totalRealizedNetR),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

/// The refused names that mattered most, in either direction.
class _HighlightSection extends StatelessWidget {
  const _HighlightSection({
    required this.title,
    required this.icon,
    required this.rows,
    required this.note,
  });

  final String title;
  final IconData icon;
  final List<FunnelHighlight> rows;
  final String note;

  @override
  Widget build(BuildContext context) {
    return ReportSection(
      title: title,
      icon: icon,
      note: note,
      child: Column(
        children: <Widget>[
          for (final row in rows.take(8))
            KeyValueRow(
              label:
                  '${row.ticker} · ${formatDate(row.runDate)} · ${row.disposition}',
              value: formatR(row.realizedNetR),
              tone: toneForR(row.realizedNetR),
              note: row.reason,
            ),
        ],
      ),
    );
  }
}

/// The desk's memory of its own results: `GET /api/signals/desk-memory`.
///
/// The same block the model's prompt reads, so the reader and the model are looking at one
/// record: best and worst sectors, the promoted factors, the latest post-mortems.
class DeskMemoryPage extends StatefulWidget {
  const DeskMemoryPage({
    super.key,
    required this.api,
    this.initialHorizon = Horizon.week,
  });

  final DeskApi api;
  final Horizon initialHorizon;

  @override
  State<DeskMemoryPage> createState() => _DeskMemoryPageState();
}

class _DeskMemoryPageState extends State<DeskMemoryPage> {
  late Horizon _horizon = widget.initialHorizon;

  @override
  Widget build(BuildContext context) {
    return ReportPage<DeskMemorySummary>(
      key: ValueKey<String>('memory-${_horizon.wire}'),
      title: 'Desk memory',
      subtitle: '${_horizon.meta.label} book · what the desk learned from itself',
      header: HorizonStrip(
        selected: _horizon,
        onChanged: (horizon) => setState(() => _horizon = horizon),
      ),
      load: () => widget.api.deskMemory(_horizon),
      buildBody: (context, memory) => _body(context, memory),
    );
  }

  List<Widget> _body(BuildContext context, DeskMemorySummary memory) {
    if (memory.isEmpty) {
      return <Widget>[
        const EmptyPanel(
          title: 'The desk has nothing graded to remember',
          message:
              'Memory is built from resolved picks only. Until this book has graded picks, the '
              'prior prices every name — an empty memory is a young ledger, not a bad record.',
        ),
      ];
    }

    return <Widget>[
      ReportSection(
        title: 'Its own graded record',
        icon: Icons.psychology_outlined,
        note: 'Calibration bias is predicted minus realized: positive means it over-promises.',
        child: MetricWrap(
          stats: <DeskStat>[
            DeskStat(label: 'Graded', value: formatInteger(memory.resolvedCount)),
            DeskStat(
              label: 'Win rate',
              value: formatPercent(memory.winRate, signed: false),
              tone: toneForPercent(memory.winRate),
            ),
            DeskStat(
              label: 'Expectancy',
              value: formatR(memory.expectancyR),
              tone: toneForR(memory.expectancyR),
            ),
            DeskStat(label: 'Brier', value: formatDecimal(memory.brierScore, 3)),
            DeskStat(
              label: 'Calibration bias',
              value: formatDeltaPercent(memory.calibrationBiasPct),
              tone: memory.calibrationBiasPct == null
                  ? null
                  : (memory.calibrationBiasPct!.abs() <= 5
                        ? DeskTone.positive
                        : DeskTone.caution),
            ),
          ],
        ),
      ),
      if (memory.bestSectors.isNotEmpty || memory.worstSectors.isNotEmpty) ...<Widget>[
        const SizedBox(height: 12),
        _SectorSection(memory: memory),
      ],
      if (memory.topFactors.isNotEmpty) ...<Widget>[
        const SizedBox(height: 12),
        _FactorSection(factors: memory.topFactors),
      ],
      if (memory.recentStopOuts.isNotEmpty) ...<Widget>[
        const SizedBox(height: 12),
        ReportSection(
          title: 'Recent stop-outs',
          icon: Icons.south_east,
          note: 'The post-mortem lines the prompt carries, with the thesis kept as written.',
          child: Column(
            children: <Widget>[
              for (final loss in memory.recentStopOuts.take(8))
                KeyValueRow(
                  label:
                      '${loss.ticker} · ${formatDate(loss.runDate)} · held ${loss.barsHeld}',
                  value: formatR(loss.realizedNetR),
                  tone: toneForR(loss.realizedNetR),
                  note: loss.thesis ?? loss.bearCase,
                ),
            ],
          ),
        ),
      ],
      if (memory.recentWinners.isNotEmpty) ...<Widget>[
        const SizedBox(height: 12),
        ReportSection(
          title: 'Recent winners',
          icon: Icons.north_east,
          note: 'Kept as a positive anchor: what worked, and how it ended.',
          child: Column(
            children: <Widget>[
              for (final win in memory.recentWinners.take(8))
                KeyValueRow(
                  label:
                      '${win.ticker} · ${formatDate(win.runDate)} · ${win.outcomeStatus}',
                  value: formatR(win.realizedNetR),
                  tone: toneForR(win.realizedNetR),
                  note: win.thesis,
                ),
            ],
          ),
        ),
      ],
    ];
  }
}

/// Sectors that paid and sectors that did not, on one scale.
class _SectorSection extends StatelessWidget {
  const _SectorSection({required this.memory});

  final DeskMemorySummary memory;

  @override
  Widget build(BuildContext context) {
    final rows = <SectorMemory>[
      ...memory.bestSectors,
      ...memory.worstSectors,
    ];
    final worst = rows
        .map((sector) => sector.averageRealizedNetR?.abs() ?? 0)
        .fold<double>(0, (a, b) => a > b ? a : b);

    return ReportSection(
      title: 'Sectors that paid and sectors that did not',
      icon: Icons.domain,
      note: 'Measured in R on resolved picks, never in prose.',
      child: Column(
        children: <Widget>[
          for (final sector in rows)
            BarRow(
              label:
                  '${sector.sector} · ${formatInteger(sector.samples)} graded',
              value: formatR(sector.averageRealizedNetR),
              fraction: worst == 0
                  ? null
                  : (sector.averageRealizedNetR?.abs() ?? 0) / worst,
              tone: toneForR(sector.averageRealizedNetR),
              note:
                  'win rate ${formatPercent(sector.winRate, digits: 0, signed: false)}',
            ),
        ],
      ),
    );
  }
}

/// The factors the current fit leans on. The bar is normalized impact, not a probability.
class _FactorSection extends StatelessWidget {
  const _FactorSection({required this.factors});

  final List<LearnedFactorWeight> factors;

  @override
  Widget build(BuildContext context) {
    final worst = factors
        .map((factor) => factor.normalizedImpactPct?.abs() ?? 0)
        .fold<double>(0, (a, b) => a > b ? a : b);

    return ReportSection(
      title: 'Factors the fit leans on',
      icon: Icons.tune,
      note:
          'Ranked by how far one standard deviation of the factor moves the odds.',
      child: Column(
        children: <Widget>[
          for (final factor in factors.take(10))
            BarRow(
              label: factor.label,
              value: formatDeltaPercent(factor.normalizedImpactPct),
              fraction: worst == 0
                  ? null
                  : (factor.normalizedImpactPct?.abs() ?? 0) / worst,
              tone: (factor.normalizedImpactPct ?? 0) >= 0
                  ? DeskTone.positive
                  : DeskTone.negative,
              note: factor.direction.isEmpty ? null : factor.direction,
            ),
        ],
      ),
    );
  }
}
