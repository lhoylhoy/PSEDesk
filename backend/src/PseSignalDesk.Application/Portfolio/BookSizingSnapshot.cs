using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;
using PseSignalDesk.Application.Analytics;
using PseSignalDesk.Application.Research;

namespace PseSignalDesk.Application.Portfolio;

/// <summary>
/// One session's read of the desk's book — account, open trades and the day's metric map —
/// captured <b>once</b> so every candidate on a signal run can be sized against its own sector,
/// ATR, pyramid state and cap room without re-reading storage per ticker.
/// <para>
/// A signal run used to build a single ticker-less context, which meant every ticket on the list
/// was sized as if it were the first position of an empty book: the per-sector name cap, the
/// ATR-aware slippage estimate and the pyramid rules never fired. <see cref="For"/> derives the
/// exact same <see cref="OrderTicketContext"/> the single-ticker endpoint sees, from this one read.
/// </para>
/// </summary>
public sealed class BookSizingSnapshot
{
    private readonly PortfolioAccount _account;
    private readonly decimal _equityPhp;
    private readonly decimal _openRiskPhp;
    private readonly decimal _drawdownPct;
    private readonly decimal? _regimeVolPct;
    private readonly IReadOnlyList<PortfolioTrade> _openTrades;
    private readonly IReadOnlyDictionary<string, StockDailyMetric> _metricsByTicker;
    private readonly LiveDriftSnapshot? _liveDrift;
    private readonly SignalHorizon? _horizon;
    private readonly IReadOnlyList<MacroCalendarEventDto>? _upcomingMacroEvents;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<decimal>>? _closesByTicker;

    internal BookSizingSnapshot(
        PortfolioAccount account,
        decimal equityPhp,
        decimal openRiskPhp,
        decimal drawdownPct,
        decimal? regimeVolPct,
        IReadOnlyList<PortfolioTrade> openTrades,
        IReadOnlyDictionary<string, StockDailyMetric> metricsByTicker,
        LiveDriftSnapshot? liveDrift = null,
        SignalHorizon? horizon = null,
        IReadOnlyList<MacroCalendarEventDto>? upcomingMacroEvents = null,
        IReadOnlyDictionary<string, IReadOnlyList<decimal>>? closesByTicker = null)
    {
        _account = account;
        _equityPhp = equityPhp;
        _openRiskPhp = openRiskPhp;
        _drawdownPct = drawdownPct;
        _regimeVolPct = regimeVolPct;
        _openTrades = openTrades;
        _metricsByTicker = metricsByTicker;
        _liveDrift = liveDrift;
        _horizon = horizon;
        _upcomingMacroEvents = upcomingMacroEvents;
        _closesByTicker = closesByTicker;
    }

    public static (decimal Multiplier, string? Warning) ResolveEventRiskThrottle(
        SignalHorizon? horizon,
        IReadOnlyList<MacroCalendarEventDto>? upcomingEvents)
    {
        if (horizon is null ||
            horizon == SignalHorizon.YEAR ||
            upcomingEvents is null ||
            upcomingEvents.Count == 0)
        {
            return (1m, null);
        }

        var catalyst = upcomingEvents
            .Where(e => string.Equals(e.Impact, "HIGH", StringComparison.OrdinalIgnoreCase) &&
                        e.DaysUntil >= 0 &&
                        e.DaysUntil <= 2)
            .OrderBy(e => e.DaysUntil)
            .ThenBy(e => e.EventDate)
            .FirstOrDefault();

        if (catalyst is null)
        {
            return (1m, null);
        }

        var multiplier = horizon == SignalHorizon.MONTH ? 0.80m : 0.50m;
        var timing = catalyst.DaysUntil == 0 ? "today" : $"in {catalyst.DaysUntil}d";
        var warning =
            $"High-impact macro catalyst ({catalyst.Title} {timing}): " +
            $"{horizon} per-trade risk scaled to {multiplier:0.00}x.";

        return (multiplier, warning);
    }

    /// <summary>
    /// The live drift verdict this book was sized under, when one was evaluated. Null means
    /// the caller did not name a horizon, so no throttle was applied.
    /// </summary>
    public LiveDriftSnapshot? LiveDrift => _liveDrift;

    /// <summary>Book equity the size is a fraction of.</summary>
    public decimal EquityPhp => decimal.Round(_equityPhp, 2, MidpointRounding.AwayFromZero);

    /// <summary>The metric captured for that ticker on the book's session, when the desk tracks it.</summary>
    public StockDailyMetric? MetricFor(string? ticker) =>
        _metricsByTicker.TryGetValue(Normalize(ticker), out var metric) ? metric : null;

    /// <summary>
    /// The sizing context for one candidate: its sector room, its own ATR (for the slippage
    /// estimate) and, when the name is already open, the pyramid state of that position.
    /// A null or unknown ticker yields the book-level context, which is what the run-wide
    /// fallback uses.
    /// </summary>
    public OrderTicketContext For(string? ticker)
    {
        var normalized = Normalize(ticker);
        _metricsByTicker.TryGetValue(normalized, out var targetMetric);
        var sector = targetMetric?.Sector;

        decimal? sectorExposurePct = null;
        var sectorPositionCount = 0;

        if (!string.IsNullOrWhiteSpace(sector))
        {
            var sectorTrades = _openTrades
                .Where(trade => _metricsByTicker.TryGetValue(trade.Ticker, out var tradeMetric) &&
                                string.Equals(tradeMetric.Sector, sector, StringComparison.OrdinalIgnoreCase))
                .ToList();

            sectorPositionCount = sectorTrades.Count;
            sectorExposurePct = decimal.Round(
                sectorTrades.Sum(trade => trade.BuyCostPhp) / _equityPhp * 100m,
                2,
                MidpointRounding.AwayFromZero);
        }

        var corporateGroup = PseCorporateGroupCatalog.GroupFor(normalized);
        decimal? groupExposurePct = null;
        var groupPositionCount = 0;

        if (!string.IsNullOrWhiteSpace(corporateGroup))
        {
            var groupTrades = _openTrades
                .Where(trade => string.Equals(
                    PseCorporateGroupCatalog.GroupFor(trade.Ticker),
                    corporateGroup,
                    StringComparison.OrdinalIgnoreCase))
                .ToList();

            groupPositionCount = groupTrades.Count;
            groupExposurePct = decimal.Round(
                groupTrades.Sum(trade => trade.BuyCostPhp) / _equityPhp * 100m,
                2,
                MidpointRounding.AwayFromZero);
        }

        var (eventRiskMultiplier, eventRiskWarning) = ResolveEventRiskThrottle(_horizon, _upcomingMacroEvents);

        // A candidate that moves with something already in the book is the same bet twice, so
        // it is funded smaller. An unknown ticker (the run-wide fallback context) and a pyramid
        // add both come back at 1.00x: the ladder already sizes a same-ticker add.
        var (correlationMultiplier, correlationWarning) = PortfolioCorrelationService.ComputeHaircut(
            normalized,
            _openTrades.Select(trade => trade.Ticker).ToList(),
            _closesByTicker);

        var existingTrade = _openTrades
            .FirstOrDefault(trade => string.Equals(trade.Ticker, normalized, StringComparison.OrdinalIgnoreCase));

        // A same-ticker ticket is a pyramid candidate, so the context carries how far the open
        // position already is in R, whether its stop is at break-even, how many adds it has
        // taken and how much of the position cap it already occupies.
        decimal? existingUnrealizedR = null;
        var existingStopAtBreakEven = false;

        if (existingTrade is not null)
        {
            var markPrice = targetMetric?.ClosePrice is decimal close && close > 0m ? close : existingTrade.EntryPrice;
            var markProceedsPhp = PseBoardLotService.ComputeSellNetProceedsPhp(existingTrade.Shares, markPrice);

            existingUnrealizedR = existingTrade.InitialNetRiskPhp > 0m
                ? decimal.Round(
                    (markProceedsPhp - existingTrade.BuyCostPhp) / existingTrade.InitialNetRiskPhp,
                    4,
                    MidpointRounding.AwayFromZero)
                : 0m;

            existingStopAtBreakEven = existingTrade.CurrentStopLoss >=
                                      PseBoardLotService.ComputeBreakEvenStopPrice(existingTrade.EntryPrice);
        }

        return new OrderTicketContext(
            EquityPhp,
            _account.CashBalancePhp,
            _account.MaxRiskPerTradePct,
            _account.SmallSizeRiskMultiplier,
            _account.MaxPositionPct,
            decimal.Round(_openRiskPhp / _equityPhp * 100m, 2, MidpointRounding.AwayFromZero),
            _account.MaxPortfolioHeatPct,
            DrawdownPct: _drawdownPct,
            SoftDrawdownThresholdPct: _account.SoftDrawdownThresholdPct,
            HardDrawdownThresholdPct: _account.HardDrawdownThresholdPct,
            RegimeVolPct: _regimeVolPct,
            TargetAnnualVolPct: _account.TargetAnnualVolPct,
            SectorExposurePct: sectorExposurePct,
            MaxSectorExposurePct: _account.MaxSectorExposurePct,
            SectorPositionCount: sectorPositionCount,
            MaxPositionsPerSector: _account.MaxPositionsPerSector,
            Sector: sector,
            ExistingEntryPrice: existingTrade?.EntryPrice,
            AtrPct: targetMetric?.AtrPct,
            ExistingUnrealizedR: existingUnrealizedR,
            ExistingStopAtBreakEven: existingStopAtBreakEven,
            ExistingPyramidCount: existingTrade?.PyramidCount ?? 0,
            ExistingPositionCostPhp: existingTrade?.BuyCostPhp,
            LiveDrift: _liveDrift?.Status ?? LiveDriftStatus.STABLE,
            LiveDriftGradedPicks: _liveDrift?.GradedPicks ?? 0,
            LiveDriftWinRateGapPct: _liveDrift?.WinRateGapPct ?? 0m,
            LiveDriftExpectancyGapR: _liveDrift?.ExpectancyGapR ?? 0m,
            CorporateGroup: corporateGroup,
            GroupExposurePct: groupExposurePct,
            MaxGroupExposurePct: PseCorporateGroupCatalog.DefaultMaxGroupExposurePct,
            GroupPositionCount: groupPositionCount,
            MaxPositionsPerGroup: PseCorporateGroupCatalog.DefaultMaxPositionsPerGroup,
            EventRiskMultiplier: eventRiskMultiplier,
            EventRiskWarning: eventRiskWarning,
            CorrelationRiskMultiplier: correlationMultiplier,
            CorrelationRiskWarning: correlationWarning);
    }

    /// <summary>
    /// Compact crowding/correlation constraint note for a single candidate in the LLM prompt,
    /// returning <c>null</c> when the book has no active constraint on that name so empty/flat books
    /// emit zero extra prompt tokens.
    /// </summary>
    public string? DescribeConstraintForPrompt(string? ticker)
    {
        if (string.IsNullOrWhiteSpace(ticker) || _openTrades.Count == 0)
        {
            return null;
        }

        var ctx = For(ticker);
        var notes = new List<string>(4);

        if (ctx.ExistingEntryPrice is decimal)
        {
            var rText = ctx.ExistingUnrealizedR is decimal r
                ? $" ({r.ToString("+0.##;-0.##;0", System.Globalization.CultureInfo.InvariantCulture)}R)"
                : string.Empty;
            notes.Add($"already open{rText}");
        }

        if (!string.IsNullOrWhiteSpace(ctx.Sector) &&
            (ctx.SectorPositionCount >= ctx.MaxPositionsPerSector ||
             (ctx.SectorExposurePct is decimal secExp && secExp >= ctx.MaxSectorExposurePct)))
        {
            notes.Add(string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "sector {0} at cap ({1}/{2}, {3:0.#}%/{4:0.#}%)",
                ctx.Sector,
                ctx.SectorPositionCount,
                ctx.MaxPositionsPerSector,
                ctx.SectorExposurePct ?? 0m,
                ctx.MaxSectorExposurePct));
        }

        if (!string.IsNullOrWhiteSpace(ctx.CorporateGroup) &&
            (ctx.GroupPositionCount >= ctx.MaxPositionsPerGroup ||
             (ctx.GroupExposurePct is decimal grpExp && grpExp >= ctx.MaxGroupExposurePct)))
        {
            notes.Add(string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "group {0} at cap ({1}/{2})",
                ctx.CorporateGroup,
                ctx.GroupPositionCount,
                ctx.MaxPositionsPerGroup));
        }

        if (ctx.CorrelationRiskMultiplier < 1m && !string.IsNullOrWhiteSpace(ctx.CorrelationRiskWarning))
        {
            notes.Add(ctx.CorrelationRiskWarning);
        }

        return notes.Count == 0 ? null : string.Join("; ", notes);
    }

    /// <summary>
    /// Compact portfolio exposure, open heat, and drawdown posture snapshot for the ranking LLM
    /// so sector saturation and open risk are respected before picks are ranked.
    /// </summary>
    public PromptBookContextDto ToPromptContext()
    {
        var equity = _equityPhp > 0m ? _equityPhp : Math.Max(1m, _account.StartingCapitalPhp);
        var cashPct = decimal.Round(Math.Clamp(_account.CashBalancePhp / equity * 100m, 0m, 100m), 1, MidpointRounding.AwayFromZero);
        var heatPct = decimal.Round(Math.Max(0m, _openRiskPhp / equity * 100m), 2, MidpointRounding.AwayFromZero);

        var drawdownPosture = _drawdownPct >= _account.HardDrawdownThresholdPct
            ? "HARD_HALT"
            : _drawdownPct >= _account.SoftDrawdownThresholdPct
                ? "SOFT_THROTTLE"
                : "NORMAL";

        var openPositions = new List<PromptOpenPositionDto>(_openTrades.Count);
        var sectorGroups = new Dictionary<string, (decimal CostPhp, int Count)>(StringComparer.OrdinalIgnoreCase);
        var conglomerateGroups = new Dictionary<string, (decimal CostPhp, int Count)>(StringComparer.OrdinalIgnoreCase);

        foreach (var trade in _openTrades)
        {
            _metricsByTicker.TryGetValue(Normalize(trade.Ticker), out var metric);
            var sector = string.IsNullOrWhiteSpace(metric?.Sector) ? trade.Sector : metric!.Sector;
            var markPrice = metric?.ClosePrice is decimal close && close > 0m ? close : trade.EntryPrice;
            var markProceeds = PseBoardLotService.ComputeSellNetProceedsPhp(trade.Shares, markPrice);
            var weightPct = decimal.Round(trade.BuyCostPhp / equity * 100m, 1, MidpointRounding.AwayFromZero);
            var unrealizedR = trade.InitialNetRiskPhp > 0m
                ? decimal.Round((markProceeds - trade.BuyCostPhp) / trade.InitialNetRiskPhp, 2, MidpointRounding.AwayFromZero)
                : 0m;

            openPositions.Add(new PromptOpenPositionDto(
                trade.Ticker,
                sector,
                weightPct,
                unrealizedR,
                trade.PyramidCount));

            if (!string.IsNullOrWhiteSpace(sector))
            {
                var current = sectorGroups.GetValueOrDefault(sector);
                sectorGroups[sector] = (current.CostPhp + trade.BuyCostPhp, current.Count + 1);
            }

            if (PseCorporateGroupCatalog.GroupFor(trade.Ticker) is string corporateGroup)
            {
                var currentGroup = conglomerateGroups.GetValueOrDefault(corporateGroup);
                conglomerateGroups[corporateGroup] = (currentGroup.CostPhp + trade.BuyCostPhp, currentGroup.Count + 1);
            }
        }

        var sectorExposures = sectorGroups
            .Select(kvp => new PromptSectorExposureDto(
                kvp.Key,
                decimal.Round(kvp.Value.CostPhp / equity * 100m, 1, MidpointRounding.AwayFromZero),
                _account.MaxSectorExposurePct,
                kvp.Value.Count,
                _account.MaxPositionsPerSector))
            .OrderByDescending(s => s.ExposurePct)
            .ThenBy(s => s.Sector, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var groupExposures = conglomerateGroups
            .Select(kvp => new PromptGroupExposureDto(
                kvp.Key,
                decimal.Round(kvp.Value.CostPhp / equity * 100m, 1, MidpointRounding.AwayFromZero),
                PseCorporateGroupCatalog.DefaultMaxGroupExposurePct,
                kvp.Value.Count,
                PseCorporateGroupCatalog.DefaultMaxPositionsPerGroup))
            .OrderByDescending(g => g.ExposurePct)
            .ThenBy(g => g.Group, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var (eventRiskMultiplier, eventRiskWarning) = ResolveEventRiskThrottle(_horizon, _upcomingMacroEvents);

        // A book whose holdings already move together is one bet wearing several tickers; the
        // ranker is told the worst pair so it does not add a third copy of the same exposure.
        var bookCorrelation = PortfolioCorrelationService.MaxPairCorrelation(
            _openTrades.Select(trade => trade.Ticker).ToList(),
            _closesByTicker);

        return new PromptBookContextDto(
            EquityPhp,
            cashPct,
            heatPct,
            _account.MaxPortfolioHeatPct,
            decimal.Round(_drawdownPct, 2, MidpointRounding.AwayFromZero),
            drawdownPosture,
            (_liveDrift?.Status ?? LiveDriftStatus.STABLE).ToString(),
            openPositions,
            sectorExposures,
            groupExposures,
            eventRiskMultiplier,
            eventRiskWarning,
            bookCorrelation?.Correlation,
            bookCorrelation?.Pair);
    }

    private static string Normalize(string? ticker) =>
        (ticker ?? string.Empty).Trim().ToUpperInvariant();
}
