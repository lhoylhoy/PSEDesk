using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PseSignalDesk.Application.Analytics;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Research;
using PseSignalDesk.Application.Signals;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.Infrastructure.Diagnostics;
using PseSignalDesk.Infrastructure.MarketData.PseEdge;
using PseSignalDesk.Infrastructure.Scheduling;

namespace PseSignalDesk.Infrastructure.MarketData;

/// <summary>
/// PSEi / heavyweight-proxy index resolution, the USD/PHP quote and the regime note the
/// snapshot stores.
/// </summary>
public sealed partial class PseMarketDataProvider
{
    /// <summary>
    /// The PSEi series for single-name research. It uses the configured daily lookback: the
    /// factors it feeds (63-session relative strength, 252-session beta) are computed from
    /// whatever history the feed returns, and a short series simply reports them as null.
    /// </summary>
    public async Task<IReadOnlyList<OhlcvBar>> FetchIndexBarsAsync(
        DateOnly tradeDate,
        CancellationToken cancellationToken = default)
    {
        var index = await ResolveIndexAsync(tradeDate, NormalizeLookback(null), cancellationToken);

        return index.Bars;
    }

    /// <summary>
    /// Resolves the market-trend series for the session. The configured index symbols are tried
    /// in order; Yahoo currently answers <c>PSEI.PS</c> with a single live bar and no history, so
    /// when none of them carries a usable series the trend is derived from an equal-weight proxy
    /// of real heavyweight closes. The proxy keeps the regime, breadth and realized volatility
    /// honest (all of them are scale-free) and never supplies a fake index level: the level comes
    /// from the index quote itself, and the index moving averages stay unreported.
    /// </summary>
    private async Task<IndexSeries> ResolveIndexAsync(
        DateOnly tradeDate,
        int lookbackDays,
        CancellationToken cancellationToken)
    {
        var reasons = new List<string>();
        var quotes = new List<(DateOnly? Date, decimal Price)>();

        foreach (var symbol in _indexSymbols)
        {
            // The index is date-bearing for the whole run, so a flat zero-volume echo row for a
            // session that never traded must be dropped here as well as on the stocks.
            var chart = await FetchChartAsync(
                symbol,
                tradeDate,
                lookbackDays,
                cancellationToken,
                dropZeroVolume: true);

            if (chart is { LivePrice: decimal livePrice, LiveDate: DateOnly liveDate })
            {
                quotes.Add((liveDate, livePrice));
            }

            if (chart.SymbolUnavailable || chart.Bars.Count < MinimumIndexBars)
            {
                reasons.Add($"{symbol}: " +
                            (chart.SymbolUnavailable
                                ? chart.UnavailableReason
                                : $"{chart.Bars.Count} bar(s), {MinimumIndexBars} required"));

                _logger.LogWarning(
                    "Index symbol {Symbol} carries no usable history for the {Date} session ({Reason}).",
                    symbol,
                    tradeDate,
                    reasons[^1]);

                continue;
            }

            var sessionDate = chart.Bars[^1].Date;
            EnsureSessionIsRecent(sessionDate, tradeDate, $"PSEi ({symbol})");

            return new IndexSeries(chart.Bars, IsProxy: false, LiveClose: null, ProxyConstituentCount: 0);
        }

        var constituentBars = await FetchProxyConstituentBarsAsync(tradeDate, lookbackDays, reasons, cancellationToken);

        if (constituentBars.Count < MinimumProxyConstituents)
        {
            throw new MarketDataUnavailableException(
                "No PSEi index series is published by the live feed and the equal-weight heavyweight proxy " +
                $"could only use {constituentBars.Count} of {_proxyConstituents.Count} constituents " +
                $"({MinimumProxyConstituents} required): {JoinReasons(reasons)}. The live market feed is unavailable.");
        }

        var proxyBars = BuildConstituentProxy(constituentBars);

        if (proxyBars.Count < MinimumIndexBars)
        {
            throw new MarketDataUnavailableException(
                $"The heavyweight proxy produced only {proxyBars.Count} sessions through {tradeDate:yyyy-MM-dd}; " +
                $"{MinimumIndexBars} are required for the 200-day regime.");
        }

        var proxySession = proxyBars[^1].Date;
        EnsureSessionIsRecent(proxySession, tradeDate, "heavyweight proxy");

        // The level is only ever taken from the exchange quote itself, and only when that quote is
        // for the session being recorded; an older quote is not today's close.
        decimal? level = quotes
            .Where(quote => quote.Date == proxySession)
            .Select(quote => (decimal?)quote.Price)
            .FirstOrDefault();

        _logger.LogWarning(
            "The PSEi index has no live history; reading the {Date} trend from an equal-weight proxy of " +
            "{Count} PSE heavyweights. Index level {Level}, index moving averages unreported.",
            proxySession,
            constituentBars.Count,
            level?.ToString("0.##") ?? "unreported");

        return new IndexSeries(proxyBars, IsProxy: true, level, constituentBars.Count);
    }

    private async Task<List<IReadOnlyList<OhlcvBar>>> FetchProxyConstituentBarsAsync(
        DateOnly tradeDate,
        int lookbackDays,
        ICollection<string> reasons,
        CancellationToken cancellationToken)
    {
        using var throttle = new SemaphoreSlim(Math.Max(1, _options.MaxConcurrency));

        var tasks = _proxyConstituents
            .Select(async ticker =>
            {
                var info = PseTickerCatalog.Find(ticker);

                if (info is null)
                {
                    return new ProxyConstituentFetch(null, $"{ticker}: not in the ticker catalog");
                }

                await throttle.WaitAsync(cancellationToken);

                try
                {
                    var chart = await FetchChartAsync(
                        info.YahooSymbol,
                        tradeDate,
                        lookbackDays,
                        cancellationToken,
                        dropZeroVolume: true);

                    chart = await WithEdgeHistoryAsync(
                        chart,
                        info.Ticker,
                        tradeDate,
                        lookbackDays,
                        MinimumIndexBars,
                        cancellationToken);

                    if (chart.SymbolUnavailable || chart.Bars.Count < MinimumIndexBars)
                    {
                        return new ProxyConstituentFetch(
                            null,
                            $"{info.Ticker}: " +
                            (chart.SymbolUnavailable
                                ? chart.UnavailableReason
                                : $"{chart.Bars.Count} bar(s)"));
                    }

                    return new ProxyConstituentFetch(chart.Bars, null);
                }
                finally
                {
                    throttle.Release();
                }
            })
            .ToList();

        var results = await Task.WhenAll(tasks);

        // Each constituent reports its own reason and they are collected after the fan-out, in the
        // configured order: the message a failed run prints is deterministic, and no two tasks
        // append to the same List<T>.
        foreach (var result in results)
        {
            if (result.Reason is not null)
            {
                reasons.Add(result.Reason);
            }
        }

        return results
            .Where(result => result.Bars is not null)
            .Select(result => result.Bars!)
            .ToList();
    }

    /// <summary>
    /// Joins the per-symbol reasons into one sentence fragment. Each reason already ends with a
    /// period, so the trailing period is trimmed before the message adds its own.
    /// </summary>
    private static string JoinReasons(IEnumerable<string> reasons) =>
        string.Join("; ", reasons.Select(reason => reason.TrimEnd('.', ' ')));

    /// <summary>
    /// Builds an equal-weight daily return index from the constituents' real closes: every session
    /// averages the constituent returns that exist for it, and the average is chained onto the
    /// index level. Sessions where fewer than half the constituents traded are skipped rather than
    /// carried forward, so a single stale name cannot flatten the trend.
    /// </summary>
    private static IReadOnlyList<OhlcvBar> BuildConstituentProxy(
        IReadOnlyList<IReadOnlyList<OhlcvBar>> constituentBars)
    {
        var returnsByDate = new SortedDictionary<DateOnly, List<decimal>>();

        foreach (var bars in constituentBars)
        {
            for (var index = 1; index < bars.Count; index++)
            {
                var previousClose = bars[index - 1].Close;
                var close = bars[index].Close;

                if (previousClose <= 0m || close <= 0m)
                {
                    continue;
                }

                if (!returnsByDate.TryGetValue(bars[index].Date, out var returns))
                {
                    returns = new List<decimal>(constituentBars.Count);
                    returnsByDate[bars[index].Date] = returns;
                }

                returns.Add(close / previousClose - 1m);
            }
        }

        var minimumParticipants = Math.Max(3, constituentBars.Count / 2);
        var proxyBars = new List<OhlcvBar>(returnsByDate.Count);
        var level = 100m;

        foreach (var (date, returns) in returnsByDate)
        {
            if (returns.Count < minimumParticipants)
            {
                continue;
            }

            level *= 1m + (returns.Sum() / returns.Count);
            proxyBars.Add(new OhlcvBar(date, level, level, level, level, 0L));
        }

        return proxyBars;
    }

    private static void EnsureSessionIsRecent(DateOnly sessionDate, DateOnly tradeDate, string source)
    {
        if (sessionDate < tradeDate.AddDays(-MaxSessionLagDays))
        {
            throw new MarketDataUnavailableException(
                $"The latest live {source} bar is {sessionDate:yyyy-MM-dd}, more than {MaxSessionLagDays} days before the " +
                $"requested {tradeDate:yyyy-MM-dd}. The exchange session is not available.");
        }
    }

    private static MarketRegime ComputeRegime(IReadOnlyList<OhlcvBar> indexBars)
    {
        var closes = indexBars.Select(bar => bar.Close).ToList();
        var sma50 = QuantitativeFilterService.ComputeSma(closes, QuantitativeFilterService.SmaShortPeriod);
        var sma200 = QuantitativeFilterService.ComputeSma(closes, QuantitativeFilterService.SmaLongPeriod);

        if (sma50 is null || sma200 is null)
        {
            throw new MarketDataUnavailableException(
                $"The market series returned {closes.Count} bars; the 50D and 200D averages cannot be computed.");
        }

        var close = closes[^1];

        return close >= sma50.Value && close >= sma200.Value
            ? MarketRegime.BULLISH
            : close < sma50.Value && close < sma200.Value
                ? MarketRegime.BEARISH
                : MarketRegime.NEUTRAL;
    }

    /// <summary>
    /// The reported index reading. A real index series reports its close and both averages; the
    /// heavyweight proxy reports the live index quote as the level and 0 for both averages, which
    /// downstream code already reads as "unknown" instead of printing a rebased number as a PSEi
    /// moving average.
    /// </summary>
    /// <remarks>
    /// The session return is read from whichever series produced the trend — the index's own bars
    /// when the feed publishes them, otherwise the equal-weight proxy — because it is the one
    /// figure that survives the missing PSEi history: <c>PseiClose</c> is 0 in proxy mode, so the
    /// accuracy report cannot derive a market return from the stored level and must be handed one.
    /// </remarks>
    private static (
        decimal Close,
        decimal Sma50,
        decimal Sma200,
        MarketRegime Regime,
        decimal? IndexVsSma50Pct,
        decimal? IndexVsSma200Pct,
        decimal? IndexSma50VsSma200Pct,
        decimal? IndexReturn1dPct) ComputeIndexRegime(IndexSeries index)
    {
        var closes = index.Bars.Select(bar => bar.Close).ToList();
        var sma50 = QuantitativeFilterService.ComputeSma(closes, QuantitativeFilterService.SmaShortPeriod);
        var sma200 = QuantitativeFilterService.ComputeSma(closes, QuantitativeFilterService.SmaLongPeriod);

        if (sma50 is null || sma200 is null)
        {
            throw new MarketDataUnavailableException(
                $"PSEi returned {closes.Count} bars; the 50D and 200D averages cannot be computed.");
        }

        var latest = closes[^1];
        var vsSma50 = sma50.Value > 0m
            ? decimal.Round((latest - sma50.Value) / sma50.Value * 100m, 2, MidpointRounding.AwayFromZero)
            : (decimal?)null;
        var vsSma200 = sma200.Value > 0m
            ? decimal.Round((latest - sma200.Value) / sma200.Value * 100m, 2, MidpointRounding.AwayFromZero)
            : (decimal?)null;
        var sma50Vs200 = sma200.Value > 0m
            ? decimal.Round((sma50.Value - sma200.Value) / sma200.Value * 100m, 2, MidpointRounding.AwayFromZero)
            : (decimal?)null;
        var return1d = ComputeSessionReturnPct(closes);

        if (index.IsProxy)
        {
            return (
                index.LiveClose is decimal level
                    ? decimal.Round(level, 2, MidpointRounding.AwayFromZero)
                    : 0m,
                0m,
                0m,
                ComputeRegime(index.Bars),
                vsSma50,
                vsSma200,
                sma50Vs200,
                return1d);
        }

        return (
            decimal.Round(latest, 2, MidpointRounding.AwayFromZero),
            decimal.Round(sma50.Value, 2, MidpointRounding.AwayFromZero),
            decimal.Round(sma200.Value, 2, MidpointRounding.AwayFromZero),
            ComputeRegime(index.Bars),
            vsSma50,
            vsSma200,
            sma50Vs200,
            return1d);
    }

    /// <summary>
    /// The trend series' own close-to-close move for the session, in percent. Null when fewer than
    /// two bars exist — a single print is a level, not a return.
    /// </summary>
    private static decimal? ComputeSessionReturnPct(IReadOnlyList<decimal> closes)
    {
        if (closes.Count < 2)
        {
            return null;
        }

        var previous = closes[^2];
        var latest = closes[^1];

        return previous <= 0m || latest <= 0m
            ? null
            : decimal.Round((latest - previous) / previous * 100m, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// USD/PHP must have a real close within a week of the PSE session; a missing FX
    /// series is a feed failure, not a reason to assume an exchange rate. The quote also
    /// carries its 50D average and 20-session change, because peso weakness is the macro
    /// dial that decides whether foreign money rotates into PH equities at all.
    /// </summary>
    private async Task<UsdPhpQuote> FetchUsdPhpAsync(
        DateOnly sessionDate,
        int lookbackDays,
        CancellationToken cancellationToken)
    {
        var chart = await FetchChartAsync(UsdPhpSymbol, sessionDate, lookbackDays, cancellationToken);

        var fxBar = chart.SymbolUnavailable
            ? null
            : chart.Bars.LastOrDefault(bar =>
                bar.Date <= sessionDate && bar.Date >= sessionDate.AddDays(-MaxSessionLagDays));

        if (fxBar is null)
        {
            throw new MarketDataUnavailableException(
                $"USD/PHP ({UsdPhpSymbol}) has no live close within {MaxSessionLagDays} days of the " +
                $"{sessionDate:yyyy-MM-dd} PSE session.");
        }

        var closes = chart.Bars
            .Where(bar => bar.Date <= fxBar.Date)
            .Select(bar => bar.Close)
            .ToList();

        var sma50 = QuantitativeFilterService.ComputeSma(closes, QuantitativeFilterService.SmaShortPeriod);

        // The 20-session change is the peso's short-term direction; without 21 closes it is
        // unreported rather than assumed flat.
        decimal? change20dPct = null;
        var changePeriod = QuantitativeFilterService.MoneyFlowPeriod;
        if (closes.Count > changePeriod)
        {
            var reference = closes[^(changePeriod + 1)];
            if (reference > 0m)
            {
                change20dPct = decimal.Round(
                    (closes[^1] - reference) / reference * 100m,
                    2,
                    MidpointRounding.AwayFromZero);
            }
        }

        return new UsdPhpQuote(
            decimal.Round(fxBar.Close, 4, MidpointRounding.AwayFromZero),
            sma50 is decimal average ? decimal.Round(average, 4, MidpointRounding.AwayFromZero) : null,
            change20dPct);
    }

    private static string BuildRegimeNote(
        decimal close,
        decimal sma50,
        decimal sma200,
        UsdPhpQuote usdPhp,
        decimal? pseiRealizedVol20dPct,
        decimal? netForeignFlowPhp,
        string? foreignFlowSource,
        IndexSeries index,
        MacroBenchmarks macro,
        decimal? indexReturn1dPct = null)
    {
        var note = new StringBuilder(620);

        if (index.IsProxy)
        {
            // The index quote exists but its history does not, so the averages are honestly
            // absent: printing a rebased proxy level as a PSEi moving average would be a lie.
            note.Append(close > 0m
                ? $"PSEi last traded at {FormatNumber(close, "0.##")}"
                : "The PSEi level is unreported for this session");

            note.Append($". The index carries no published history, so the trend is read from an " +
                        $"equal-weight proxy of {index.ProxyConstituentCount} PSE heavyweights, and the index " +
                        "50D/200D averages are unreported");
        }
        else
        {
            note.Append($"PSEi closed at {FormatNumber(close, "0.##")} versus its 50D average of ")
                .Append($"{FormatNumber(sma50, "0.##")} and 200D average of {FormatNumber(sma200, "0.##")}");
        }

        // The benchmark's own session move. This is the figure the accuracy report grades a market
        // call against, and the only one that survives the missing PSEi history, so it is printed
        // beside the trend rather than left implicit in the bars.
        if (indexReturn1dPct is decimal sessionMove)
        {
            note.Append($"; the benchmark moved {FormatNumber(sessionMove, "+0.00;-0.00;0.00")}% on the session");
        }

        if (pseiRealizedVol20dPct is decimal realizedVol)
        {
            note.Append($"; 20-session realised volatility is {FormatNumber(realizedVol, "0.##")}% annualised");
        }

        note.Append($". USD/PHP is {FormatNumber(usdPhp.Last, "0.####")}");

        if (usdPhp.Sma50 is decimal fxSma50)
        {
            note.Append(usdPhp.Last >= fxSma50
                ? $", above its 50D average of {FormatNumber(fxSma50, "0.####")} (peso weak)"
                : $", below its 50D average of {FormatNumber(fxSma50, "0.####")} (peso firm)");
        }

        if (usdPhp.Change20dPct is decimal fxChange)
        {
            note.Append($", {FormatNumber(fxChange, "0.##")}% over 20 sessions");
        }

        if (netForeignFlowPhp is decimal netForeign)
        {
            var provenance = foreignFlowSource switch
            {
                "pse-dqr-upload" => "official PSE Daily Quotation Report, uploaded",
                "pse-dqr-live" => "official PSE Daily Quotation Report, live",
                _ => "official PSE Daily Quotation Report"
            };

            note.Append($". Net foreign flow is PHP {FormatNumber(netForeign, "0.##")} ({provenance})");
        }
        else
        {
            note.Append(". Net foreign flow is unreported: no official Daily Quotation Report was available " +
                        "for this session, and neither Yahoo Finance nor the PSE Edge page publishes it");
        }

        if (macro.Us10YClosePct is decimal us10Y)
        {
            note.Append($". US 10-year yield is {FormatNumber(us10Y, "0.###")}%");

            if (macro.Us10YChange20dBps is decimal yieldChange)
            {
                note.Append($" ({FormatNumber(yieldChange, "0.#")} bps over 20 sessions)");
            }
        }

        if (macro.BrentUsd is decimal brent)
        {
            note.Append($". Brent crude is USD {FormatNumber(brent, "0.##")}/bbl");

            if (macro.BrentChange20dPct is decimal brentChange)
            {
                note.Append($" ({FormatNumber(brentChange, "0.##")}% over 20 sessions)");
            }
        }

        if (macro.EpheCloseUsd is decimal ephe)
        {
            note.Append($". EPHE (offshore PH beta) is USD {FormatNumber(ephe, "0.##")}");

            if (macro.EpheChange20dPct is decimal epheChange)
            {
                note.Append($" ({FormatNumber(epheChange, "0.##")}% over 20 sessions)");
            }
        }

        note.Append('.');
        return note.ToString();
    }

    /// <summary>
    /// The market-trend series resolved for a session: either the index's own bars, or an
    /// equal-weight proxy of heavyweight returns when the index carries no history. In the proxy
    /// case <see cref="LiveClose"/> is the exchange's own index quote (used only as the reported
    /// level) and <see cref="ProxyConstituentCount"/> records how many names backed it.
    /// </summary>
    private sealed record IndexSeries(
        IReadOnlyList<OhlcvBar> Bars,
        bool IsProxy,
        decimal? LiveClose,
        int ProxyConstituentCount);

    /// <summary>
    /// One heavyweight proxy constituent's outcome: the real bars when the feed published them,
    /// or the reason the name was skipped, so the failure message can explain every constituent.
    /// </summary>
    private sealed record ProxyConstituentFetch(IReadOnlyList<OhlcvBar>? Bars, string? Reason);
}
