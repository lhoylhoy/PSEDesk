using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Application.Portfolio;

namespace PseSignalDesk.Tests.Application.Portfolio;

/// <summary>
/// The correlation haircut is the book's "same bet twice" guard, so it is tested on its own:
/// the measure, the bands, and every case where it must <b>not</b> fire (a hedge, a thin
/// overlap, a flat series, an unknown ticker, a pyramid add).
/// </summary>
public sealed class PortfolioCorrelationServiceTests
{
    [Fact]
    public void Two_identical_return_series_correlate_at_one()
    {
        var closes = BuildCloses(Pattern(63));

        Assert.Equal(1m, PortfolioCorrelationService.ComputeCorrelation(closes, closes));
    }

    [Fact]
    public void A_mirrored_series_is_a_hedge_and_is_never_haircut()
    {
        var candidate = BuildCloses(Pattern(63));
        var hedge = BuildCloses(Pattern(63).Select(value => -value).ToArray());

        Assert.Equal(-1m, PortfolioCorrelationService.ComputeCorrelation(candidate, hedge));

        var (multiplier, warning) = PortfolioCorrelationService.ComputeHaircut(
            "AAA",
            new[] { "BBB" },
            Series(("AAA", candidate), ("BBB", hedge)));

        Assert.Equal(1m, multiplier);
        Assert.Null(warning);
    }

    [Fact]
    public void A_duplicate_holding_halves_the_risk_and_names_the_holding()
    {
        var closes = BuildCloses(Pattern(63));
        var series = Series(("AAA", closes), ("SM", closes));

        var (multiplier, warning) = PortfolioCorrelationService.ComputeHaircut(
            "AAA",
            new[] { "SM" },
            series);

        Assert.Equal(PortfolioCorrelationService.HighCorrelationMultiplier, multiplier);
        Assert.NotNull(warning);
        Assert.Contains("SM", warning!, StringComparison.Ordinal);
        Assert.Contains("return correlation", warning, StringComparison.Ordinal);
    }


    /// <summary>
    /// Both series are built from two orthogonal, equal-length signals, so <c>weight</c> is the
    /// design correlation exactly: 0.95 is the same exposure, 0.80 is a cousin, 0.40 is a
    /// genuinely different bet.
    /// </summary>
    [Theory]
    [InlineData(0.95, 0.50)]
    [InlineData(0.80, 0.75)]
    [InlineData(0.40, 1.00)]
    public void The_haircut_follows_the_measured_correlation_band(double weight, double expectedMultiplier)
    {
        var candidate = BuildCloses(Alternating(60));
        var other = BuildCloses(MixedReturns((decimal)weight));

        var correlation = PortfolioCorrelationService.ComputeCorrelation(candidate, other);

        Assert.NotNull(correlation);
        Assert.Equal((decimal)weight, correlation!.Value, 1);

        var (multiplier, warning) = PortfolioCorrelationService.ComputeHaircut(
            "AAA",
            new[] { "BBB" },
            Series(("AAA", candidate), ("BBB", other)));

        Assert.Equal((decimal)expectedMultiplier, multiplier);

        if (multiplier < 1m)
        {
            Assert.NotNull(warning);
        }
        else
        {
            Assert.Null(warning);
        }
    }

    [Fact]
    public void MaxPairCorrelation_reports_the_worst_pair_in_the_book()
    {
        var shared = BuildCloses(Pattern(63));
        var hedge = BuildCloses(Pattern(63).Select(value => -value).ToArray());
        var series = Series(("SM", shared), ("SMPH", shared), ("AAA", hedge));

        var worst = PortfolioCorrelationService.MaxPairCorrelation(new[] { "SM", "SMPH", "AAA" }, series);

        Assert.NotNull(worst);
        Assert.Equal("SM/SMPH", worst!.Value.Pair);
        Assert.Equal(1m, worst.Value.Correlation);

        // A single holding has no pair to measure, and an empty series proves nothing.
        Assert.Null(PortfolioCorrelationService.MaxPairCorrelation(new[] { "SM" }, series));
        Assert.Null(PortfolioCorrelationService.MaxPairCorrelation(new[] { "SM", "SMPH" }, null));
    }

    [Fact]
    public void A_thin_overlap_gets_no_haircut_because_there_is_nothing_to_prove()
    {
        var closes = BuildCloses(Pattern(5));

        Assert.Null(PortfolioCorrelationService.ComputeCorrelation(closes, closes));

        var (multiplier, warning) = PortfolioCorrelationService.ComputeHaircut(
            "AAA",
            new[] { "BBB" },
            Series(("AAA", closes), ("BBB", closes)));

        Assert.Equal(1m, multiplier);
        Assert.Null(warning);
    }

    [Fact]
    public void A_flat_series_has_no_measurable_correlation()
    {
        var flat = Enumerable.Repeat(10m, 64).ToList();
        var moving = BuildCloses(Pattern(63));

        Assert.Null(PortfolioCorrelationService.ComputeCorrelation(flat, moving));
        Assert.Equal(
            1m,
            PortfolioCorrelationService.ComputeHaircut(
                "AAA",
                new[] { "BBB" },
                Series(("AAA", flat), ("BBB", moving))).Multiplier);
    }

    [Fact]
    public void An_unknown_candidate_an_empty_book_and_a_pyramid_are_all_left_alone()
    {
        var closes = BuildCloses(Pattern(63));
        var series = Series(("AAA", closes), ("SM", closes));

        Assert.Equal(1m, PortfolioCorrelationService.ComputeHaircut("ZZZ", new[] { "SM" }, series).Multiplier);
        Assert.Equal(1m, PortfolioCorrelationService.ComputeHaircut(null, new[] { "SM" }, series).Multiplier);
        Assert.Equal(1m, PortfolioCorrelationService.ComputeHaircut("AAA", Array.Empty<string>(), series).Multiplier);
        Assert.Equal(1m, PortfolioCorrelationService.ComputeHaircut("AAA", new[] { "AAA" }, series).Multiplier);
        Assert.Equal(
            1m,
            PortfolioCorrelationService.ComputeHaircut("AAA", new[] { "SM" }, closesByTicker: null).Multiplier);
    }

    [Fact]
    public void BuildCloseSeries_is_point_in_time_and_drops_unusable_rows()
    {
        var session = new DateOnly(2026, 11, 24);
        var metrics = new[]
        {
            new StockDailyMetric { TradeDate = session.AddDays(-2), Ticker = "AAA", ClosePrice = 10m },
            new StockDailyMetric { TradeDate = session.AddDays(-1), Ticker = "AAA", ClosePrice = 11m },
            new StockDailyMetric { TradeDate = session, Ticker = "AAA", ClosePrice = 12m },
            new StockDailyMetric { TradeDate = session, Ticker = "AAA", ClosePrice = 0m },
            // A later session must never leak into an older run.
            new StockDailyMetric { TradeDate = session.AddDays(1), Ticker = "AAA", ClosePrice = 13m }
        };

        var series = PortfolioCorrelationService.BuildCloseSeries(metrics, session);

        Assert.Equal(new[] { 10m, 11m, 12m }, series["AAA"].ToArray());
    }

    /// <summary>63 returns with real variance and no trend, so the measure is defined.</summary>
    private static decimal[] Pattern(int count) =>
        Enumerable.Range(0, count).Select(index => ((index % 7) - 3) * 0.004m).ToArray();

    /// <summary>Period-4 signal, mean zero, orthogonal to <see cref="SecondSignal"/>.</summary>
    private static decimal[] Alternating(int count) =>
        Enumerable.Range(0, count).Select(index => index % 4 < 2 ? 0.01m : -0.01m).ToArray();

    /// <summary>Period-2 signal, mean zero, orthogonal to <see cref="Alternating"/>.</summary>
    private static decimal[] SecondSignal(int count) =>
        Enumerable.Range(0, count).Select(index => index % 2 == 0 ? 0.01m : -0.01m).ToArray();

    /// <summary>A return series whose correlation with <see cref="Alternating"/> is exactly <paramref name="weight"/>.</summary>
    private static decimal[] MixedReturns(decimal weight)
    {
        var complement = (decimal)Math.Sqrt((double)(1m - (weight * weight)));
        var primary = Alternating(60);
        var secondary = SecondSignal(60);

        return Enumerable.Range(0, 60)
            .Select(index => (weight * primary[index]) + (complement * secondary[index]))
            .ToArray();
    }

    private static List<decimal> BuildCloses(params decimal[] returns)
    {
        var closes = new List<decimal>(returns.Length + 1) { 100m };
        var price = 100m;

        foreach (var dailyReturn in returns)
        {
            price *= 1m + dailyReturn;
            closes.Add(decimal.Round(price, 6, MidpointRounding.AwayFromZero));
        }

        return closes;
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<decimal>> Series(
        params (string Ticker, IReadOnlyList<decimal> Closes)[] entries) =>
        entries.ToDictionary(entry => entry.Ticker, entry => entry.Closes, StringComparer.OrdinalIgnoreCase);
}
