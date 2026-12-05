using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Infrastructure.AI;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.Application.AI;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Tests.Infrastructure;

/// <summary>
/// The engine is exercised against a stub <see cref="HttpMessageHandler"/> that routes by the
/// <c>model</c> field of the request body: no socket is opened and nothing about the live
/// Ollama Cloud catalogue is assumed.
/// </summary>
public sealed class OllamaSignalEngineTests
{
    private const string ReasoningModel = "deepseek-v4.1-flash";
    private const string FastModel = "glm-5.3-flash";

    private const string ModelNotFound = """{"error": "model 'x' not found. Try glm-5.3-flash:cloud."}""";

    private const string ValidPayload = """
        {
          "top_10": [
            {
              "rank": 1,
              "ticker": "ICT",
              "conviction_score": 88,
              "entry_price": 506.5,
              "stop_loss": 473.2,
              "target_price": 590.0,
              "thesis": "Breakout above the resistance shelf on 2.4x volume.",
              "bear_case": "A close under 473 invalidates the breakout."
            }
          ],
          "dropped_from_yesterday": []
        }
        """;

    [Fact]
    public async Task GenerateSignalAsync_keeps_the_ranking_when_the_fast_model_is_not_served()
    {
        var handler = new ModelRoutingHandler(FastModel, HttpStatusCode.NotFound, ModelNotFound, ReasoningModel, ValidPayload);
        var engine = CreateEngine(handler, fastModel: FastModel);

        var result = await engine.GenerateSignalAsync(BuildRequest());

        // A wrong fast-model name is an optional-pass problem: the book still comes back.
        Assert.Single(result.Output.Top10);
        Assert.Equal("ICT", result.Output.Top10[0].Ticker);
        Assert.Equal(1, handler.CallsFor(FastModel));
        Assert.Equal(1, handler.CallsFor(ReasoningModel));
    }

    [Fact]
    public async Task GenerateSignalAsync_stops_calling_a_fast_model_the_endpoint_rejects()
    {
        var handler = new ModelRoutingHandler(FastModel, HttpStatusCode.NotFound, ModelNotFound, ReasoningModel, ValidPayload);
        var engine = CreateEngine(handler, fastModel: FastModel);

        // Two horizons of the same session.
        await engine.GenerateSignalAsync(BuildRequest());
        await engine.GenerateSignalAsync(BuildRequest() with { Horizon = SignalHorizon.DAY });

        // One 404 is enough: the pass switches itself off instead of throwing once per horizon.
        Assert.Equal(1, handler.CallsFor(FastModel));
        Assert.Equal(2, handler.CallsFor(ReasoningModel));
    }

    [Fact]
    public async Task GenerateSignalAsync_still_reports_a_ranking_failure_as_signal_generation()
    {
        var handler = new ModelRoutingHandler(
            ReasoningModel, HttpStatusCode.NotFound, ModelNotFound,
            FastModel, """{"summary": "Nothing structural to add."}""");
        var engine = CreateEngine(handler, fastModel: FastModel);

        var error = await Assert.ThrowsAsync<SignalGenerationException>(
            () => engine.GenerateSignalAsync(BuildRequest()));

        // The API contract is unchanged: a failed ranking is a 502 with the upstream detail.
        Assert.Contains("Ollama Cloud returned HTTP 404", error.Message, StringComparison.Ordinal);
        Assert.Contains("not found", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GenerateSignalAsync_skips_the_fast_pass_when_no_fast_model_is_configured()
    {
        var handler = new ModelRoutingHandler(FastModel, HttpStatusCode.NotFound, ModelNotFound, ReasoningModel, ValidPayload);
        var engine = CreateEngine(handler, fastModel: "   ");

        await engine.GenerateSignalAsync(BuildRequest());

        Assert.Equal(0, handler.CallsFor(FastModel));
        Assert.Equal(1, handler.CallsFor(ReasoningModel));
    }

    [Fact]
    public async Task GenerateSignalAsync_constrains_the_response_with_a_json_schema_and_sends_the_sampling_controls()
    {
        var handler = new CapturingHandler((_, _) => ChatOk(ValidPayload));
        var engine = CreateEngine(handler);

        await engine.GenerateSignalAsync(BuildRequest());

        using var body = JsonDocument.Parse(Assert.Single(handler.Bodies));
        var format = body.RootElement.GetProperty("format");
        Assert.Equal("object", format.GetProperty("type").GetString());

        var pickProperties = format.GetProperty("properties")
            .GetProperty("top_10")
            .GetProperty("items")
            .GetProperty("properties");

        Assert.True(pickProperties.TryGetProperty("ticker", out _));
        Assert.True(pickProperties.TryGetProperty("bear_case", out _));

        // The server assigns rank from array order, so the model is no longer asked for fields
        // the pipeline would overwrite.
        Assert.False(pickProperties.TryGetProperty("rank", out _));
        Assert.False(pickProperties.TryGetProperty("drift_status", out _));

        var options = body.RootElement.GetProperty("options");
        Assert.Equal(0.1m, options.GetProperty("temperature").GetDecimal());
        Assert.Equal(42, options.GetProperty("seed").GetInt32());
        Assert.Equal(16_384, options.GetProperty("num_ctx").GetInt32());
        Assert.Equal(4_096, options.GetProperty("num_predict").GetInt32());

        // No effort configured means no think field at all, so a provider that rejects it is
        // never handed one by default.
        Assert.False(body.RootElement.TryGetProperty("think", out _));
    }

    [Fact]
    public async Task GenerateSignalAsync_forwards_the_configured_reasoning_effort_as_think()
    {
        var handler = new CapturingHandler((_, _) => ChatOk(ValidPayload));
        var engine = CreateEngine(handler, new OllamaCloudOptions
        {
            BaseUrl = "https://ollama.test",
            ApiKey = "test-key",
            Model = ReasoningModel,
            ReasoningEffort = "high",
            FastExtractionModel = string.Empty
        });

        await engine.GenerateSignalAsync(BuildRequest());

        using var body = JsonDocument.Parse(Assert.Single(handler.Bodies));
        Assert.Equal("high", body.RootElement.GetProperty("think").GetString());
    }

    [Fact]
    public async Task GenerateSignalAsync_falls_back_to_plain_json_mode_when_the_endpoint_rejects_the_schema()
    {
        var handler = new CapturingHandler((document, _) =>
            document.RootElement.GetProperty("format").ValueKind == JsonValueKind.Object
                ? Error(HttpStatusCode.BadRequest, """{"error": "format must be json or a schema"}""")
                : ChatOk(ValidPayload));

        var engine = CreateEngine(handler);

        var result = await engine.GenerateSignalAsync(BuildRequest());

        // One rejected schema is retried once, not once per horizon.
        Assert.Equal(2, handler.Bodies.Count);
        Assert.False(result.Metadata.SchemaConstrained);
        Assert.Single(result.Output.Top10);

        using (var retry = JsonDocument.Parse(handler.Bodies[1]))
        {
            Assert.Equal("json", retry.RootElement.GetProperty("format").GetString());
        }

        await engine.GenerateSignalAsync(BuildRequest() with { Horizon = SignalHorizon.DAY });

        using var later = JsonDocument.Parse(handler.Bodies[2]);
        Assert.Equal("json", later.RootElement.GetProperty("format").GetString());
    }

    [Fact]
    public async Task GenerateSignalAsync_records_the_prompt_fingerprint_and_the_provider_token_usage()
    {
        var handler = new CapturingHandler((_, _) => ChatOk(ValidPayload, promptTokens: 8_123, completionTokens: 640));
        var engine = CreateEngine(handler);

        var first = await engine.GenerateSignalAsync(BuildRequest());
        var second = await engine.GenerateSignalAsync(BuildRequest());

        Assert.Equal(8_123, first.Metadata.PromptTokens);
        Assert.Equal(640, first.Metadata.CompletionTokens);
        Assert.Equal(ReasoningModel, first.Metadata.Model);
        Assert.Equal(0, first.Metadata.RetryCount);
        Assert.True(first.Metadata.SchemaConstrained);
        Assert.False(first.Metadata.FastExtractionApplied);
        Assert.True(first.Metadata.PromptCharacters > 1_000);
        Assert.Equal(64, first.Metadata.PromptHash.Length);

        // Same session and same inputs means the same fingerprint: that is what makes two runs
        // comparable instead of merely similar.
        Assert.Equal(first.Metadata.PromptHash, second.Metadata.PromptHash);
    }

    [Fact]
    public async Task GenerateSignalAsync_retries_without_thinking_when_the_reasoning_trace_used_the_whole_budget()
    {
        var handler = new CapturingHandler((_, call) => call == 1 ? EmptyReasoning() : ChatOk(ValidPayload));
        var engine = CreateEngine(handler);

        var result = await engine.GenerateSignalAsync(BuildRequest());

        // A model that thought for too long must not fail the book: the retry leaves the whole
        // completion budget for the JSON answer.
        Assert.Single(result.Output.Top10);
        Assert.Equal(1, result.Metadata.RetryCount);
        Assert.Equal(2, handler.Bodies.Count);

        using (var first = JsonDocument.Parse(handler.Bodies[0]))
        {
            Assert.False(first.RootElement.TryGetProperty("think", out _));
        }

        using (var retry = JsonDocument.Parse(handler.Bodies[1]))
        {
            Assert.False(retry.RootElement.GetProperty("think").GetBoolean());
        }

        // Remembered on this engine instance: the next generation does not pay for another overrun.
        var second = await engine.GenerateSignalAsync(BuildRequest() with { Horizon = SignalHorizon.DAY });

        Assert.Equal(0, second.Metadata.RetryCount);
        Assert.Equal(3, handler.Bodies.Count);

        using var later = JsonDocument.Parse(handler.Bodies[2]);
        Assert.False(later.RootElement.GetProperty("think").GetBoolean());
    }

    [Fact]
    public async Task GenerateSignalAsync_reports_an_empty_answer_it_could_not_recover_with_the_stop_reason()
    {
        var handler = new CapturingHandler((_, _) => EmptyReasoning());
        var engine = CreateEngine(handler);

        var error = await Assert.ThrowsAsync<SignalGenerationException>(
            () => engine.GenerateSignalAsync(BuildRequest()));

        // One retry with thinking disabled, then a sentence the operator can act on instead of
        // the upstream reasoning trace.
        Assert.Equal(2, handler.Bodies.Count);
        Assert.Contains("empty assistant message", error.Message, StringComparison.Ordinal);
        Assert.Contains("'length'", error.Message, StringComparison.Ordinal);
        Assert.Contains("4096 completion tokens", error.Message, StringComparison.Ordinal);
        Assert.Contains("one retry with thinking disabled", error.Message, StringComparison.Ordinal);
        Assert.Contains("OllamaCloud:ReasoningEffort=off", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("We need build JSON", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GenerateSignalAsync_does_not_retry_an_empty_answer_when_thinking_was_already_off()
    {
        var handler = new CapturingHandler((_, _) => EmptyReasoning());
        var engine = CreateEngine(handler, new OllamaCloudOptions
        {
            BaseUrl = "https://ollama.test",
            ApiKey = "test-key",
            Model = ReasoningModel,
            FastExtractionModel = string.Empty,
            ReasoningEffort = "off"
        });

        var error = await Assert.ThrowsAsync<SignalGenerationException>(
            () => engine.GenerateSignalAsync(BuildRequest()));

        // Repeating an identical no-thinking request would only cost another call.
        Assert.Single(handler.Bodies);
        Assert.Contains("empty assistant message", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("one retry with thinking disabled", error.Message, StringComparison.Ordinal);
    }
    /// <summary>One validated book, reused to build a session answer for any set of horizons.</summary>
    private const string SessionBookPayload = """
        {
          "top_10": [
            {
              "ticker": "ICT",
              "bear_case": "A close under 473 invalidates the breakout.",
              "thesis": "Breakout above the resistance shelf on 2.4x volume.",
              "conviction_score": 88,
              "entry_price": 506.5,
              "stop_loss": 473.2,
              "target_price": 590.0
            }
          ],
          "dropped_from_yesterday": []
        }
        """;

    private static string BuildSessionPayload(params SignalHorizon[] horizons) =>
        "{" + string.Join(",", horizons.Select(horizon => $"\"{horizon}\":{SessionBookPayload}")) + "}";

    private static OllamaSessionRequest BuildSession(params SignalHorizon[] horizons)
    {
        var requested = horizons.Length == 0
            ? new[] { SignalHorizon.DAY, SignalHorizon.WEEK, SignalHorizon.MONTH, SignalHorizon.YEAR }
            : horizons;

        return new OllamaSessionRequest(
            new DateOnly(2026, 11, 24),
            requested.Select(horizon => BuildRequest() with { Horizon = horizon }).ToList());
    }

    [Fact]
    public async Task GenerateSessionAsync_ranks_every_book_in_a_single_call()
    {
        var allHorizons = new[] { SignalHorizon.DAY, SignalHorizon.WEEK, SignalHorizon.MONTH, SignalHorizon.YEAR };
        var handler = new CapturingHandler(
            (_, _) => ChatOk(BuildSessionPayload(allHorizons), promptTokens: 21_000, completionTokens: 5_200));
        var engine = CreateEngine(handler);

        var result = await engine.GenerateSessionAsync(BuildSession());

        // One completion for four books: that is the whole point of the batch.
        Assert.Single(handler.Bodies);
        Assert.Equal(allHorizons, result.Books.Keys.OrderBy(horizon => horizon).ToArray());

        // ...and the provenance says so, so four identical token counts are never read as four bills.
        Assert.False(string.IsNullOrWhiteSpace(result.Metadata.PromptBatchId));
        Assert.Equal(4, result.Metadata.PromptBatchSize);
        Assert.Equal(21_000, result.Metadata.PromptTokens);
        Assert.Equal(5_200, result.Metadata.CompletionTokens);

        using var body = JsonDocument.Parse(Assert.Single(handler.Bodies));
        var format = body.RootElement.GetProperty("format");
        Assert.True(format.GetProperty("properties").TryGetProperty("DAY", out _));

        // The session needs a wider window and a longer answer than a single book.
        var options = body.RootElement.GetProperty("options");
        Assert.Equal(32_768, options.GetProperty("num_ctx").GetInt32());
        Assert.Equal(8_192, options.GetProperty("num_predict").GetInt32());
    }

    [Fact]
    public async Task GenerateSessionAsync_keeps_the_books_that_parsed_and_leaves_the_rest_to_the_caller()
    {
        // DAY is valid; WEEK's stop sits above its entry, so only DAY survives validation. The call
        // must not fail — three good books cannot be thrown away because a fourth is wrong.
        var payload = """
            {
              "DAY": {
                "top_10": [
                  {
                    "ticker": "ICT",
                    "bear_case": "A close under 473 invalidates the breakout.",
                    "thesis": "Breakout above the resistance shelf on 2.4x volume.",
                    "conviction_score": 88,
                    "entry_price": 506.5,
                    "stop_loss": 473.2,
                    "target_price": 590.0
                  }
                ],
                "dropped_from_yesterday": []
              },
              "WEEK": {
                "top_10": [
                  {
                    "ticker": "ICT",
                    "bear_case": "A close under 473 invalidates the breakout.",
                    "thesis": "Breakout above the resistance shelf on 2.4x volume.",
                    "conviction_score": 84,
                    "entry_price": 500.0,
                    "stop_loss": 520.0,
                    "target_price": 575.0
                  }
                ],
                "dropped_from_yesterday": []
              }
            }
            """;

        var handler = new CapturingHandler((_, _) => ChatOk(payload));
        var engine = CreateEngine(handler);

        var result = await engine.GenerateSessionAsync(BuildSession(SignalHorizon.DAY, SignalHorizon.WEEK));

        var only = Assert.Single(result.Books);
        Assert.Equal(SignalHorizon.DAY, only.Key);

        // The invalid book was fed back as a correction, and the answer that came back was accepted
        // for the book it got right.
        Assert.Equal(2, handler.Bodies.Count);
    }

    [Fact]
    public async Task GenerateSessionAsync_fails_when_no_book_survives_the_corrective_retry()
    {
        var handler = new CapturingHandler((_, _) => ChatOk("""{"session": "no books here"}"""));
        var engine = CreateEngine(handler);

        var error = await Assert.ThrowsAsync<SignalGenerationException>(
            () => engine.GenerateSessionAsync(BuildSession()));

        // Nothing usable came back twice, so the caller falls back to pricing each book on its own.
        Assert.Contains("no usable book", error.Message, StringComparison.Ordinal);
        Assert.Equal(2, handler.Bodies.Count);
    }

    [Fact]
    public async Task GenerateSessionAsync_runs_the_screening_model_once_for_the_whole_session()
    {
        var fastCalls = 0;
        var reasoningCalls = 0;
        var sessionPayload = BuildSessionPayload(
            SignalHorizon.DAY,
            SignalHorizon.WEEK,
            SignalHorizon.MONTH,
            SignalHorizon.YEAR);

        var handler = new CapturingHandler((document, _) =>
        {
            var model = document.RootElement.GetProperty("model").GetString();

            if (string.Equals(model, FastModel, StringComparison.Ordinal))
            {
                fastCalls++;
                return ChatOk("""{"summary": "Two names carry a fresh catalyst."}""");
            }

            reasoningCalls++;
            return ChatOk(sessionPayload);
        });

        var engine = CreateEngine(handler, new OllamaCloudOptions
        {
            BaseUrl = "https://ollama.test",
            ApiKey = "test-key",
            Model = ReasoningModel,
            FastExtractionModel = FastModel
        });

        var result = await engine.GenerateSessionAsync(BuildSession());

        // Paying the cheap model once per book would give back what the batch just saved.
        Assert.Equal(1, fastCalls);
        Assert.Equal(1, reasoningCalls);
        Assert.True(result.Metadata.FastExtractionApplied);
        Assert.Equal(4, result.Books.Count);
    }

    [Fact]
    public async Task GenerateSignalAsync_retries_once_when_pick_is_not_in_candidates()
    {
        const string hallucinatedPayload = """
            {
              "top_10": [
                {
                  "ticker": "FAKE",
                  "bear_case": "A close under 95 invalidates the setup.",
                  "thesis": "Not in the screened candidate table.",
                  "conviction_score": 82,
                  "entry_price": 100.0,
                  "stop_loss": 95.0,
                  "target_price": 115.0
                }
              ],
              "dropped_from_yesterday": []
            }
            """;

        var handler = new CapturingHandler((_, call) =>
            call == 1 ? ChatOk(hallucinatedPayload) : ChatOk(ValidPayload));
        var engine = CreateEngine(handler);

        var result = await engine.GenerateSignalAsync(BuildRequest());

        Assert.Equal(2, handler.Bodies.Count);
        Assert.Equal(1, result.Metadata.RetryCount);
        Assert.Equal("ICT", Assert.Single(result.Output.Top10).Ticker);
        Assert.Contains("FAKE: ticker is not in CANDIDATES", handler.Bodies[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task GenerateSessionAsync_unions_candidates_across_books_for_fast_extraction()
    {
        var dayBook = BuildRequest() with { Horizon = SignalHorizon.DAY };
        var monthCandidate = dayBook.Candidates[0] with
        {
            Ticker = "ALI",
            CompanyName = "Ayala Land, Inc.",
            HorizonScore = 91m,
            Disclosures = new[]
            {
                new StockDisclosure(new DateOnly(2026, 11, 24), "Ayala Land Q3 earnings beat", "Earnings")
            }
        };
        var monthBook = dayBook with
        {
            Horizon = SignalHorizon.MONTH,
            Candidates = new[] { monthCandidate }
        };

        var session = new OllamaSessionRequest(new DateOnly(2026, 11, 24), new[] { dayBook, monthBook });
        string? capturedFastPrompt = null;

        var handler = new CapturingHandler((document, _) =>
        {
            var model = document.RootElement.GetProperty("model").GetString();
            if (string.Equals(model, FastModel, StringComparison.Ordinal))
            {
                capturedFastPrompt = document.RootElement.GetProperty("messages")[1].GetProperty("content").GetString();
                return ChatOk("""{"summary": "ALI reported earnings growth; ICT steady."}""");
            }

            const string monthBook = """
                {
                  "top_10": [
                    {
                      "ticker": "ALI",
                      "bear_case": "A close below 30 breaks support.",
                      "thesis": "Earnings catalyst.",
                      "conviction_score": 82,
                      "entry_price": 32.0,
                      "stop_loss": 30.0,
                      "target_price": 38.0
                    }
                  ],
                  "dropped_from_yesterday": []
                }
                """;
            var payload = "{\"DAY\": " + SessionBookPayload + ", \"MONTH\": " + monthBook + "}";
            return ChatOk(payload);
        });

        var engine = CreateEngine(handler, new OllamaCloudOptions
        {
            BaseUrl = "https://ollama.test",
            ApiKey = "test-key",
            Model = ReasoningModel,
            FastExtractionModel = FastModel
        });

        var result = await engine.GenerateSessionAsync(session);

        Assert.NotNull(capturedFastPrompt);
        Assert.Contains("- ICT |", capturedFastPrompt, StringComparison.Ordinal);
        Assert.Contains("- ALI |", capturedFastPrompt, StringComparison.Ordinal);
        Assert.Equal(2, result.Books.Count);
    }

    /// <summary>
    /// The exact live failure this pass fixes: the model spent its whole <c>num_predict</c>
    /// budget on the reasoning trace, so <c>content</c> is empty and the trace is cut off.
    /// </summary>
    private static HttpResponseMessage EmptyReasoning(
        string thinking = "We need build JSON top_10 from candidates, week horizon, bearish regime.",
        string doneReason = "length",
        int completionTokens = 4_096)
    {
        var envelope = JsonSerializer.Serialize(new
        {
            model = ReasoningModel,
            message = new { role = "assistant", content = string.Empty, thinking },
            done = true,
            done_reason = doneReason,
            prompt_eval_count = 8_123,
            eval_count = completionTokens
        });

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(envelope, Encoding.UTF8, "application/json")
        };
    }

    private static HttpResponseMessage ChatOk(
        string content,
        int? promptTokens = null,
        int? completionTokens = null)
    {
        var envelope = JsonSerializer.Serialize(new
        {
            model = ReasoningModel,
            message = new { role = "assistant", content },
            prompt_eval_count = promptTokens,
            eval_count = completionTokens
        });

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(envelope, Encoding.UTF8, "application/json")
        };
    }

    private static HttpResponseMessage Error(HttpStatusCode status, string body) =>
        new(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };

    private static OllamaSignalEngine CreateEngine(ModelRoutingHandler handler, string fastModel) =>
        CreateEngine(handler, new OllamaCloudOptions
        {
            BaseUrl = "https://ollama.test",
            ApiKey = "test-key",
            Model = ReasoningModel,
            FastExtractionModel = fastModel
        });

    private static OllamaSignalEngine CreateEngine(HttpMessageHandler handler, OllamaCloudOptions? options = null) =>
        new(
            new HttpClient(handler),
            Options.Create(options ?? new OllamaCloudOptions
            {
                BaseUrl = "https://ollama.test",
                ApiKey = "test-key",
                Model = ReasoningModel,
                // The optional pre-pass is exercised by its own tests: a single-call test must
                // stay a single call, so the default here is "no fast model".
                FastExtractionModel = string.Empty
            }),
            new SignalJsonParser(),
            NullLogger<OllamaSignalEngine>.Instance);

    private static OllamaSignalRequest BuildRequest() =>
        new(
            TradeDate: new DateOnly(2026, 11, 24),
            Horizon: SignalHorizon.WEEK,
            Regime: MarketRegime.BULLISH,
            RegimeNote: "PSEi above its 50D and 200D averages.",
            PseiClose: 8_514.08m,
            NetForeignFlowPhp: null,
            UsdPhp: 58.27m,
            Candidates: new List<SignalCandidateInput>
            {
                new(
                    Ticker: "ICT",
                    CompanyName: "International Container Terminal Services, Inc.",
                    Sector: "Industrial",
                    ClosePrice: 430m,
                    ChangePct: 1.25m,
                    AvgTurnover20dPhp: 250_000_000m,
                    VolumeRatioVs20d: 1.4m,
                    Rsi14: 58.2m,
                    Ema20: 421m,
                    Sma50: 405m,
                    Sma200: 372m,
                    Atr14: 9.5m,
                    SupportLevel: 415m,
                    ResistanceLevel: 448m,
                    NetForeignTodayPhp: null,
                    QuantPreScore: 74,
                    Disclosures: Array.Empty<StockDisclosure>())
            },
            YesterdayTop10: Array.Empty<PriorSignalInput>());

    /// <summary>
    /// Records every request body and answers through a supplied delegate, so a test can assert
    /// on the exact JSON the engine sends (schema, options, think) without a socket.
    /// </summary>
    private sealed class CapturingHandler : HttpMessageHandler
    {
        private readonly Func<JsonDocument, int, HttpResponseMessage> _respond;

        public CapturingHandler(Func<JsonDocument, int, HttpResponseMessage> respond)
        {
            _respond = respond;
        }

        public List<string> Bodies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);

            Bodies.Add(body);

            using var document = JsonDocument.Parse(body);

            return _respond(document, Bodies.Count);
        }
    }

    private sealed class ModelRoutingHandler : HttpMessageHandler
    {
        private readonly string _failingModel;
        private readonly HttpStatusCode _failingStatus;
        private readonly string _failingBody;
        private readonly string _healthyModel;
        private readonly string _healthyContent;
        private readonly ConcurrentDictionary<string, int> _calls = new(StringComparer.Ordinal);

        public ModelRoutingHandler(
            string failingModel,
            HttpStatusCode failingStatus,
            string failingBody,
            string healthyModel,
            string healthyContent)
        {
            _failingModel = failingModel;
            _failingStatus = failingStatus;
            _failingBody = failingBody;
            _healthyModel = healthyModel;
            _healthyContent = healthyContent;
        }

        public int CallsFor(string model) => _calls.TryGetValue(model, out var count) ? count : 0;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Assert.Equal("https://ollama.test/api/chat", request.RequestUri!.ToString());

            var body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);

            using var document = JsonDocument.Parse(body);
            var model = document.RootElement.GetProperty("model").GetString() ?? string.Empty;
            _calls.AddOrUpdate(model, 1, (_, count) => count + 1);

            if (string.Equals(model, _failingModel, StringComparison.Ordinal))
            {
                return Json(_failingStatus, _failingBody);
            }

            if (string.Equals(model, _healthyModel, StringComparison.Ordinal))
            {
                var envelope = JsonSerializer.Serialize(new
                {
                    model,
                    message = new { role = "assistant", content = _healthyContent }
                });

                return Json(HttpStatusCode.OK, envelope);
            }

            return Json(HttpStatusCode.BadRequest, """{"error": "unexpected model name in test"}""");
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
            new(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
    }
}
