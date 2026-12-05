using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Application.AI;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.Tests.Application.Signals;

public sealed class SignalJsonParserTests
{
    private readonly SignalJsonParser _parser = new();

    private const string ValidPayload = """
        {
          "top_10": [
            {
              "rank": 1,
              "ticker": "ICT",
              "conviction_score": 88,
              "entry_price": 506.5,
              "stop_loss": 473.2,
              "target_price": 575.0,
              "thesis": "Breakout above the {resistance} shelf on 2.4x volume.",
              "deviation_reason": null
            },
            {
              "rank": 2,
              "ticker": "BDO",
              "conviction_score": "76",
              "entry_price": "148.10",
              "stop_loss": "140.10",
              "target_price": "164.50",
              "thesis": "Foreign inflow into the banks."
            }
          ],
          "dropped_from_yesterday": [
            {
              "ticker": "RLC",
              "previous_rank": 2,
              "drop_category": "DISPLACED",
              "reason": "Rotated into higher-conviction names."
            }
          ]
        }
        """;

    [Fact]
    public void Parse_accepts_a_clean_json_object_and_numeric_strings()
    {
        var result = _parser.Parse(ValidPayload);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Output!.Top10.Count);
        Assert.Equal(76m, result.Output.Top10[1].ConvictionScore);
        Assert.Equal(148.10m, result.Output.Top10[1].EntryPrice);
        Assert.Single(result.Output.DroppedFromYesterday);
    }

    [Fact]
    public void Parse_strips_markdown_fences_and_surrounding_chatter()
    {
        var raw = $"""
            Here is the desk view for today.

            ```json
            {ValidPayload}
            ```

            Let me know if you need the raw screen.
            """;

        var result = _parser.Parse(raw);

        Assert.True(result.IsSuccess);
        Assert.Contains("\"top_10\"", result.ExtractedJson);
    }

    [Fact]
    public void ExtractJsonObject_ignores_braces_inside_strings()
    {
        const string raw = """{"top_10":[{"ticker":"ICT","thesis":"gap through {resistance}"}]}""";

        var extracted = SignalJsonParser.ExtractJsonObject(raw);

        Assert.Equal(raw, extracted);
    }

    [Fact]
    public void Parse_rejects_a_payload_without_top_10()
    {
        const string raw = """{"top_10": [], "dropped_from_yesterday": []}""";

        var result = _parser.Parse(raw);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, error => error.Contains("top_10", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_rejects_duplicate_tickers()
    {
        const string raw = """
            {
              "top_10": [
                { "rank": 1, "ticker": "ICT", "conviction_score": 80, "entry_price": 10, "stop_loss": 9, "target_price": 12, "thesis": "a" },
                { "rank": 2, "ticker": "ict", "conviction_score": 70, "entry_price": 10, "stop_loss": 9, "target_price": 12, "thesis": "b" }
              ]
            }
            """;

        var result = _parser.Parse(raw);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, error => error.Contains("duplicate", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Parse_rejects_stops_on_the_wrong_side_of_the_entry()
    {
        const string raw = """
            {
              "top_10": [
                { "rank": 1, "ticker": "ICT", "conviction_score": 80, "entry_price": 10, "stop_loss": 11, "target_price": 12, "thesis": "a" }
              ]
            }
            """;

        var result = _parser.Parse(raw);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, error => error.Contains("stop_loss", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_rejects_an_unknown_drop_category()
    {
        const string raw = """
            {
              "top_10": [
                { "rank": 1, "ticker": "ICT", "conviction_score": 80, "entry_price": 10, "stop_loss": 9, "target_price": 12, "thesis": "a" }
              ],
              "dropped_from_yesterday": [
                { "ticker": "RLC", "drop_category": "MOONSHOT", "reason": "n/a" }
              ]
            }
            """;

        var result = _parser.Parse(raw);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, error => error.Contains("drop_category", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_ignores_a_model_that_still_echoes_rank_and_drift_status()
    {
        // Older prompts asked for rank and drift_status. A model that keeps sending them (with a
        // nonsense drift value) must not burn the one corrective retry on fields the server owns.
        const string raw = """
            {
              "top_10": [
                {
                  "rank": 9,
                  "ticker": "ICT",
                  "conviction_score": 80,
                  "entry_price": 10,
                  "stop_loss": 9,
                  "target_price": 12,
                  "thesis": "a",
                  "drift_status": "MOONSHOT",
                  "previous_rank": 42
                }
              ]
            }
            """;

        var result = _parser.Parse(raw);

        Assert.True(result.IsSuccess);
        Assert.Single(result.Output!.Top10);
    }

    [Fact]
    public void Parse_fails_cleanly_when_there_is_no_json_object()
    {
        var result = _parser.Parse("I could not produce a list today.");

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, error => error.Contains("No JSON object", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_fails_cleanly_on_an_empty_response()
    {
        var result = _parser.Parse("   ");

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, error => error.Contains("empty", StringComparison.OrdinalIgnoreCase));
    }

    private const string SessionBook = """
        {
          "top_10": [
            {
              "ticker": "ICT",
              "conviction_score": 88,
              "entry_price": 506.5,
              "stop_loss": 473.2,
              "target_price": 575.0,
              "thesis": "Breakout above the resistance shelf on 2.4x volume."
            }
          ],
          "dropped_from_yesterday": []
        }
        """;

    private static readonly SignalHorizon[] AllHorizons =
    {
        SignalHorizon.DAY,
        SignalHorizon.WEEK,
        SignalHorizon.MONTH,
        SignalHorizon.YEAR
    };

    [Fact]
    public void ParseSession_returns_every_validated_book_keyed_by_horizon()
    {
        var payload = "{" + string.Join(",", AllHorizons.Select(horizon => $"\"{horizon}\":{SessionBook}")) + "}";

        var result = _parser.ParseSession(payload, AllHorizons);

        Assert.True(result.IsSuccess);
        Assert.Equal(4, result.Books.Count);
        Assert.Empty(result.Errors);
        Assert.Empty(result.MissingHorizons(AllHorizons));
        Assert.Equal("ICT", result.Books[SignalHorizon.YEAR].Top10.Single().Ticker);
    }

    [Fact]
    public void ParseSession_matches_book_keys_case_insensitively()
    {
        var payload = $$"""{"day": {{SessionBook}}, "Week": {{SessionBook}}}""";

        var result = _parser.ParseSession(payload, new[] { SignalHorizon.DAY, SignalHorizon.WEEK });

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Books.Count);
    }

    [Fact]
    public void ParseSession_keeps_the_books_that_parsed_and_names_the_one_that_did_not()
    {
        var invalidBook = """
            {
              "top_10": [
                {
                  "ticker": "ICT",
                  "conviction_score": 88,
                  "entry_price": 500.0,
                  "stop_loss": 520.0,
                  "target_price": 575.0,
                  "thesis": "Stop above entry is not a plan."
                }
              ],
              "dropped_from_yesterday": []
            }
            """;

        var payload = $$"""{"DAY": {{SessionBook}}, "WEEK": {{invalidBook}}}""";

        var result = _parser.ParseSession(payload, new[] { SignalHorizon.DAY, SignalHorizon.WEEK });

        // A book that fails validation is dropped, not the whole answer: the desk re-asks that book
        // alone instead of paying for the good one twice.
        Assert.False(result.IsSuccess);
        Assert.Equal(SignalHorizon.DAY, Assert.Single(result.Books).Key);
        Assert.Contains(result.Errors, error =>
            error.StartsWith("WEEK:", StringComparison.Ordinal) &&
            error.Contains("stop_loss", StringComparison.Ordinal));
        Assert.Equal(new[] { SignalHorizon.WEEK }, result.MissingHorizons(new[] { SignalHorizon.DAY, SignalHorizon.WEEK }));
    }

    [Fact]
    public void ParseSession_reports_every_book_the_answer_left_out()
    {
        var payload = $$"""{"DAY": {{SessionBook}}}""";

        var result = _parser.ParseSession(payload, AllHorizons);

        Assert.False(result.IsSuccess);
        Assert.Equal(SignalHorizon.DAY, Assert.Single(result.Books).Key);
        Assert.Equal(3, result.Errors.Count);
        Assert.All(result.Errors, error => Assert.Contains("missing", error, StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateAgainstRequest_flags_non_candidate_tickers_and_post_atr_floor_net_rr_failures()
    {
        var request = new OllamaSignalRequest(
            new DateOnly(2026, 11, 24),
            SignalHorizon.DAY,
            MarketRegime.BULLISH,
            "Bullish",
            6_500m,
            null,
            58m,
            new[]
            {
                new SignalCandidateInput(
                    Ticker: "ICT",
                    CompanyName: "ICTSI",
                    Sector: "Industrials",
                    ClosePrice: 100m,
                    ChangePct: 1m,
                    AvgTurnover20dPhp: 100_000_000m,
                    VolumeRatioVs20d: 1.5m,
                    Rsi14: 58m,
                    Ema20: 98m,
                    Sma50: 95m,
                    Sma200: 90m,
                    Atr14: 5m,
                    SupportLevel: 95m,
                    ResistanceLevel: 112m,
                    NetForeignTodayPhp: null,
                    QuantPreScore: 80,
                    Disclosures: Array.Empty<StockDisclosure>())
            },
            Array.Empty<PriorSignalInput>());

        // FAKE is not in CANDIDATES; ICT gives a tight 2-peso stop (gross R:R = 4.0) that
        // widens to 1.2x ATR14 (6.0 pesos) under DAY's floor, leaving net R:R below 2.00.
        var output = new OllamaSignalOutput
        {
            Top10 = new List<OllamaTopPick>
            {
                new()
                {
                    Ticker = "FAKE",
                    ConvictionScore = 80,
                    EntryPrice = 50m,
                    StopLoss = 45m,
                    TargetPrice = 62m,
                    Thesis = "Hallucinated."
                },
                new()
                {
                    Ticker = "ICT",
                    ConvictionScore = 78,
                    EntryPrice = 100m,
                    StopLoss = 98m,
                    TargetPrice = 108m,
                    Thesis = "Tight stop becomes sub-2.0 after ATR floor."
                }
            }
        };

        var errors = _parser.ValidateAgainstRequest(output, request);

        Assert.Equal(2, errors.Count);
        Assert.Contains(errors, e => e.Contains("FAKE", StringComparison.Ordinal) && e.Contains("CANDIDATES", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("ICT", StringComparison.Ordinal) && e.Contains("ATR stop floor", StringComparison.Ordinal));
    }
}
