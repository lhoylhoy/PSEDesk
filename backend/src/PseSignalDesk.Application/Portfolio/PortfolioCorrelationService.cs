using System.Globalization;
using PseSignalDesk.Domain.Entities;

namespace PseSignalDesk.Application.Portfolio;

/// <summary>
/// The book's correlation haircut. A new long whose returns duplicate an exposure the desk
/// already carries is the same bet counted twice, so it is funded at a fraction of its risk unit.
/// <para>
/// The measure is the Pearson correlation of daily returns over the trailing
/// <see cref="ReturnWindow"/> sessions, built from the stored metric rows. Only <b>positive</b>
/// correlation counts — a strongly negative one is a hedge, not a duplicate — and a pair with
/// fewer than <see cref="MinimumOverlappingReturns"/> overlapping returns is left at 1.00x,
/// because a haircut without evidence would be a guess. Same-ticker orders are skipped too: a
/// legal pyramid add is one position growing, not a second bet on the same name, and the pyramid
/// ladder already sizes it. The multiplier is applied inside the order governor's clamp, so it
/// scales risk only — it never changes a price, a stop, a target or a verdict.
/// </para>
/// </summary>
public static class PortfolioCorrelationService
{
    /// <summary>Sessions of daily returns the correlation is measured over.</summary>
    public const int ReturnWindow = 63;

    /// <summary>Overlapping returns a pair needs before it may be haircut at all.</summary>
    public const int MinimumOverlappingReturns = 20;

    /// <summary>
    /// Calendar days of stored metrics to read so <see cref="ReturnWindow"/> sessions survive
    /// weekends, holidays and suspensions (63 sessions is roughly 90 calendar days).
    /// </summary>
    public const int LookbackCalendarDays = ReturnWindow * 2;

    /// <summary>At or above this correlation the candidate is treated as the same exposure.</summary>
    public const decimal HighCorrelationThreshold = 0.85m;

    /// <summary>At or above this correlation (but below the high band) the risk is trimmed.</summary>
    public const decimal ModerateCorrelationThreshold = 0.70m;

    public const decimal HighCorrelationMultiplier = 0.50m;

    public const decimal ModerateCorrelationMultiplier = 0.75m;

    /// <summary>
    /// Close series per ticker, oldest first, from stored metric rows. Rows dated after
    /// <paramref name="asOfDate"/> are dropped: re-running an old session must not see a price
    /// that session did not have. Non-positive closes are dropped rather than allowed to
    /// manufacture a -100% return.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<decimal>> BuildCloseSeries(
        IEnumerable<StockDailyMetric> metrics,
        DateOnly asOfDate) =>
        metrics
            .Where(metric => metric.TradeDate <= asOfDate && metric.ClosePrice > 0m)
            .GroupBy(metric => metric.Ticker, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<decimal>)group
                    .OrderBy(metric => metric.TradeDate)
                    .Select(metric => metric.ClosePrice)
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The haircut for one candidate against the open book. Returns 1.00x with no warning
    /// whenever there is nothing to prove: an unknown candidate, an empty book, a series too
    /// short to measure, or a book that simply does not move with this name.
    /// </summary>
    public static (decimal Multiplier, string? Warning) ComputeHaircut(
        string? candidateTicker,
        IReadOnlyList<string> openTickers,
        IReadOnlyDictionary<string, IReadOnlyList<decimal>>? closesByTicker)
    {
        if (string.IsNullOrWhiteSpace(candidateTicker) ||
            closesByTicker is null ||
            openTickers.Count == 0 ||
            !closesByTicker.TryGetValue(candidateTicker, out var candidateCloses))
        {
            return (1m, null);
        }

        decimal worstCorrelation = 0m;
        string? worstTicker = null;

        foreach (var ticker in openTickers)
        {
            if (string.IsNullOrWhiteSpace(ticker) ||
                string.Equals(ticker, candidateTicker, StringComparison.OrdinalIgnoreCase) ||
                !closesByTicker.TryGetValue(ticker, out var otherCloses))
            {
                continue;
            }

            if (ComputeCorrelation(candidateCloses, otherCloses) is decimal correlation &&
                correlation > worstCorrelation)
            {
                worstCorrelation = correlation;
                worstTicker = ticker.Trim().ToUpperInvariant();
            }
        }

        if (worstTicker is null || worstCorrelation < ModerateCorrelationThreshold)
        {
            return (1m, null);
        }

        var multiplier = worstCorrelation >= HighCorrelationThreshold
            ? HighCorrelationMultiplier
            : ModerateCorrelationMultiplier;

        var warning =
            $"{worstTicker} moves with this name ({ReturnWindow}-session return correlation " +
            $"{worstCorrelation.ToString("0.00", CultureInfo.InvariantCulture)}), " +
            $"so the per-trade risk is scaled to {multiplier.ToString("0.00", CultureInfo.InvariantCulture)}x.";

        return (multiplier, warning);
    }

    /// <summary>
    /// Pearson correlation of the two series' overlapping daily returns, or null when the
    /// overlap is shorter than <see cref="MinimumOverlappingReturns"/> or either side has no
    /// variance (a flat or suspended series cannot be measured). Both series are assumed to end
    /// on the same session — which is what the stored range gives — so the overlap is their tail.
    /// </summary>
    public static decimal? ComputeCorrelation(
        IReadOnlyList<decimal> candidateCloses,
        IReadOnlyList<decimal> otherCloses)
    {
        var candidateReturns = ComputeReturns(candidateCloses);
        var otherReturns = ComputeReturns(otherCloses);
        var length = Math.Min(candidateReturns.Count, otherReturns.Count);

        if (length < MinimumOverlappingReturns)
        {
            return null;
        }

        var candidate = candidateReturns.Skip(candidateReturns.Count - length).ToList();
        var other = otherReturns.Skip(otherReturns.Count - length).ToList();
        var candidateMean = candidate.Average();
        var otherMean = other.Average();

        decimal covariance = 0m;
        decimal candidateVariance = 0m;
        decimal otherVariance = 0m;

        for (var index = 0; index < length; index++)
        {
            var candidateDeviation = candidate[index] - candidateMean;
            var otherDeviation = other[index] - otherMean;

            covariance += candidateDeviation * otherDeviation;
            candidateVariance += candidateDeviation * candidateDeviation;
            otherVariance += otherDeviation * otherDeviation;
        }

        if (candidateVariance <= 0m || otherVariance <= 0m)
        {
            return null;
        }

        var correlation = covariance / (decimal)Math.Sqrt((double)(candidateVariance * otherVariance));

        return Math.Clamp(decimal.Round(correlation, 4, MidpointRounding.AwayFromZero), -1m, 1m);
    }

    /// <summary>
    /// The highest positive return correlation between any two of <paramref name="tickers"/>,
    /// with the pair that produced it. Null when the book holds fewer than two names or no pair
    /// has a measurable overlap; the prompt and the ticket then say nothing rather than guess.
    /// </summary>
    public static (decimal Correlation, string Pair)? MaxPairCorrelation(
        IReadOnlyList<string> tickers,
        IReadOnlyDictionary<string, IReadOnlyList<decimal>>? closesByTicker)
    {
        if (closesByTicker is null)
        {
            return null;
        }

        var distinct = tickers
            .Where(ticker => !string.IsNullOrWhiteSpace(ticker))
            .Select(ticker => ticker.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        (decimal Correlation, string Pair)? worst = null;

        for (var left = 0; left < distinct.Count; left++)
        {
            for (var right = left + 1; right < distinct.Count; right++)
            {
                if (!closesByTicker.TryGetValue(distinct[left], out var leftCloses) ||
                    !closesByTicker.TryGetValue(distinct[right], out var rightCloses) ||
                    ComputeCorrelation(leftCloses, rightCloses) is not decimal correlation ||
                    correlation <= 0m)
                {
                    continue;
                }

                if (worst is null || correlation > worst.Value.Correlation)
                {
                    worst = (correlation, $"{distinct[left]}/{distinct[right]}");
                }
            }
        }

        return worst;
    }

    /// <summary>Simple daily returns of a close series, oldest first.</summary>
    public static IReadOnlyList<decimal> ComputeReturns(IReadOnlyList<decimal> closes)
    {
        var returns = new List<decimal>(Math.Max(0, closes.Count - 1));

        for (var index = 1; index < closes.Count; index++)
        {
            var previous = closes[index - 1];
            if (previous <= 0m)
            {
                continue;
            }

            returns.Add((closes[index] - previous) / previous);
        }

        return returns;
    }
}
