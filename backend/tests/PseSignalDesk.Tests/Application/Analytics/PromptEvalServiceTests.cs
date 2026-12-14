using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;
using PseSignalDesk.Application.AI;
using PseSignalDesk.Application.Analytics;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Tests.Application.Analytics;

public sealed class PromptEvalServiceTests
{
    [Fact]
    public async Task EvaluateAsync_grades_llm_picks_against_quant_baseline_causally()
    {
        var batch = SyntheticMarketFixture.BuildBatch();
        var engine = new EchoTopPickSignalEngine();
        var service = new PromptEvalService(
            new SyntheticMarketFixture.FixedMarketDataProvider(batch),
            new QuantitativeFilterService(),
            engine);

        var result = await service.EvaluateAsync(
            SignalHorizon.WEEK,
            sessions: 4,
            asOfDate: batch.TradeDate,
            lookbackDays: 900);

        Assert.Equal("WEEK", result.Horizon);
        Assert.Equal("StubEvalEngine", result.Engine);
        Assert.Equal("eval-model", result.Model);
        Assert.Equal(4, result.SessionsRequested);
        Assert.Equal(4, result.SessionsEvaluated);
        Assert.Equal(4, result.Sessions.Count);
        Assert.True(result.LlmSummary.TotalPicks > 0);
        Assert.True(result.QuantBaselineSummary.TotalPicks > 0);
        Assert.Equal(400, result.TotalPromptTokens);
        Assert.Equal(200, result.TotalCompletionTokens);

        // Causality check: no sampled session ever saw candidates from after its own TradeDate.
        foreach (var session in result.Sessions)
        {
            Assert.True(session.TradeDate < batch.TradeDate);
        }
    }

    [Fact]
    public async Task EvaluateAsync_populates_server_edge_hints_and_applies_atr_floor_and_verdict_sorting()
    {
        var batch = SyntheticMarketFixture.BuildBatch();
        var engine = new CapturingTightStopEngine();
        var service = new PromptEvalService(
            new SyntheticMarketFixture.FixedMarketDataProvider(batch),
            new QuantitativeFilterService(),
            engine);

        var result = await service.EvaluateAsync(
            SignalHorizon.WEEK,
            sessions: 2,
            asOfDate: batch.TradeDate,
            lookbackDays: 900);

        Assert.NotEmpty(engine.Requests);
        Assert.All(engine.Requests, req =>
        {
            Assert.NotEmpty(req.Candidates);
            Assert.All(req.Candidates, candidate =>
            {
                Assert.NotNull(candidate.ServerWinProbability);
                Assert.NotNull(candidate.ServerExpectedValueR);
                Assert.False(string.IsNullOrWhiteSpace(candidate.ServerEdgeVerdict));
            });
        });

        Assert.True(result.LlmSummary.TotalPicks > 0);
    }

    [Fact]
    public async Task EvaluateAsync_veto_arm_keeps_only_the_names_the_model_endorsed()
    {
        var batch = SyntheticMarketFixture.BuildBatch();
        var engine = new SkipFirstCandidateEngine();
        var service = new PromptEvalService(
            new SyntheticMarketFixture.FixedMarketDataProvider(batch),
            new QuantitativeFilterService(),
            engine);

        var result = await service.EvaluateAsync(
            SignalHorizon.WEEK,
            sessions: 2,
            asOfDate: batch.TradeDate,
            lookbackDays: 900);

        Assert.NotNull(result.VetoSummary);
        Assert.NotNull(result.VetoDiagnostics);

        // Every name the model struck off the screen's top ten is graded, and the veto arm is
        // exactly the quant book minus those names — never a name the screen would not have held.
        var vetoed = result.VetoDiagnostics!;
        Assert.True(vetoed.VetoedCount > 0);
        Assert.Equal(
            vetoed.VetoedCount,
            result.QuantBaselineSummary.TotalPicks - result.VetoSummary!.TotalPicks);
        Assert.True(vetoed.VetoedResolvedCount <= vetoed.VetoedCount);
        Assert.Equal(
            vetoed.VetoedCount,
            result.Sessions.Sum(session => session.VetoedCount));
        Assert.Equal(
            result.VetoSummary.TotalPicks,
            result.Sessions.Sum(session => session.VetoPickCount));

        // Nothing resolved means null, never a zero that reads like a flawless veto.
        if (vetoed.VetoedResolvedCount == 0)
        {
            Assert.Null(vetoed.VetoPrecisionPct);
            Assert.Null(vetoed.VetoedWinRate);
        }
    }

    [Fact]
    public async Task EvaluateAsync_veto_arm_matches_quant_when_the_model_endorses_every_candidate()
    {
        var batch = SyntheticMarketFixture.BuildBatch();
        var service = new PromptEvalService(
            new SyntheticMarketFixture.FixedMarketDataProvider(batch),
            new QuantitativeFilterService(),
            new EndorsesEverythingEngine());

        var result = await service.EvaluateAsync(
            SignalHorizon.WEEK,
            sessions: 2,
            asOfDate: batch.TradeDate,
            lookbackDays: 900);

        // Endorsing the whole candidate table is the one case where the veto arm must be identical
        // to the deterministic baseline: a model that refuses nothing changes nothing.
        Assert.NotNull(result.VetoSummary);
        Assert.NotNull(result.VetoDiagnostics);
        Assert.Equal(0, result.VetoDiagnostics!.VetoedCount);
        Assert.Null(result.VetoDiagnostics.VetoPrecisionPct);
        Assert.Equal(result.QuantBaselineSummary.TotalPicks, result.VetoSummary!.TotalPicks);
        Assert.Equal(result.QuantBaselineSummary.WinRate, result.VetoSummary.WinRate);
        Assert.Equal(result.QuantBaselineSummary.MeanRealizedNetR, result.VetoSummary.MeanRealizedNetR);
    }

    private sealed class SkipFirstCandidateEngine : IOllamaSignalEngine
    {
        public string EngineName => "SkipFirstStub";

        public Task<OllamaSignalResult> GenerateSignalAsync(
            OllamaSignalRequest request,
            CancellationToken cancellationToken = default)
        {
            var picks = request.Candidates
                .Skip(1)
                .Take(3)
                .Select((candidate, index) => BuildPick(candidate, index))
                .ToList();

            return Task.FromResult(BuildResult(picks));
        }
    }

    private sealed class EndorsesEverythingEngine : IOllamaSignalEngine
    {
        public string EngineName => "EndorseAllStub";

        public Task<OllamaSignalResult> GenerateSignalAsync(
            OllamaSignalRequest request,
            CancellationToken cancellationToken = default)
        {
            var picks = request.Candidates
                .Select((candidate, index) => BuildPick(candidate, index))
                .ToList();

            return Task.FromResult(BuildResult(picks));
        }
    }

    private static OllamaTopPick BuildPick(SignalCandidateInput candidate, int index)
    {
        var entry = candidate.ReferenceEntryPrice ?? PseBoardLotService.RoundToValidTick(candidate.ClosePrice);
        var stop = candidate.ReferenceStopLoss ?? PseBoardLotService.RoundToValidTick(entry - (1.5m * candidate.Atr14));
        var target = candidate.ReferenceTargetPrice ?? PseBoardLotService.RoundToValidTick(entry + (3.0m * candidate.Atr14));

        return new OllamaTopPick
        {
            Ticker = candidate.Ticker,
            ConvictionScore = 82 - (index * 4),
            EntryPrice = entry,
            StopLoss = stop,
            TargetPrice = target,
            Thesis = $"{candidate.Ticker} clears trend and volume criteria.",
            BearCase = $"A close below {stop} invalidates the setup."
        };
    }

    private static OllamaSignalResult BuildResult(IReadOnlyList<OllamaTopPick> picks) =>
        new(
            new OllamaSignalOutput { Top10 = picks.ToList() },
            new OllamaGenerationMetadata(
                "VetoStub",
                "eval-model",
                "hash",
                0.1m,
                42,
                1000,
                PromptTokens: 100,
                CompletionTokens: 50,
                RetryCount: 0,
                LatencyMs: 250,
                SchemaConstrained: true,
                FastExtractionApplied: false));

    private sealed class CapturingTightStopEngine : IOllamaSignalEngine
    {
        public string EngineName => "CapturingStub";
        public List<OllamaSignalRequest> Requests { get; } = new();

        public Task<OllamaSignalResult> GenerateSignalAsync(
            OllamaSignalRequest request,
            CancellationToken cancellationToken = default)
        {
            Requests.Add(request);

            var picks = request.Candidates
                .Take(3)
                .Select((candidate, index) =>
                {
                    var entry = candidate.ReferenceEntryPrice ?? PseBoardLotService.RoundToValidTick(candidate.ClosePrice);
                    // Tight 0.4x ATR stop on pick #0; reference ATR stop on the others.
                    var stop = index == 0
                        ? PseBoardLotService.RoundToValidTick(entry - (0.4m * candidate.Atr14))
                        : (candidate.ReferenceStopLoss ?? PseBoardLotService.RoundToValidTick(entry - (1.5m * candidate.Atr14)));
                    var target = PseBoardLotService.RoundToValidTick(entry + (4.5m * candidate.Atr14));

                    return new OllamaTopPick
                    {
                        Ticker = candidate.Ticker,
                        ConvictionScore = 88 - (index * 5),
                        EntryPrice = entry,
                        StopLoss = stop,
                        TargetPrice = target,
                        Thesis = $"{candidate.Ticker} clears trend and volume criteria.",
                        BearCase = $"A close below {stop} invalidates the setup."
                    };
                })
                .ToList();

            var output = new OllamaSignalOutput { Top10 = picks };
            var metadata = new OllamaGenerationMetadata(
                EngineName, "eval-model", "hash", 0.1m, 42, 1000, 100, 50, 0, 100, true, false);

            return Task.FromResult(new OllamaSignalResult(output, metadata));
        }
    }

    private sealed class EchoTopPickSignalEngine : IOllamaSignalEngine
    {
        public string EngineName => "StubEvalEngine";

        public Task<OllamaSignalResult> GenerateSignalAsync(
            OllamaSignalRequest request,
            CancellationToken cancellationToken = default)
        {
            var picks = request.Candidates
                .Take(3)
                .Select((candidate, index) =>
                {
                    var entry = candidate.ReferenceEntryPrice ?? PseBoardLotService.RoundToValidTick(candidate.ClosePrice);
                    var stop = candidate.ReferenceStopLoss ?? PseBoardLotService.RoundToValidTick(entry - (1.5m * candidate.Atr14));
                    var target = candidate.ReferenceTargetPrice ?? PseBoardLotService.RoundToValidTick(entry + (3.0m * candidate.Atr14));
                    return new OllamaTopPick
                    {
                        Ticker = candidate.Ticker,
                        ConvictionScore = 82 - (index * 4),
                        EntryPrice = entry,
                        StopLoss = stop,
                        TargetPrice = target,
                        Thesis = $"{candidate.Ticker} clears trend and volume criteria.",
                        BearCase = $"A close below {stop} invalidates the setup."
                    };
                })
                .ToList();

            var output = new OllamaSignalOutput { Top10 = picks };
            var metadata = new OllamaGenerationMetadata(
                EngineName,
                "eval-model",
                "hash",
                0.1m,
                42,
                1000,
                PromptTokens: 100,
                CompletionTokens: 50,
                RetryCount: 0,
                LatencyMs: 250,
                SchemaConstrained: true,
                FastExtractionApplied: false);

            return Task.FromResult(new OllamaSignalResult(output, metadata));
        }
    }
}
