using PseSignalDesk.Domain.Entities;

namespace PseSignalDesk.Application.Analytics;

/// <summary>
/// The promoted money-manager model projected into exactly the shape the live edge engine
/// needs. Only a model that beat its neutral prior on held-out trades can be constructed
/// here, so the live path cannot accidentally price with a rejected fit.
/// </summary>
public sealed record LearnedEdgeModel(
    string Horizon,
    double Intercept,
    IReadOnlyDictionary<string, double> Weights,
    IReadOnlyDictionary<string, FeatureStat> Stats,
    decimal KellyFractionMultiplier,
    decimal? ConditionalAvgWinR = null,
    decimal? ConditionalAvgLossR = null,
    double? ExpectedRIntercept = null,
    IReadOnlyDictionary<string, double>? ExpectedRWeights = null)
{
    /// <summary>A learned feature tilt may move the calibrated odds by at most six probability points.</summary>
    public const decimal MaximumTilt = 0.06m;

    /// <summary>How much of the model's feature deviation from its calibrated prior is applied.</summary>
    public const decimal BlendWeight = 0.50m;

    /// <summary>The neutral full-Kelly fraction the Quarter-Kelly stake already represents.</summary>
    public const decimal NeutralKellyMultiplier = 0.25m;

    /// <summary>Whether a direct winsorized E[Net R] ridge head is available.</summary>
    public bool HasExpectedRModel => ExpectedRIntercept.HasValue && ExpectedRWeights is { Count: > 0 };

    /// <summary>Builds the live view, or null when no promoted model exists for the horizon.</summary>
    public static LearnedEdgeModel? FromActive(TrainedHorizonModel? model)
    {
        if (model is null || !model.IsActive)
        {
            return null;
        }

        var weights = TrainedModelJson.ReadWeights(model.WeightsJson);
        var stats = TrainedModelJson.ReadStats(model.FeatureStatsJson);

        if (weights.Count == 0 || stats.Count == 0)
        {
            return null;
        }

        var expectedR = TrainedModelJson.ReadExpectedRModel(model.ExpectedRWeightsJson);

        return new LearnedEdgeModel(
            model.Horizon.ToString(),
            (double)model.Intercept,
            weights,
            stats,
            model.OptimalKellyFractionMultiplier > 0m
                ? model.OptimalKellyFractionMultiplier
                : NeutralKellyMultiplier,
            model.ConditionalAvgWinR,
            model.ConditionalAvgLossR,
            expectedR?.Intercept,
            expectedR?.Weights);
    }

    /// <summary>Probability the model assigns to one candidate's factor snapshot.</summary>
    public decimal Probability(decimal?[] features) =>
        decimal.Round((decimal)Sigmoid(ResidualLogOdds(features)), 6, MidpointRounding.AwayFromZero);

    /// <summary>The model's own base rate: the probability of an average candidate.</summary>
    public decimal BaseProbability =>
        decimal.Round((decimal)Sigmoid(Intercept), 6, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Feature-only log-odds (<c>w · z</c>), excluding the base-rate intercept.
    /// </summary>
    public double FeatureLogOdds(decimal?[] features)
    {
        ArgumentNullException.ThrowIfNull(features);

        var eta = 0d;

        for (var index = 0; index < TrainedModelFeatures.Length && index < features.Length; index++)
        {
            var key = TrainedModelFeatures.Keys[index];

            if (!Weights.TryGetValue(key, out var weight) || weight == 0d)
            {
                continue;
            }

            var standardized = StandardizeValue(features[index], key);
            eta += weight * standardized;
        }

        return eta;
    }

    /// <summary>
    /// The learned log-odds beyond the structural prior: <c>intercept + w · z</c> over the
    /// standardized factors.
    /// </summary>
    public double ResidualLogOdds(decimal?[] features) => Intercept + FeatureLogOdds(features);

    private double StandardizeValue(decimal? rawValue, string key) =>
        rawValue is decimal value &&
        Stats.TryGetValue(key, out var stat) &&
        stat.Scale > 0d
            ? ((double)value - stat.Mean) / stat.Scale
            : 0d;

    /// <summary>
    /// Bounded probability tilt: half the model's deviation from its own base rate, capped at
    /// six points.
    /// </summary>
    public decimal Tilt(decimal?[] features)
    {
        var deviation = (Probability(features) - BaseProbability) * BlendWeight;

        return decimal.Round(
            Math.Clamp(deviation, -MaximumTilt, MaximumTilt),
            4,
            MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Residual tilt with full intercept recalibration: the learned <see cref="Intercept"/>
    /// corrects systematic base-rate bias in <paramref name="priorProbability"/> without hitting
    /// the ±6pp wall, while multi-feature deviations (<c>w · z</c>) remain blended at 50% and
    /// clamped to <see cref="MaximumTilt"/>.
    /// </summary>
    public decimal ResidualTilt(decimal priorProbability, decimal?[] features)
    {
        ArgumentNullException.ThrowIfNull(features);

        var prior = Math.Clamp(priorProbability, 0.01m, 0.99m);
        var priorLogit = Logit((double)prior);
        var calibratedPrior = (decimal)Sigmoid(priorLogit + Intercept);
        var fullPosterior = (decimal)Sigmoid(priorLogit + Intercept + FeatureLogOdds(features));
        var featureTilt = Math.Clamp(
            (fullPosterior - calibratedPrior) * BlendWeight,
            -MaximumTilt,
            MaximumTilt);
        var finalProb = Math.Clamp(calibratedPrior + featureTilt, 0.05m, 0.95m);

        return decimal.Round(finalProb - prior, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Predicts expected net R directly from the winsorized ridge regression head, clamped to
    /// <c>[-1.5, 2.0]</c> so extreme factor readings cannot extrapolate unrealistically.
    /// </summary>
    public decimal PredictExpectedR(decimal?[] features)
    {
        ArgumentNullException.ThrowIfNull(features);

        if (!HasExpectedRModel)
        {
            return 0m;
        }

        var prediction = ExpectedRIntercept!.Value;
        var weights = ExpectedRWeights!;

        for (var index = 0; index < TrainedModelFeatures.Length && index < features.Length; index++)
        {
            var key = TrainedModelFeatures.Keys[index];
            if (!weights.TryGetValue(key, out var weight) || weight == 0d)
            {
                continue;
            }

            prediction += weight * StandardizeValue(features[index], key);
        }

        return decimal.Round(
            Math.Clamp((decimal)prediction, -1.5m, 2.0m),
            4,
            MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Rescales the Quarter-Kelly stake so the learned full-Kelly fraction is what actually
    /// funds the trade: 0.25x leaves the stake untouched, 0.15x cuts it to 0.6x.
    /// </summary>
    public decimal KellyScale =>
        decimal.Round(KellyFractionMultiplier / NeutralKellyMultiplier, 4, MidpointRounding.AwayFromZero);

    private static double Sigmoid(double eta) =>
        eta >= 0d
            ? 1d / (1d + Math.Exp(-eta))
            : Math.Exp(eta) / (1d + Math.Exp(eta));

    private static double Logit(double probability)
    {
        var clamped = Math.Clamp(probability, 1e-6d, 1d - 1e-6d);

        return Math.Log(clamped / (1d - clamped));
    }
}
