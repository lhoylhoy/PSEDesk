using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Research;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Tests.Application.MarketData;

public sealed class MarketDataMapperTests
{
    [Fact]
    public void ToCandidate_prints_the_rank_the_candidate_list_was_ordered_by()
    {
        var metric = BuildMetric("VAL");
        var profile = HorizonProfile.For(SignalHorizon.MONTH);
        var context = new FundamentalEdgeContext(
            PeerValuation: new PeerValuationContextDto(15m, 2.2m, 14m, -33m, -24m, "DISCOUNT"));

        var plain = MarketDataMapper.ToCandidate(metric, profile: profile);
        var ranked = MarketDataMapper.ToCandidate(metric, profile: profile, institutionalContext: context);

        // A caller with no institutional context still sees the context-free score, which is what
        // every replay and golden snapshot was published against.
        Assert.Equal(
            decimal.Round(
                QuantitativeFilterService.ComputeHorizonScore(metric, profile),
                2,
                MidpointRounding.AwayFromZero),
            plain.HorizonScore);

        // A caller that ranked with the sleeve must print the sleeve-aware number, or the model
        // reads a score table that does not sort the way the candidate list it was given does.
        Assert.Equal(
            decimal.Round(
                QuantitativeFilterService.ComputeRankScore(metric, profile, context),
                2,
                MidpointRounding.AwayFromZero),
            ranked.HorizonScore);
        Assert.True(ranked.HorizonScore > plain.HorizonScore);
    }

    [Fact]
    public void DeserializeBarrierStats_reads_a_legacy_row_without_the_new_columns()
    {
        // Rows persisted before the trailing-exit split carry only the eight original fields.
        // They must still deserialize, with TrailingExits/EffectiveTrials defaulting to zero
        // (which callers read as "unknown"), never throwing and never losing the sample.
        const string legacy = """
            {"WEEK":{"trials":72,"wins":30,"targetHits":17,"stopOuts":33,"expiries":22,
                     "winRate":0.41,"averageWinR":1.0557,"averageLossR":0.8566}}
            """;

        var stats = MarketDataMapper.DeserializeBarrierStats(legacy, SignalHorizon.WEEK);

        Assert.NotNull(stats);
        Assert.Equal(72, stats.Trials);
        Assert.Equal(30, stats.Wins);
        Assert.Equal(0, stats.TrailingExits);
        Assert.Equal(0m, stats.EffectiveTrials);
    }

    private static StockDailyMetric BuildMetric(string ticker) =>
        new()
        {
            TradeDate = new DateOnly(2026, 11, 24),
            Ticker = ticker,
            CompanyName = $"{ticker} Holdings",
            Sector = "Industrial",
            ClosePrice = 10m,
            ChangePct = 1m,
            AvgTurnover20dPhp = 25_000_000m,
            VolumeRatioVs20d = 1.1m,
            Rsi14 = 55m,
            Ema20 = 9.5m,
            Sma50 = 9m,
            Sma200 = 8m,
            Atr14 = 0.4m,
            SupportLevel = 9m,
            ResistanceLevel = 11m,
            NetForeignTodayPhp = 1_000_000m,
            QuantPreScore = 68
        };
}
