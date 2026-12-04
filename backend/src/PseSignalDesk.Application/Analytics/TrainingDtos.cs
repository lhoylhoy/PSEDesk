using System.Text.Json;
using PseSignalDesk.Domain.Entities;

namespace PseSignalDesk.Application.Analytics;

/// <summary>
/// The fourteen scale-free factor inputs the money-manager model learns on. Every value is a
/// ratio, a percentage or a bounded score, so the same weight means the same thing whether
/// it is applied to a PHP 1 small cap or a PHP 400 large cap. A missing input is kept null
/// and imputed to the training mean at inference time — it is never guessed as zero.
/// <para>
/// The last two columns were added after the first twelve were promoted. Appending is safe for a
/// stored model: the live engine looks each weight up by key, so a fit that has no weight for a
/// new column contributes nothing for it instead of misaligning the older ones.
/// </para>
/// </summary>
public static class TrainedModelFeatures
{
    public const int Length = 18;

    /// <summary>Stable JSON keys. Order is the model's column order and must never change.</summary>
    public static readonly string[] Keys =
    {
        "relative_strength_63d",
        "volatility_contraction_ratio",
        "atr_pct",
        "up_down_volume_ratio_20d",
        "chaikin_money_flow_20d",
        "trend_efficiency_63d",
        "beta_252d",
        "max_drawdown_252d_pct",
        "stage_2",
        "above_sma_150",
        "rsi_distance_from_50",
        "log10_turnover_20d",
        "dist_from_ema20_atr",
        "trailing_dividend_yield_pct",
        "dist_from_sma150_pct",
        "market_breadth_above_sma50_pct",
        "index_realized_vol_20d_pct",
        "sector_composite_score"
    };

    public static readonly string[] Labels =
    {
        "Relative strength vs PSEi (63D, pp)",
        "Volatility contraction ratio",
        "ATR14 as a share of price",
        "Up/down volume ratio (20D)",
        "Chaikin money flow (20D)",
        "Trend efficiency (63D)",
        "Beta vs PSEi (252D)",
        "52-week max drawdown",
        "Weinstein Stage 2",
        "Trading above the 150D average",
        "RSI14 distance from 50",
        "Log10 of 20D turnover",
        "Distance above EMA20 (in ATR)",
        "Trailing 12M cash dividend yield (%)",
        "Distance above 150D average (%)",
        "Market breadth above 50D (%)",
        "Index 20D realized volatility (%)",
        "Sector rotation composite score"
    };


    public static string LabelFor(string key)
    {
        var index = Array.IndexOf(Keys, key);

        return index >= 0 ? Labels[index] : key;
    }

    /// <summary>Builds the vector from a stored metric row, using the same column order as <see cref="Keys"/>.</summary>
    public static decimal?[] FromMetric(
        StockDailyMetric metric,
        decimal? breadthAboveSma50Pct = null,
        decimal? indexRealizedVol20dPct = null,
        decimal? sectorCompositeScore = null)
    {
        ArgumentNullException.ThrowIfNull(metric);

        return FromValues(
            metric.RelativeStrength63d,
            metric.VolatilityContractionRatio,
            metric.AtrPct,
            metric.UpDownVolumeRatio20d,
            metric.ChaikinMoneyFlow20d,
            metric.TrendEfficiency63d,
            metric.Beta252d,
            metric.MaxDrawdown252dPct,
            string.IsNullOrWhiteSpace(metric.WeinsteinStage)
                ? null
                : metric.WeinsteinStage == "STAGE_2" ? 1m : 0m,
            metric.Sma150 is decimal sma150 ? (metric.ClosePrice > sma150 ? 1m : 0m) : null,
            metric.Rsi14 - 50m,
            metric.AvgTurnover20dPhp > 0m
                ? decimal.Round((decimal)Math.Log10((double)metric.AvgTurnover20dPhp), 6)
                : null,
            // How far the close sits above its short mean, in units of its own daily range: a
            // scale-free measure of whether the entry is a pullback or a chase. Both inputs are
            // already persisted, so this needs no extra fetch.
            metric.Ema20 > 0m && metric.Atr14 > 0m
                ? decimal.Round((metric.ClosePrice - metric.Ema20) / metric.Atr14, 6)
                : null,
            // Unreported stays null (mean-imputed) instead of being read as a 0% payer.
            metric.TrailingDividendYieldPct,
            metric.Sma150 is decimal s150 && s150 > 0m
                ? decimal.Round((metric.ClosePrice - s150) / s150 * 100m, 6)
                : null,
            breadthAboveSma50Pct,
            indexRealizedVol20dPct,
            sectorCompositeScore);
    }

    /// <summary>
    /// Column-order guard for callers that already hold the raw inputs (the live edge
    /// engine). Keeping one builder means a feature can never drift out of alignment with
    /// the weights trained on it.
    /// </summary>
    public static decimal?[] FromValues(
        decimal? relativeStrength63d,
        decimal? volatilityContractionRatio,
        decimal? atrPct,
        decimal? upDownVolumeRatio20d,
        decimal? chaikinMoneyFlow20d,
        decimal? trendEfficiency63d,
        decimal? beta252d,
        decimal? maxDrawdown252dPct,
        decimal? stage2,
        decimal? aboveSma150,
        decimal? rsiDistanceFrom50,
        decimal? log10Turnover20d,
        decimal? distFromEma20Atr,
        decimal? trailingDividendYieldPct,
        decimal? distFromSma150Pct = null,
        decimal? marketBreadthAboveSma50Pct = null,
        decimal? indexRealizedVol20dPct = null,
        decimal? sectorCompositeScore = null) =>
        new[]
        {
            relativeStrength63d,
            volatilityContractionRatio,
            atrPct,
            upDownVolumeRatio20d,
            chaikinMoneyFlow20d,
            trendEfficiency63d,
            beta252d,
            maxDrawdown252dPct,
            stage2,
            aboveSma150,
            rsiDistanceFrom50,
            log10Turnover20d,
            distFromEma20Atr,
            trailingDividendYieldPct,
            distFromSma150Pct,
            marketBreadthAboveSma50Pct,
            indexRealizedVol20dPct,
            sectorCompositeScore
        };
}


/// <summary>Mean and scale of one feature, fitted on the training slice only.</summary>
public sealed record FeatureStat(double Mean, double Scale);

/// <summary>Direct winsorized E[Net R] ridge regression head.</summary>
public sealed record ExpectedRModelPayload(double Intercept, IReadOnlyDictionary<string, double> Weights);

/// <summary>
/// Reads and writes the two JSON blobs stored on the trained model. Kept in one place so the
/// trainer, the live edge engine and the scorecard all parse the same contract.
/// </summary>
public static class TrainedModelJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static IReadOnlyDictionary<string, double> ReadWeights(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, double>(StringComparer.Ordinal);
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, double>>(json, Options)
                   ?? new Dictionary<string, double>(StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            return new Dictionary<string, double>(StringComparer.Ordinal);
        }
    }

    public static IReadOnlyDictionary<string, FeatureStat> ReadStats(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, FeatureStat>(StringComparer.Ordinal);
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, FeatureStat>>(json, Options)
                   ?? new Dictionary<string, FeatureStat>(StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            return new Dictionary<string, FeatureStat>(StringComparer.Ordinal);
        }
    }

    public static string WriteWeights(IReadOnlyDictionary<string, double> weights) =>
        JsonSerializer.Serialize(weights, Options);

    public static string WriteStats(IReadOnlyDictionary<string, FeatureStat> stats) =>
        JsonSerializer.Serialize(stats, Options);

    public static ExpectedRModelPayload? ReadExpectedRModel(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ExpectedRModelPayload>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string WriteExpectedRModel(ExpectedRModelPayload payload) =>
        JsonSerializer.Serialize(payload, Options);
}
