using Microsoft.Extensions.Logging.Abstractions;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;
using PseSignalDesk.Application.AI;
using PseSignalDesk.Application.Knowledge;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Portfolio;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Tests.Application.Signals;

public sealed class SignalPipelineServiceTests
{
    private static readonly DateOnly DayOne = new(2026, 11, 23);
    private static readonly DateOnly DayTwo = new(2026, 11, 24);

    [Fact]
    public async Task RunAsync_recomputes_drift_and_classifies_drops_deterministically()
    {
        var repository = new FakeSignalRepository();
        repository.AddRun(BuildPreviousRun());
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90),
            BuildMetric(DayTwo, "DDD", close: 11m, score: 80),
            BuildMetric(DayTwo, "BBB", close: 46m, score: 70),
            BuildMetric(DayTwo, "CCC", close: 27m, score: 60)
        };

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 =
            {
                BuildPick("AAA", entry: 100m, stop: 95m, target: 115m),
                BuildPick("DDD", entry: 10m, stop: 9m, target: 13m)
            },
            DroppedFromYesterday =
            {
                new OllamaDrop
                {
                    Ticker = "BBB",
                    PreviousRank = 2,
                    DropCategory = "DISPLACED",
                    Reason = "The model called this displaced."
                }
            }
        });

        var pipeline = CreatePipeline(repository, engine);

        var dto = await pipeline.RunAsync(DayTwo, SignalHorizon.WEEK);

        Assert.Equal(2, dto.Items.Count);

        var held = dto.Items.Single(item => item.Ticker == "AAA");
        Assert.Equal("HELD", held.DriftStatus);
        Assert.Equal(1, held.PreviousRank);

        var upgraded = dto.Items.Single(item => item.Ticker == "DDD");
        Assert.Equal("UPGRADED", upgraded.DriftStatus);
        Assert.Equal(4, upgraded.PreviousRank);

        Assert.DoesNotContain(dto.Items, item => item.Ticker is "BBB" or "CCC");

        var invalidated = dto.Drops.Single(drop => drop.Ticker == "BBB");
        Assert.Equal("INVALIDATED", invalidated.DropCategory);
        Assert.Contains("prior stop", invalidated.Reason, StringComparison.Ordinal);

        var targetHit = dto.Drops.Single(drop => drop.Ticker == "CCC");
        Assert.Equal("TARGET_HIT", targetHit.DropCategory);
        Assert.Contains("prior target", targetHit.Reason, StringComparison.Ordinal);

        Assert.Equal(1, repository.SaveRunCalls);
        Assert.NotNull(repository.SavedRun);
        Assert.Equal("FakeEngine", engine.EngineName);

        // The quant table the model was shown is persisted with every pick, so the scorecard can
        // later ask whether the model's order beat the screen's own.
        var savedAaa = repository.SavedRun!.Items.Single(item => item.Ticker == "AAA");
        Assert.Equal(90, savedAaa.QuantPreScore);
        Assert.Equal(1, savedAaa.QuantRank);

        var savedDdd = repository.SavedRun.Items.Single(item => item.Ticker == "DDD");
        Assert.Equal(80, savedDdd.QuantPreScore);
        Assert.Equal(2, savedDdd.QuantRank);

        // Provenance travels with the stored run: which model, which prompt, what it cost.
        Assert.Equal("FakeEngine", repository.SavedRun.EngineName);
        Assert.Equal("fake-model", repository.SavedRun.ModelName);
        Assert.Equal("fake-prompt-hash", repository.SavedRun.PromptHash);
        Assert.Equal(4_200, repository.SavedRun.ModelLatencyMs);
        Assert.True(repository.SavedRun.SchemaConstrained);

        // ...and the same provenance is on the API view of the run.
        Assert.NotNull(dto.ModelProvenance);
        Assert.Equal("fake-model", dto.ModelProvenance!.Model);
    }

    [Fact]
    public async Task RunAsync_fails_instead_of_topping_up_when_the_model_returns_only_unknown_tickers()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = Enumerable.Range(0, 12)
            .Select(index => BuildMetric(DayTwo, $"T{index:00}", close: 10m + index, score: 100 - index))
            .ToList();

        // ZZZ is not in the liquid candidate set, so the pick is discarded. With no
        // quant-only top-up left, the run must fail rather than invent a buy list.
        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 = { BuildPick("ZZZ", entry: 10m, stop: 9m, target: 12m) }
        });

        var pipeline = CreatePipeline(repository, engine);

        await Assert.ThrowsAsync<SignalGenerationException>(
            () => pipeline.RunAsync(DayTwo, SignalHorizon.WEEK));

        Assert.Equal(0, repository.SaveRunCalls);
    }

    [Fact]
    public async Task RunAsync_discards_model_picks_that_come_back_without_a_thesis()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90),
            BuildMetric(DayTwo, "BBB", close: 46m, score: 70)
        };

        var thesisless = BuildPick("AAA", entry: 100m, stop: 95m, target: 110m);
        thesisless.Thesis = "   ";

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 =
            {
                thesisless,
                BuildPick("BBB", entry: 45m, stop: 43m, target: 52m)
            }
        });

        var pipeline = CreatePipeline(repository, engine);

        var dto = await pipeline.RunAsync(DayTwo, SignalHorizon.WEEK);

        var item = Assert.Single(dto.Items);
        Assert.Equal("BBB", item.Ticker);
        Assert.Equal(1, item.Rank);
    }

    [Fact]
    public async Task RunAsync_throws_when_the_provider_has_no_market_data()
    {
        var repository = new FakeSignalRepository();
        var provider = new FakeMarketDataProvider(MarketDataBatch.Empty(DayTwo));
        var pipeline = CreatePipeline(repository, new FakeSignalEngine(new OllamaSignalOutput()), provider);

        await Assert.ThrowsAsync<MarketDataUnavailableException>(
            () => pipeline.RunAsync(DayTwo, SignalHorizon.WEEK));

        Assert.Equal(0, repository.SaveRunCalls);
    }

    [Fact]
    public async Task RunAsync_persists_freshly_computed_metrics_when_no_snapshot_exists()
    {
        var repository = new FakeSignalRepository();
        var provider = new FakeMarketDataProvider(BuildBatch(DayTwo, "ICT", "BDO", "SM"));
        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 =
            {
                BuildPick("ICT", entry: 100m, stop: 95m, target: 110m),
                BuildPick("BDO", entry: 100m, stop: 95m, target: 110m),
                BuildPick("SM", entry: 100m, stop: 95m, target: 110m)
            }
        });
        var pipeline = CreatePipeline(repository, engine, provider);

        var dto = await pipeline.RunAsync(DayTwo, SignalHorizon.WEEK);

        Assert.Equal(3, dto.Items.Count);
        Assert.Equal(1, repository.SaveMarketDataCalls);
        Assert.Equal(1, repository.SaveRunCalls);
        Assert.True(provider.WasCalled);
        Assert.NotNull(engine.LastRequest);
        Assert.Equal(3, engine.LastRequest!.Candidates.Count);
    }

    [Fact]
    public async Task RunAsync_disqualifies_a_name_whose_rights_offering_only_the_company_page_names()
    {
        // The market-wide Edge table has no company column, so a filing whose subject does not
        // name its issuer reaches the trap screen attributable to nobody. The per-company re-read
        // is what attaches it — and the name must be gone before the model ever sees the list.
        var repository = new FakeSignalRepository();
        var provider = new FakeMarketDataProvider(
            BuildBatch(DayTwo, "ICT", "BDO", "SM"),
            new Dictionary<string, IReadOnlyList<StockDisclosure>>(StringComparer.OrdinalIgnoreCase)
            {
                ["ICT"] = new[] { new StockDisclosure(DayTwo, "Stock Rights Offering", "Disclosure") }
            });
        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 =
            {
                BuildPick("BDO", entry: 100m, stop: 95m, target: 110m),
                BuildPick("SM", entry: 100m, stop: 95m, target: 110m)
            }
        });
        var pipeline = CreatePipeline(repository, engine, provider);

        var dto = await pipeline.RunAsync(DayTwo, SignalHorizon.WEEK);

        // The trap was found before the screen ran: the fan-out covered a name it was about to drop.
        Assert.NotNull(provider.RequestedTickers);
        Assert.Contains("ICT", provider.RequestedTickers!);

        Assert.NotNull(engine.LastRequest);
        Assert.DoesNotContain(engine.LastRequest!.Candidates, candidate => candidate.Ticker == "ICT");
        Assert.Contains(engine.LastRequest.Candidates, candidate => candidate.Ticker == "BDO");
        Assert.Equal(2, dto.Items.Count);
    }

    [Fact]
    public async Task RunAsync_clamps_a_day_plan_inside_the_static_band_and_keeps_only_retrieved_citations()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 100m, score: 90)
        };

        // A 90% target on a ₱100 close breaches the +50% static ceiling, and only one of
        // the two cited references was actually retrieved, so the other must be dropped.
        var pick = BuildPick("AAA", entry: 101m, stop: 97m, target: 190m);
        pick.CitedRules = new List<string>
        {
            "pse_rules#static-price-band",
            "pse_rules#an-invented-section"
        };

        var engine = new FakeSignalEngine(new OllamaSignalOutput { Top10 = { pick } });
        var knowledge = new FakeKnowledgeService(
            new KnowledgeSnippet(
                "pse_rules",
                "Static price band",
                "pse_rules#static-price-band",
                "The exchange enforces a +50% ceiling and a -30% floor.",
                new[] { "DAY", "WEEK" },
                new[] { "RULES" },
                0.51d));

        var dto = await CreatePipeline(repository, engine, knowledge: knowledge)
            .RunAsync(DayTwo, SignalHorizon.DAY);

        var item = Assert.Single(dto.Items);

        Assert.Equal(1, knowledge.RetrieveCalls);
        Assert.Equal(SignalHorizon.DAY, knowledge.LastQuery!.Horizon);
        Assert.True(item.TargetPrice <= 150m, $"target {item.TargetPrice} escaped the static ceiling.");
        Assert.True(item.EntryPrice > item.StopLoss);
        Assert.Equal(new[] { "pse_rules#static-price-band" }, item.Citations);
        // ₱100,000 at ₱101 buys 990 shares, which is 99 board lots of 10.
        Assert.Equal(10, item.BoardLotSize);
        Assert.Equal(990, item.BoardLotShares);
        Assert.NotNull(engine.LastRequest);
        Assert.Single(engine.LastRequest!.ReferencePlaybooks!);
    }

    [Fact]
    public async Task RunAsync_survives_a_knowledge_base_without_playbooks()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 100m, score: 90)
        };

        var pick = BuildPick("AAA", entry: 100m, stop: 95m, target: 112m);
        pick.CitedRules = new List<string> { "pse_rules#invented" };

        var engine = new FakeSignalEngine(new OllamaSignalOutput { Top10 = { pick } });
        var pipeline = CreatePipeline(repository, engine, knowledge: new FakeKnowledgeService());

        var dto = await pipeline.RunAsync(DayTwo, SignalHorizon.WEEK);

        var item = Assert.Single(dto.Items);
        Assert.Empty(item.Citations);
        Assert.Empty(engine.LastRequest!.ReferencePlaybooks!);
    }

    [Fact]
    public async Task RunAsync_assigns_server_owned_odds_a_verdict_and_a_bear_case()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90)
        };

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 = { BuildPick("AAA", entry: 100m, stop: 95m, target: 115m) }
        });

        var dto = await CreatePipeline(repository, engine).RunAsync(DayTwo, SignalHorizon.WEEK);

        var item = Assert.Single(dto.Items);

        // The plan is graded on slippage-inclusive friction: the 0.690% round trip plus a
        // round trip's worth of tick spread (PHP 0.10 at PHP 100 = 0.20%), so the net R:R is
        // lower than the 2.51 a fee-only model would print. That gap is the point.
        Assert.Equal(
            0.00890m,
            PseBoardLotService.ComputeEffectiveRoundTripFeeRate(
                entryPrice: 100m,
                orderNotionalPhp: SignalPipelineService.DefaultPositionBudgetPhp,
                avgTurnover20dPhp: 25_000_000m,
                atrPct: null));

        // A 2.39:1 net reward-to-risk at ~46% win probability clears the WEEK gate. The 2.5M
        // net foreign flow on 25M of 20-day turnover is a 10% ratio, so the DQR pillar adds two
        // points of probability to the ~44% technical read.
        Assert.Equal(2.39m, item.NetRiskRewardRatio);
        Assert.Equal(0.2947m, item.BreakEvenWinRate);
        Assert.InRange(item.WinProbability, 0.39m, 0.41m);
        Assert.True(item.ExpectedValueR > 0.2m);
        Assert.True(item.QuarterKellyFraction > 0m);
        Assert.Equal("TRADE", item.EdgeVerdict);

        // The model supplied no pre-mortem, so the deterministic fallback must appear.
        Assert.StartsWith("A close below PHP 95 invalidates the trend setup", item.BearCase, StringComparison.Ordinal);
        Assert.Contains("win probability of 40% is only a shrunk estimate", item.BearCase, StringComparison.Ordinal);

        Assert.Equal(1, dto.TradeCount);
        Assert.Equal(0, dto.SmallSizeCount);
        Assert.Equal(0, dto.WatchOnlyCount);
        Assert.InRange(dto.RecommendedCashPct, 0m, 100m);
        Assert.NotNull(dto.Breadth);
        Assert.Equal(1, dto.Breadth!.EvaluatedStockCount);

        Assert.NotNull(engine.LastRequest);
        Assert.NotNull(engine.LastRequest!.Breadth);
    }

    [Fact]
    public async Task RunAsync_keeps_the_model_pre_mortem_when_it_is_short_and_actionable()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90)
        };

        var pick = BuildPick("AAA", entry: 100m, stop: 95m, target: 115m);
        pick.BearCase = "A close below 95 on heavy volume invalidates the breakout.";

        var engine = new FakeSignalEngine(new OllamaSignalOutput { Top10 = { pick } });

        var dto = await CreatePipeline(repository, engine).RunAsync(DayTwo, SignalHorizon.WEEK);

        Assert.Equal(
            "A close below 95 on heavy volume invalidates the breakout.",
            Assert.Single(dto.Items).BearCase);
    }

    [Fact]
    public async Task RunAsync_grades_open_picks_from_every_book_not_only_the_one_it_prices()
    {
        var repository = new FakeSignalRepository();

        // A DAY book from four sessions ago. The DAY window is three bars and its entry-wait window
        // is one, so by 2026-11-26 the tape had already decided this pick — but from 2026-11-27 on
        // the desk only runs its WEEK book. Before this fix no pass ever asked, and the row sat OPEN
        // while the accuracy report counted it as unmeasured.
        var dayPick = BuildPriorItem("AAA", 1, entry: 104m, stop: 100m, target: 115m);
        dayPick.OutcomeStatus = SignalOutcomeStatus.OPEN;
        dayPick.WinProbability = 0.40m;
        dayPick.EdgeVerdict = EdgeVerdict.SMALL_SIZE;

        repository.AddRun(new SignalRun
        {
            Id = 7,
            RunDate = DayOne,
            Horizon = SignalHorizon.DAY,
            CreatedAtUtc = DayOne.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            RawModelResponseJson = "{}",
            Items = new List<SignalItem> { dayPick }
        });

        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90)
        };
        repository.Metrics[DayTwo.AddDays(1)] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo.AddDays(1), "AAA", close: 106m, score: 90)
        };
        repository.Metrics[DayTwo.AddDays(2)] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo.AddDays(2), "AAA", close: 108m, score: 90)
        };

        var session = DayTwo.AddDays(3);
        repository.Snapshots[session] = BuildSnapshot(session);
        repository.Metrics[session] = new List<StockDailyMetric>
        {
            BuildMetric(session, "AAA", close: 104m, score: 90),
            BuildMetric(session, "BBB", close: 46m, score: 70)
        };

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 =
            {
                BuildPick("AAA", entry: 100m, stop: 95m, target: 115m),
                BuildPick("BBB", entry: 45m, stop: 43m, target: 52m)
            }
        });

        await CreatePipeline(repository, engine).RunAsync(session, SignalHorizon.WEEK);

        // One grading pass, and it reached the DAY book the WEEK run did not price.
        Assert.Equal(1, repository.ResolvedOutcomeCalls);
        var graded = Assert.Single(repository.ResolvedItems);
        Assert.Equal("AAA", graded.Ticker);
        Assert.Equal(SignalOutcomeStatus.EXPIRED_WIN, graded.OutcomeStatus);
        Assert.True(graded.RealizedNetR is > 0m);
    }

    private static SignalPipelineService CreatePipeline(
        ISignalRepository repository,
        IOllamaSignalEngine engine,
        IMarketDataProvider? provider = null,
        IKnowledgeRetrievalService? knowledge = null,
        PortfolioService? portfolio = null) =>
        new(
            provider ?? new FakeMarketDataProvider(MarketDataBatch.Empty(DayTwo)),
            new QuantitativeFilterService(),
            engine,
            repository,
            NullLogger<SignalPipelineService>.Instance,
            knowledge,
            portfolioService: portfolio);

    [Fact]
    public async Task RunAsync_publishes_the_sector_rotation_to_the_prompt_and_the_candidates()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90),
            BuildMetric(DayTwo, "BBB", close: 44m, score: 70)
        };

        var bank = BuildMetric(DayTwo, "CCC", close: 150m, score: 60);
        bank.Sector = "Banks";
        bank.Sma50 = 140m;
        bank.WeinsteinStage = "STAGE_2";
        bank.RelativeStrength63d = 5m;
        repository.Metrics[DayTwo].Add(bank);

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 = { BuildPick("AAA", entry: 100m, stop: 95m, target: 115m) }
        });

        // Sector rotation is a pure function of the session's metrics, so the run publishes it
        // without a network call and the prompt can rank clusters.
        var dto = await CreatePipeline(repository, engine).RunAsync(DayTwo, SignalHorizon.WEEK);

        var rotation = Assert.IsAssignableFrom<IReadOnlyList<SectorRotationDto>>(engine.LastRequest!.SectorRotation);
        Assert.Equal(2, rotation.Count);

        var banks = rotation[0];
        Assert.Equal("Banks", banks.Sector);
        Assert.Equal(SectorQuadrant.Leading, banks.Quadrant);

        var aaa = engine.LastRequest.Candidates.Single(candidate => candidate.Ticker == "AAA");
        // Industrials: full breadth but no Stage 2 names, so 30 / 0.55 = 54.5 → IMPROVING.
        Assert.Equal(SectorQuadrant.Improving, aaa.SectorQuadrant);

        // The rotation is persisted with the snapshot it was computed from.
        Assert.NotNull(repository.Snapshots[DayTwo].SectorRotationJson);
        Assert.All(dto.Items, item => Assert.Null(item.OrderTicket));
    }

    [Fact]
    public async Task RunAsync_attaches_order_tickets_when_the_desk_book_is_available()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90)
        };

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 = { BuildPick("AAA", entry: 100m, stop: 95m, target: 115m) }
        });

        var portfolio = new PortfolioService(new StubPortfolioRepository(), repository);
        var dto = await CreatePipeline(repository, engine, portfolio: portfolio).RunAsync(DayTwo, SignalHorizon.WEEK);

        // "Run now" answers with the same ticket the blotter would size, so the button never
        // has to do the arithmetic in the browser.
        var ticket = Assert.IsType<OrderTicketDto>(Assert.Single(dto.Items).OrderTicket);
        Assert.True(ticket.Shares > 0);
        Assert.Equal(0, ticket.Shares % ticket.BoardLotSize);
        Assert.Equal(RiskGovernorState.Normal, ticket.RiskGovernor);
    }

    [Fact]
    public async Task RunAsync_survives_a_broken_book_without_losing_the_run()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90)
        };

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 = { BuildPick("AAA", entry: 100m, stop: 95m, target: 115m) }
        });

        var portfolio = new PortfolioService(new BrokenPortfolioRepository(), repository);
        var dto = await CreatePipeline(repository, engine, portfolio: portfolio).RunAsync(DayTwo, SignalHorizon.WEEK);

        // The picks and their server-owned odds still stand; only the ticket is absent.
        var item = Assert.Single(dto.Items);
        Assert.Null(item.OrderTicket);
        Assert.NotEmpty(item.WinProbability.ToString());
    }

    [Fact]
    public async Task RunAsync_restores_barrier_stats_from_cached_snapshot_when_market_fetch_is_skipped()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);

        var withBarrier = BuildMetric(DayTwo, "AAA", close: 100m, score: 85);
        withBarrier.BarrierStatsJson = MarketDataMapper.SerializeBarrierStats(
            new Dictionary<SignalHorizon, BarrierStatistics>
            {
                [SignalHorizon.WEEK] = new(
                    Trials: 24,
                    Wins: 15,
                    TargetHits: 12,
                    StopOuts: 9,
                    Expiries: 3,
                    WinRate: 0.56m,
                    AverageWinR: 2.8m,
                    AverageLossR: 0.45m)
            });

        var withoutBarrier = BuildMetric(DayTwo, "BBB", close: 100m, score: 85);
        repository.Metrics[DayTwo] = new List<StockDailyMetric> { withBarrier, withoutBarrier };

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 =
            {
                BuildPick("AAA", entry: 100m, stop: 95m, target: 115m),
                BuildPick("BBB", entry: 100m, stop: 95m, target: 115m)
            }
        });

        var dto = await CreatePipeline(repository, engine).RunAsync(DayTwo, SignalHorizon.WEEK);

        Assert.Equal(0, repository.SaveMarketDataCalls);
        var itemWithBarrier = dto.Items.Single(item => item.Ticker == "AAA");
        var itemWithoutBarrier = dto.Items.Single(item => item.Ticker == "BBB");
        Assert.Equal(itemWithBarrier.WinProbability, itemWithoutBarrier.WinProbability);
        Assert.True(
            itemWithBarrier.ExpectedValueR > itemWithoutBarrier.ExpectedValueR,
            $"Expected cached BarrierStatsJson to lift ExpectedValueR ({itemWithBarrier.ExpectedValueR} vs {itemWithoutBarrier.ExpectedValueR})");
        Assert.True(
            itemWithBarrier.QuarterKellyFraction > itemWithoutBarrier.QuarterKellyFraction,
            $"Expected cached BarrierStatsJson to lift QuarterKellyFraction ({itemWithBarrier.QuarterKellyFraction} vs {itemWithoutBarrier.QuarterKellyFraction})");
    }

    [Fact]
    public async Task RunAsync_orders_picks_by_edge_verdict_tier_while_preserving_llm_order_within_each_tier()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        var aaa = BuildMetric(DayTwo, "AAA", close: 100m, score: 90);
        aaa.EmpiricalWinRate = 0.25m;
        var bbb = BuildMetric(DayTwo, "BBB", close: 100m, score: 85);
        bbb.EmpiricalWinRate = 0.52m;
        var ccc = BuildMetric(DayTwo, "CCC", close: 100m, score: 80);
        ccc.EmpiricalWinRate = 0.52m;
        repository.Metrics[DayTwo] = new List<StockDailyMetric> { aaa, bbb, ccc };

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 =
            {
                BuildPick("AAA", entry: 100m, stop: 95m, target: 110m),
                BuildPick("BBB", entry: 100m, stop: 95m, target: 118m),
                BuildPick("CCC", entry: 100m, stop: 95m, target: 116m)
            }
        });

        var dto = await CreatePipeline(repository, engine).RunAsync(DayTwo, SignalHorizon.WEEK);

        Assert.Equal(new[] { "BBB", "CCC", "AAA" }, dto.Items.Select(item => item.Ticker).ToArray());
        Assert.Equal(new[] { 1, 2, 3 }, dto.Items.Select(item => item.Rank).ToArray());
        Assert.Equal("TRADE", dto.Items[0].EdgeVerdict);
        Assert.Equal("TRADE", dto.Items[1].EdgeVerdict);
        Assert.NotEqual("TRADE", dto.Items[2].EdgeVerdict);
    }

    [Fact]
    public async Task RunAsync_returns_the_stored_book_without_spending_a_second_model_call()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90),
            BuildMetric(DayTwo, "BBB", close: 46m, score: 70)
        };
        repository.AddRun(BuildStoredRun(DayTwo, SignalHorizon.WEEK, id: 7));

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 = { BuildPick("AAA", entry: 100m, stop: 95m, target: 115m) }
        });

        var dto = await CreatePipeline(repository, engine).RunAsync(DayTwo, SignalHorizon.WEEK);

        // The book is finished work: pressing Run again must not buy the same ranking twice.
        Assert.Equal(7, dto.Id);
        Assert.True(dto.Reused);
        Assert.Equal(new[] { "AAA" }, dto.Items.Select(item => item.Ticker).ToArray());
        Assert.Equal(0, engine.Calls);
        Assert.Equal(0, repository.SaveRunCalls);
    }

    [Fact]
    public async Task RunAsync_force_regenerates_a_stored_book()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90),
            BuildMetric(DayTwo, "BBB", close: 46m, score: 70)
        };
        repository.AddRun(BuildStoredRun(DayTwo, SignalHorizon.WEEK, id: 7));

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 = { BuildPick("AAA", entry: 100m, stop: 95m, target: 115m) }
        });

        var dto = await CreatePipeline(repository, engine).RunAsync(DayTwo, SignalHorizon.WEEK, force: true);

        Assert.False(dto.Reused);
        Assert.Equal(1, engine.Calls);
        Assert.Equal(1, repository.SaveRunCalls);
        Assert.NotNull(engine.LastRequest);
    }

    [Fact]
    public async Task RunAllAsync_prices_every_horizon_once_and_reuses_them_on_a_second_press()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90),
            BuildMetric(DayTwo, "BBB", close: 46m, score: 70)
        };

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 = { BuildPick("AAA", entry: 100m, stop: 95m, target: 115m) }
        });

        var pipeline = CreatePipeline(repository, engine);

        var first = await pipeline.RunAllAsync(DayTwo);

        Assert.Equal(
            new[] { "DAY", "WEEK", "MONTH", "YEAR" },
            first.Select(run => run.Horizon).ToArray());
        Assert.All(first, run => Assert.False(run.Reused));
        Assert.Equal(4, engine.Calls);
        Assert.Equal(4, repository.SaveRunCalls);

        // A second press — the double-click, the retry after a partial failure — costs nothing.
        var second = await pipeline.RunAllAsync(DayTwo);

        Assert.All(second, run => Assert.True(run.Reused));
        Assert.Equal(4, engine.Calls);
        Assert.Equal(4, repository.SaveRunCalls);
    }

    [Fact]
    public async Task RunAllAsync_force_prices_the_session_again()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90)
        };

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 = { BuildPick("AAA", entry: 100m, stop: 95m, target: 115m) }
        });

        var pipeline = CreatePipeline(repository, engine);
        await pipeline.RunAllAsync(DayTwo);

        await pipeline.RunAllAsync(DayTwo, force: true);

        Assert.Equal(8, engine.Calls);
        Assert.Equal(8, repository.SaveRunCalls);
    }

    [Fact]
    public async Task RunAllAsync_prices_the_whole_session_with_one_batched_call()
    {
        var repository = NewRepositoryWithOneCandidate();

        var engine = new FakeSessionEngine();
        var runs = await CreatePipeline(repository, engine).RunAllAsync(DayTwo);

        // Four books, one model call: the tape and the dials were bought once.
        Assert.Equal(4, runs.Count);
        Assert.Equal(1, engine.SessionCalls);
        Assert.Equal(0, engine.Calls);
        Assert.Equal(4, repository.SaveRunCalls);

        // Each book still travelled with its own horizon and candidate table.
        Assert.Equal(
            new[] { "DAY", "WEEK", "MONTH", "YEAR" },
            engine.LastSession!.Books.Select(book => book.Horizon.ToString()).ToArray());
        Assert.All(engine.LastSession.Books, book => Assert.Single(book.Candidates));

        // ...and every run records the one call that produced it, so four identical token counts are
        // read as one bill.
        Assert.All(runs, run => Assert.Equal("batch-1", run.ModelProvenance!.PromptBatchId));
        Assert.All(runs, run => Assert.Equal(4, run.ModelProvenance!.PromptBatchSize));
    }

    [Fact]
    public async Task RunAllAsync_falls_back_to_one_call_per_book_when_the_session_call_fails()
    {
        var repository = NewRepositoryWithOneCandidate();
        var engine = new FakeSessionEngine(failSession: true);

        var runs = await CreatePipeline(repository, engine).RunAllAsync(DayTwo);

        // Batching can only save tokens: a failed session is priced book by book instead.
        Assert.Equal(4, runs.Count);
        Assert.Equal(1, engine.SessionCalls);
        Assert.Equal(4, engine.Calls);
        Assert.Equal(4, repository.SaveRunCalls);
    }

    [Fact]
    public async Task RunAllAsync_re_asks_only_the_book_the_session_left_out()
    {
        var repository = NewRepositoryWithOneCandidate();
        var engine = new FakeSessionEngine(missing: new[] { SignalHorizon.WEEK });

        var runs = await CreatePipeline(repository, engine).RunAllAsync(DayTwo);

        Assert.Equal(4, runs.Count);
        Assert.Equal(1, engine.SessionCalls);
        Assert.Equal(1, engine.Calls);
        Assert.Equal(4, repository.SaveRunCalls);
    }

    [Fact]
    public async Task RunAllAsync_prices_a_lone_missing_book_without_a_session_call()
    {
        var repository = NewRepositoryWithOneCandidate();
        repository.AddRun(BuildStoredRun(DayTwo, SignalHorizon.DAY, id: 11));
        repository.AddRun(BuildStoredRun(DayTwo, SignalHorizon.WEEK, id: 12));
        repository.AddRun(BuildStoredRun(DayTwo, SignalHorizon.MONTH, id: 13));

        var engine = new FakeSessionEngine();
        var runs = await CreatePipeline(repository, engine).RunAllAsync(DayTwo);

        // Three books are finished work; only the missing one is paid for, and one book is not a batch.
        Assert.Equal(4, runs.Count);
        Assert.Equal(3, runs.Count(run => run.Reused));
        Assert.Equal(0, engine.SessionCalls);
        Assert.Equal(1, engine.Calls);
        Assert.Null(runs.Single(run => !run.Reused).ModelProvenance!.PromptBatchId);
    }

    [Fact]
    public async Task RunAsync_widens_a_stop_that_sits_inside_the_horizons_atr_distance()
    {
        // AAA closes at 104.00 with ATR14 0.50, so the WEEK book's 1.5-ATR floor is 0.75 of risk.
        // A one-tick stop under the entry is a tenth of that: the kind of plan a single noisy session
        // takes out, and the kind the probability engine never priced.
        var repository = NewRepositoryWithOneCandidate();
        var pick = BuildPick("AAA", entry: 104m, stop: 103.95m, target: 118m);
        var engine = new FakeSignalEngine(new OllamaSignalOutput { Top10 = { pick } });

        var dto = await CreatePipeline(repository, engine).RunAsync(DayTwo, SignalHorizon.WEEK);

        var item = Assert.Single(dto.Items);

        // 104.00 - 1.5 x 0.50 = 103.25, which the 0.10 tick grid of the 100.00-199.90 bracket rounds
        // to 103.30 — still under the entry, and now outside one ATR of noise.
        Assert.Equal(103.30m, item.StopLoss);
        Assert.Equal(118m, item.TargetPrice);
        Assert.True(item.EntryPrice > item.StopLoss);
    }

    [Fact]
    public async Task RunAsync_keeps_a_structure_stop_that_is_further_away_than_the_atr_floor()
    {
        var repository = NewRepositoryWithOneCandidate();
        var pick = BuildPick("AAA", entry: 104m, stop: 98m, target: 118m);
        var engine = new FakeSignalEngine(new OllamaSignalOutput { Top10 = { pick } });

        var dto = await CreatePipeline(repository, engine).RunAsync(DayTwo, SignalHorizon.WEEK);

        // The floor is a minimum, not a target: 98.00 is already 12 ATRs away and is left alone.
        Assert.Equal(98m, Assert.Single(dto.Items).StopLoss);
    }

    private static FakeSignalRepository NewRepositoryWithOneCandidate()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90)
        };

        return repository;
    }

    [Fact]
    public async Task RunAsync_reuses_the_resolved_session_when_the_feed_re_dates_the_request()
    {
        // Saturday's request is served by Friday's close. The tape is re-read once, but the book
        // that already exists for that resolved session must not be paid for a second time.
        var repository = new FakeSignalRepository();
        repository.AddRun(BuildStoredRun(DayTwo, SignalHorizon.WEEK, id: 9));

        var provider = new FakeMarketDataProvider(BuildBatch(DayTwo, "AAA", "BBB"));
        var engine = new FakeSignalEngine(new OllamaSignalOutput());

        var dto = await CreatePipeline(repository, engine, provider)
            .RunAsync(DayTwo.AddDays(3), SignalHorizon.WEEK);

        Assert.True(provider.WasCalled);
        Assert.Equal(1, repository.SaveMarketDataCalls);
        Assert.Equal(9, dto.Id);
        Assert.True(dto.Reused);
        Assert.Equal(0, engine.Calls);
        Assert.Equal(0, repository.SaveRunCalls);
    }

    private static SignalRun BuildStoredRun(DateOnly runDate, SignalHorizon horizon, int id) =>
        new()
        {
            Id = id,
            RunDate = runDate,
            Horizon = horizon,
            CreatedAtUtc = runDate.ToDateTime(new TimeOnly(15, 35), DateTimeKind.Utc),
            RawModelResponseJson = "{}",
            Items = new List<SignalItem>
            {
                BuildPriorItem("AAA", 1, entry: 100m, stop: 95m, target: 115m)
            }
        };

    private static SignalRun BuildPreviousRun() =>
        new()
        {
            Id = 1,
            RunDate = DayOne,
            Horizon = SignalHorizon.WEEK,
            CreatedAtUtc = DayOne.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            RawModelResponseJson = "{}",
            Items = new List<SignalItem>
            {
                BuildPriorItem("AAA", 1, entry: 100m, stop: 95m, target: 110m),
                BuildPriorItem("BBB", 2, entry: 50m, stop: 47m, target: 60m),
                BuildPriorItem("CCC", 3, entry: 20m, stop: 18m, target: 26m),
                BuildPriorItem("DDD", 4, entry: 10m, stop: 9m, target: 13m)
            }
        };

    private static SignalItem BuildPriorItem(string ticker, int rank, decimal entry, decimal stop, decimal target) =>
        new()
        {
            Ticker = ticker,
            Rank = rank,
            DriftStatus = DriftStatus.NEW,
            ConvictionScore = 80,
            EntryPrice = entry,
            StopLoss = stop,
            TargetPrice = target,
            RiskRewardRatio = PseBoardLotService.ComputeRiskReward(entry, stop, target),
            Thesis = $"{ticker} prior thesis.",
            DeviationReason = string.Empty
        };

    [Fact]
    public async Task RunAsync_persists_one_funnel_row_for_every_screened_name()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);

        var illiquid = BuildMetric(DayTwo, "ILLQ", close: 12m, score: 60);
        illiquid.AvgTurnover20dPhp = 1_000_000m;
        illiquid.MedianTurnover20dPhp = 900_000m;
        illiquid.ActiveTradingDays20d = 20;

        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90),
            BuildMetric(DayTwo, "BBB", close: 46m, score: 70),
            illiquid
        };

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 = { BuildPick("AAA", entry: 100m, stop: 95m, target: 115m) }
        });

        await CreatePipeline(repository, engine).RunAsync(DayTwo, SignalHorizon.WEEK);

        var run = Assert.IsType<SignalRun>(repository.SavedRun);
        Assert.Equal(3, run.Funnel.Count);
        Assert.Equal(
            new[] { "AAA", "BBB", "ILLQ" },
            run.Funnel.Select(entry => entry.Ticker).OrderBy(ticker => ticker, StringComparer.Ordinal));

        var refused = run.Funnel.Single(entry => entry.Ticker == "ILLQ");
        Assert.Equal(ScreenDisposition.EXCLUDED_LIQUIDITY, refused.Disposition);
        Assert.Null(refused.QuantRank);
        Assert.Equal(SignalOutcomeStatus.OPEN, refused.OutcomeStatus);

        // The refused name still carries the plan the desk would have issued, so the floor is measured
        // in R against the same ladder as the picks — not merely counted.
        Assert.NotNull(refused.ReferenceEntryPrice);
        Assert.NotNull(refused.ReferenceStopLoss);
        Assert.NotNull(refused.ReferenceTargetPrice);
        Assert.NotNull(refused.ReferenceNetRiskReward);
    }

    [Fact]
    public async Task RunAsync_refuses_a_name_whose_hard_trap_fell_outside_the_weeks_news_window()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);

        // Filed 30 days before the run: invisible to the WEEK book's 21-day news window, but a tender
        // offer is still pinning the price. The screen's own trap memory keeps it disqualifying.
        var tendered = BuildMetric(DayTwo, "TEL", close: 100m, score: 99);
        tendered.RecentDisclosuresJson = MarketDataMapper.SerializeDisclosures(new[]
        {
            new StockDisclosure(
                DayTwo.AddDays(-30),
                "Tender offer to acquire 100% of the outstanding common shares",
                "TenderOffer")
        });

        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            tendered,
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90)
        };

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 = { BuildPick("AAA", entry: 100m, stop: 95m, target: 115m) }
        });

        var dto = await CreatePipeline(repository, engine).RunAsync(DayTwo, SignalHorizon.WEEK);

        Assert.DoesNotContain(dto.Items, item => item.Ticker == "TEL");

        var run = Assert.IsType<SignalRun>(repository.SavedRun);
        var refused = run.Funnel.Single(entry => entry.Ticker == "TEL");
        Assert.Equal(ScreenDisposition.EXCLUDED_HARD_TRAP, refused.Disposition);
        Assert.Null(refused.QuantRank);
        Assert.Contains("TENDER_OFFER_PIN", refused.TrapFlagsCsv!, StringComparison.Ordinal);
        Assert.Contains("TENDER_OFFER_PIN", refused.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_waits_out_the_entry_window_after_a_stop_out_in_the_same_book()
    {
        var repository = new FakeSignalRepository();

        // AAA was bought on Monday and stopped out the same session. Tuesday is inside the WEEK book's
        // three-session entry window, so the name is not a candidate again yet.
        var prior = BuildPreviousRun();
        var stopped = prior.Items.Single(item => item.Ticker == "AAA");
        stopped.OutcomeStatus = SignalOutcomeStatus.LOSS_STOP;
        stopped.OutcomeDate = DayOne;
        stopped.OutcomeExitPrice = 95m;
        stopped.RealizedNetR = -1m;
        stopped.BarsHeld = 1;
        prior.Items.RemoveAll(item => item.Ticker != "AAA");
        repository.AddRun(prior);

        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90),
            BuildMetric(DayTwo, "BBB", close: 46m, score: 70)
        };

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 = { BuildPick("BBB", entry: 46m, stop: 43m, target: 55m) }
        });

        await CreatePipeline(repository, engine).RunAsync(DayTwo, SignalHorizon.WEEK);

        var run = Assert.IsType<SignalRun>(repository.SavedRun);

        var refused = run.Funnel.Single(entry => entry.Ticker == "AAA");
        Assert.Equal(ScreenDisposition.EXCLUDED_STOP_OUT_COOLDOWN, refused.Disposition);
        Assert.Contains("2026-11-23", refused.Reason, StringComparison.Ordinal);

        // The rest of the book is unaffected: the cooldown is a refusal of one name, not a closed book.
        Assert.Equal(ScreenDisposition.PICKED, run.Funnel.Single(entry => entry.Ticker == "BBB").Disposition);
        Assert.Single(run.Items, item => item.Ticker == "BBB");
    }

    [Fact]
    public async Task RunAsync_marks_the_published_pick_as_picked_and_the_unranked_candidate_as_not_picked()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);
        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90),
            BuildMetric(DayTwo, "BBB", close: 46m, score: 70)
        };

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 = { BuildPick("AAA", entry: 100m, stop: 95m, target: 115m) }
        });

        await CreatePipeline(repository, engine).RunAsync(DayTwo, SignalHorizon.WEEK);

        var run = Assert.IsType<SignalRun>(repository.SavedRun);

        var picked = run.Funnel.Single(entry => entry.Ticker == "AAA");
        Assert.Equal(ScreenDisposition.PICKED, picked.Disposition);
        Assert.Equal(1, picked.QuantRank);

        var unranked = run.Funnel.Single(entry => entry.Ticker == "BBB");
        Assert.Equal(ScreenDisposition.CANDIDATE_NOT_PICKED, unranked.Disposition);
        Assert.Contains("did not rank", unranked.Reason, StringComparison.Ordinal);
        Assert.NotNull(unranked.ReferenceEntryPrice);
    }

    [Fact]
    public async Task RunAsync_never_bets_on_a_name_the_screen_refused_and_never_grades_an_invented_one()
    {
        var repository = new FakeSignalRepository();
        repository.Snapshots[DayTwo] = BuildSnapshot(DayTwo);

        var illiquid = BuildMetric(DayTwo, "ILLQ", close: 12m, score: 95);
        illiquid.AvgTurnover20dPhp = 1_000_000m;
        illiquid.MedianTurnover20dPhp = 900_000m;
        illiquid.ActiveTradingDays20d = 20;

        repository.Metrics[DayTwo] = new List<StockDailyMetric>
        {
            BuildMetric(DayTwo, "AAA", close: 104m, score: 90),
            illiquid
        };

        var engine = new FakeSignalEngine(new OllamaSignalOutput
        {
            Top10 =
            {
                BuildPick("ILLQ", entry: 12m, stop: 11.5m, target: 13.5m),
                BuildPick("ZZZ", entry: 10m, stop: 9m, target: 13m),
                BuildPick("AAA", entry: 100m, stop: 95m, target: 115m)
            }
        });

        await CreatePipeline(repository, engine).RunAsync(DayTwo, SignalHorizon.WEEK);

        var run = Assert.IsType<SignalRun>(repository.SavedRun);

        // A refused name is a control group, never a bet: the funnel row exists, the pick does not.
        Assert.DoesNotContain(run.Items, item => item.Ticker == "ILLQ");
        Assert.Equal("AAA", Assert.Single(run.Items).Ticker);
        Assert.Equal(ScreenDisposition.EXCLUDED_LIQUIDITY, run.Funnel.Single(entry => entry.Ticker == "ILLQ").Disposition);

        // An invented ticker gets no row at all: it is not a candidate the desk refused.
        Assert.DoesNotContain(run.Funnel, entry => entry.Ticker == "ZZZ");
        Assert.Equal(2, run.Funnel.Count);
    }

    private static OllamaTopPick BuildPick(string ticker, decimal entry, decimal stop, decimal target) =>
        new()
        {
            Ticker = ticker,
            ConvictionScore = 80,
            EntryPrice = entry,
            StopLoss = stop,
            TargetPrice = target,
            Thesis = $"{ticker} breaks out on expanding volume."
        };

    private static DailyMarketSnapshot BuildSnapshot(DateOnly tradeDate) =>
        new()
        {
            TradeDate = tradeDate,
            PseiClose = 8_514.08m,
            PseiSma50 = 8_409.71m,
            PseiSma200 = 8_101.25m,
            NetForeignFlowPhp = 1_280_000_000m,
            UsdPhp = 58.27m,
            MarketRegime = MarketRegime.BULLISH,
            RegimeNote = "Risk-on tape."
        };

    private static StockDailyMetric BuildMetric(DateOnly tradeDate, string ticker, decimal close, int score) =>
        new()
        {
            TradeDate = tradeDate,
            Ticker = ticker,
            CompanyName = $"{ticker} Holdings",
            Sector = "Industrial",
            ClosePrice = close,
            ChangePct = 1.2m,
            AvgTurnover20dPhp = 25_000_000m,
            VolumeRatioVs20d = 1.4m,
            Rsi14 = 55m,
            Ema20 = close - 0.5m,
            Sma50 = close - 1m,
            Sma200 = close - 2m,
            Atr14 = 0.5m,
            SupportLevel = close - 1m,
            ResistanceLevel = close + 2m,
            NetForeignTodayPhp = 2_500_000m,
            QuantPreScore = score
        };

    private static MarketDataBatch BuildBatch(DateOnly tradeDate, params string[] tickers)
    {
        var stocks = tickers
            .Select(ticker => new StockMarketData(
                ticker,
                CompanyName: $"{ticker} Holdings",
                Sector: "Industrial",
                Bars: BuildBars(),
                NetForeignTodayPhp: 5_000_000m,
                Disclosures: Array.Empty<StockDisclosure>()))
            .ToList();

        return new MarketDataBatch(
            tradeDate,
            PseiClose: 8_514.08m,
            PseiSma50: 8_409.71m,
            PseiSma200: 8_101.25m,
            NetForeignFlowPhp: 1_280_000_000m,
            UsdPhp: 58.27m,
            MarketRegime: MarketRegime.BULLISH,
            RegimeNote: "Risk-on tape.",
            Stocks: stocks,
            Source: "unit-test");
    }

    private static List<OhlcvBar> BuildBars()
    {
        const int count = 220;
        var bars = new List<OhlcvBar>(count);
        var date = new DateOnly(2026, 1, 5);
        var price = 100m;

        for (var index = 0; index < count; index++)
        {
            var close = price + 0.15m;

            bars.Add(new OhlcvBar(
                date.AddDays(index),
                Open: price,
                High: close + 0.4m,
                Low: price - 0.4m,
                Close: close,
                Volume: 3_000_000 + (index * 1_000)));

            price = close;
        }

        return bars;
    }

    private sealed class FakeSignalRepository : ISignalRepository
    {
        public Dictionary<DateOnly, DailyMarketSnapshot> Snapshots { get; } = new();

        public Dictionary<DateOnly, List<StockDailyMetric>> Metrics { get; } = new();

        public Dictionary<(DateOnly Date, SignalHorizon Horizon), SignalRun> Runs { get; } = new();

        public SignalRun? SavedRun { get; private set; }

        public int SaveRunCalls { get; private set; }

        public int SaveMarketDataCalls { get; private set; }

        public void AddRun(SignalRun run) => Runs[(run.RunDate, run.Horizon)] = run;

        public Task<DailyMarketSnapshot?> GetSnapshotAsync(
            DateOnly tradeDate,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Snapshots.GetValueOrDefault(tradeDate));

        public Task<DailyMarketSnapshot?> GetLatestSnapshotAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Snapshots.Count == 0
                ? null
                : Snapshots.OrderBy(entry => entry.Key).Last().Value);

        public Task<IReadOnlyList<StockDailyMetric>> GetMetricsAsync(
            DateOnly tradeDate,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<StockDailyMetric> metrics = Metrics.TryGetValue(tradeDate, out var stored)
                ? stored
                : Array.Empty<StockDailyMetric>();

            return Task.FromResult(metrics);
        }

        public Task<StockDailyMetric?> GetMetricAsync(
            DateOnly tradeDate,
            string ticker,
            CancellationToken cancellationToken = default)
        {
            var metric = Metrics.TryGetValue(tradeDate, out var stored)
                ? stored.FirstOrDefault(item => string.Equals(item.Ticker, ticker, StringComparison.OrdinalIgnoreCase))
                : null;

            return Task.FromResult(metric);
        }

        public Task<IReadOnlyList<DateOnly>> GetSnapshotDatesAsync(CancellationToken cancellationToken = default)
        {
            IReadOnlyList<DateOnly> dates = Snapshots.Keys.OrderBy(date => date).ToList();
            return Task.FromResult(dates);
        }

        public Task<IReadOnlyList<DateOnly>> GetRunDatesAsync(
            SignalHorizon horizon,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<DateOnly> dates = Runs.Keys
                .Where(key => key.Horizon == horizon)
                .Select(key => key.Date)
                .OrderBy(date => date)
                .ToList();

            return Task.FromResult(dates);
        }

        public Task<SignalRun?> GetLatestRunAsync(
            SignalHorizon horizon,
            CancellationToken cancellationToken = default)
        {
            var run = Runs
                .Where(entry => entry.Key.Horizon == horizon)
                .OrderBy(entry => entry.Key.Date)
                .Select(entry => entry.Value)
                .LastOrDefault();

            return Task.FromResult(run);
        }

        public Task<SignalRun?> GetRunAsync(
            DateOnly runDate,
            SignalHorizon horizon,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Runs.GetValueOrDefault((runDate, horizon)));

        public Task<SignalRun?> GetPreviousRunAsync(
            DateOnly beforeDate,
            SignalHorizon horizon,
            CancellationToken cancellationToken = default)
        {
            var run = Runs
                .Where(entry => entry.Key.Horizon == horizon && entry.Key.Date < beforeDate)
                .OrderBy(entry => entry.Key.Date)
                .Select(entry => entry.Value)
                .LastOrDefault();

            return Task.FromResult(run);
        }

        public Task<IReadOnlyList<SignalRun>> GetRunsForTickerAsync(
            string ticker,
            SignalHorizon horizon,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<SignalRun> runs = Runs
                .Where(entry =>
                    entry.Key.Horizon == horizon &&
                    entry.Value.Items.Any(item => string.Equals(item.Ticker, ticker, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(entry => entry.Key.Date)
                .Select(entry => entry.Value)
                .ToList();

            return Task.FromResult(runs);
        }

        public Task<IReadOnlyList<SignalRun>> GetAllRunsAsync(
            SignalHorizon? horizon = null,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<SignalRun> runs = Runs
                .Where(entry => horizon is null || entry.Key.Horizon == horizon)
                .OrderBy(entry => entry.Key.Date)
                .Select(entry => entry.Value)
                .ToList();

            return Task.FromResult(runs);
        }

        public Task<IReadOnlyList<StockDailyMetric>> GetMetricsRangeAsync(
            DateOnly fromDate,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<StockDailyMetric> metrics = Metrics
                .Where(entry => entry.Key >= fromDate)
                .OrderBy(entry => entry.Key)
                .SelectMany(entry => entry.Value)
                .ToList();

            return Task.FromResult(metrics);
        }

        public int ResolvedOutcomeCalls { get; private set; }

        public IReadOnlyList<SignalItem> ResolvedItems { get; private set; } = Array.Empty<SignalItem>();

        public Task UpdateResolvedOutcomesAsync(
            IReadOnlyList<SignalItem> items,
            CancellationToken cancellationToken = default)
        {
            ResolvedOutcomeCalls++;
            ResolvedItems = items;
            return Task.CompletedTask;
        }

        public Task SaveMarketDataAsync(
            MarketDataBatch batch,
            IReadOnlyList<StockDailyMetric> metrics,
            CancellationToken cancellationToken = default)
        {
            SaveMarketDataCalls++;
            Snapshots[batch.TradeDate] = MarketDataMapper.ToSnapshot(batch);
            Metrics[batch.TradeDate] = metrics.ToList();
            return Task.CompletedTask;
        }

        public Task SaveSignalRunAsync(SignalRun run, CancellationToken cancellationToken = default)
        {
            SaveRunCalls++;
            SavedRun = run;
            Runs[(run.RunDate, run.Horizon)] = run;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeMarketDataProvider : IMarketDataProvider
    {
        private readonly MarketDataBatch _batch;
        private readonly IReadOnlyDictionary<string, IReadOnlyList<StockDisclosure>> _companyDisclosures;

        public FakeMarketDataProvider(
            MarketDataBatch batch,
            IReadOnlyDictionary<string, IReadOnlyList<StockDisclosure>>? companyDisclosures = null)
        {
            _batch = batch;
            _companyDisclosures = companyDisclosures
                ?? new Dictionary<string, IReadOnlyList<StockDisclosure>>(StringComparer.OrdinalIgnoreCase);
        }

        public bool WasCalled { get; private set; }

        /// <summary>The tickers the pipeline asked the exchange to re-read, in order.</summary>
        public IReadOnlyList<string>? RequestedTickers { get; private set; }

        public Task<MarketDataBatch> FetchAsync(DateOnly tradeDate, CancellationToken cancellationToken = default)
        {
            WasCalled = true;
            return Task.FromResult(_batch);
        }

        public Task<IReadOnlyDictionary<string, IReadOnlyList<StockDisclosure>>> FetchCompanyDisclosuresAsync(
            IReadOnlyList<string> tickers,
            DateOnly sessionDate,
            CancellationToken cancellationToken = default)
        {
            RequestedTickers = tickers;

            return Task.FromResult(_companyDisclosures);
        }
    }

    private sealed class FakeKnowledgeService : IKnowledgeRetrievalService
    {
        private readonly IReadOnlyList<KnowledgeSnippet> _snippets;

        public FakeKnowledgeService(params KnowledgeSnippet[] snippets)
        {
            _snippets = snippets;
        }

        public int RetrieveCalls { get; private set; }

        public KnowledgeQuery? LastQuery { get; private set; }

        public Task<IReadOnlyList<KnowledgeSnippet>> RetrieveAsync(
            KnowledgeQuery query,
            CancellationToken cancellationToken = default)
        {
            RetrieveCalls++;
            LastQuery = query;

            IReadOnlyList<KnowledgeSnippet> filtered = _snippets
                .Take(Math.Max(1, query.MaxSnippets))
                .ToList();

            return Task.FromResult(filtered);
        }

        public Task<IReadOnlyList<KnowledgeDocumentDto>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<KnowledgeDocumentDto>>(Array.Empty<KnowledgeDocumentDto>());

        public Task<KnowledgeIngestionResult> IndexBuiltInAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new KnowledgeIngestionResult(0, 0, 0, 0, 0, "none"));

        public Task<KnowledgeDocumentDto> IngestAsync(
            KnowledgeUploadRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }

    private sealed class FakeSignalEngine : IOllamaSignalEngine
    {
        private readonly OllamaSignalOutput _output;

        public FakeSignalEngine(OllamaSignalOutput output)
        {
            _output = output;
        }

        public string EngineName => "FakeEngine";

        /// <summary>How many times the pipeline asked the model for an answer.</summary>
        public int Calls { get; private set; }

        public OllamaSignalRequest? LastRequest { get; private set; }

        public Task<OllamaSignalResult> GenerateSignalAsync(
            OllamaSignalRequest request,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            LastRequest = request;

            var metadata = new OllamaGenerationMetadata(
                EngineName,
                "fake-model",
                "fake-prompt-hash",
                Temperature: 0.1m,
                Seed: 42,
                PromptCharacters: 12_000,
                PromptTokens: 3_000,
                CompletionTokens: 1_200,
                RetryCount: 0,
                LatencyMs: 4_200,
                SchemaConstrained: true,
                FastExtractionApplied: false);

            return Task.FromResult(new OllamaSignalResult(_output, metadata));
        }
    }
    /// <summary>
    /// An engine that knows both contracts. It records how the pipeline asked — one session call or
    /// one call per book — and can simulate the two failure modes that must not cost a book: a session
    /// call that throws, and a session answer that forgot a book.
    /// </summary>
    private sealed class FakeSessionEngine : IOllamaSignalEngine, IOllamaSignalSessionEngine
    {
        private readonly bool _failSession;
        private readonly IReadOnlyList<SignalHorizon>? _missing;

        public FakeSessionEngine(
            bool failSession = false,
            IReadOnlyList<SignalHorizon>? missing = null)
        {
            _failSession = failSession;
            _missing = missing;
        }

        public string EngineName => "FakeSessionEngine";

        /// <summary>Single-book calls.</summary>
        public int Calls { get; private set; }

        /// <summary>Whole-session calls.</summary>
        public int SessionCalls { get; private set; }

        public OllamaSessionRequest? LastSession { get; private set; }

        public Task<OllamaSignalResult> GenerateSignalAsync(
            OllamaSignalRequest request,
            CancellationToken cancellationToken = default)
        {
            Calls++;

            return Task.FromResult(new OllamaSignalResult(BuildOutput(), BuildMetadata()));
        }

        public Task<OllamaSessionResult> GenerateSessionAsync(
            OllamaSessionRequest request,
            CancellationToken cancellationToken = default)
        {
            SessionCalls++;
            LastSession = request;

            if (_failSession)
            {
                throw new SignalGenerationException("The session call failed.");
            }

            var books = request.Horizons
                .Where(horizon => _missing is null || !_missing.Contains(horizon))
                .ToDictionary(horizon => horizon, _ => BuildOutput());

            var metadata = BuildMetadata() with
            {
                PromptBatchId = "batch-1",
                PromptBatchSize = request.Horizons.Count
            };

            return Task.FromResult(new OllamaSessionResult(books, metadata));
        }

        private static OllamaSignalOutput BuildOutput() => new()
        {
            Top10 = { BuildPick("AAA", entry: 100m, stop: 95m, target: 115m) }
        };

        private static OllamaGenerationMetadata BuildMetadata() => new(
            "FakeSessionEngine",
            "fake-model",
            "fake-prompt-hash",
            Temperature: 0.1m,
            Seed: 42,
            PromptCharacters: 30_000,
            PromptTokens: 9_000,
            CompletionTokens: 4_000,
            RetryCount: 0,
            LatencyMs: 9_000,
            SchemaConstrained: true,
            FastExtractionApplied: false);
    }

    /// <summary>A healthy book: the standard PHP 1,000,000 desk account, no open trades.</summary>
    private sealed class StubPortfolioRepository : IPortfolioRepository
    {
        public PortfolioAccount Account { get; } = new()
        {
            Id = 1,
            StartingCapitalPhp = 1_000_000m,
            CashBalancePhp = 1_000_000m,
            MaxRiskPerTradePct = 1m,
            SmallSizeRiskMultiplier = 0.5m,
            MaxPositionPct = 20m,
            MaxPortfolioHeatPct = 6m
        };

        public Task<PortfolioAccount> GetOrCreateAccountAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Account);

        public Task<PortfolioAccount> UpdateAccountAsync(
            PortfolioAccount account,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(account);

        public Task<IReadOnlyList<PortfolioTrade>> GetOpenTradesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PortfolioTrade>>(Array.Empty<PortfolioTrade>());

        public Task<IReadOnlyList<PortfolioTrade>> GetClosedTradesAsync(
            int take = 100,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PortfolioTrade>>(Array.Empty<PortfolioTrade>());

        public Task<PortfolioTrade?> GetTradeAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult<PortfolioTrade?>(null);

        public Task<PortfolioTrade> AddTradeAsync(
            PortfolioTrade trade,
            CancellationToken cancellationToken = default) =>
            throw new PortfolioRuleViolationException("This stub book does not accept trades.");

        public Task<PortfolioTrade> UpdateTradeAsync(
            PortfolioTrade trade,
            CancellationToken cancellationToken = default) =>
            throw new PortfolioRuleViolationException("This stub book does not accept trades.");
    }

    /// <summary>A book whose storage is down: the run must not fail because of it.</summary>
    private sealed class BrokenPortfolioRepository : IPortfolioRepository
    {
        public Task<PortfolioAccount> GetOrCreateAccountAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("portfolio storage is unavailable");

        public Task<PortfolioAccount> UpdateAccountAsync(
            PortfolioAccount account,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("portfolio storage is unavailable");

        public Task<IReadOnlyList<PortfolioTrade>> GetOpenTradesAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("portfolio storage is unavailable");

        public Task<IReadOnlyList<PortfolioTrade>> GetClosedTradesAsync(
            int take = 100,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("portfolio storage is unavailable");

        public Task<PortfolioTrade?> GetTradeAsync(int id, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("portfolio storage is unavailable");

        public Task<PortfolioTrade> AddTradeAsync(
            PortfolioTrade trade,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("portfolio storage is unavailable");

        public Task<PortfolioTrade> UpdateTradeAsync(
            PortfolioTrade trade,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("portfolio storage is unavailable");
    }
}
