using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Domain.Services;
using PseSignalDesk.Application.AI;

namespace PseSignalDesk.Application.Signals;

/// <summary>
/// Result of parsing and validating a model response. Errors are human-readable and
/// are fed back into the corrective retry prompt.
/// </summary>
public sealed record SignalParseResult(
    OllamaSignalOutput? Output,
    IReadOnlyList<string> Errors,
    string? ExtractedJson)
{
    public bool IsSuccess => Output is not null && Errors.Count == 0;

    public static SignalParseResult Success(OllamaSignalOutput output, string extractedJson) =>
        new(output, Array.Empty<string>(), extractedJson);

    public static SignalParseResult Failure(IReadOnlyList<string> errors, string? extractedJson = null) =>
        new(null, errors, extractedJson);
}

/// <summary>
/// Result of parsing a whole-session answer: one entry per book the model got right, plus every
/// error, prefixed with the horizon it belongs to. A session is usable as soon as one book parsed;
/// the caller re-asks only for the horizons that are missing instead of throwing four books away.
/// </summary>
public sealed record SignalSessionParseResult(
    IReadOnlyDictionary<SignalHorizon, OllamaSignalOutput> Books,
    IReadOnlyList<string> Errors,
    string? ExtractedJson)
{
    public bool IsSuccess => Books.Count > 0 && Errors.Count == 0;

    public IReadOnlyList<SignalHorizon> MissingHorizons(IReadOnlyList<SignalHorizon> requested) =>
        requested.Where(horizon => !Books.ContainsKey(horizon)).ToList();

    public static SignalSessionParseResult Failure(string error, string? extractedJson = null) =>
        Failure(new[] { error }, extractedJson);

    public static SignalSessionParseResult Failure(IReadOnlyList<string> errors, string? extractedJson = null) =>
        new(new Dictionary<SignalHorizon, OllamaSignalOutput>(), errors, extractedJson);
}

/// <summary>
/// Defensive parser for LLM output: strips markdown fences, extracts the outermost
/// JSON object from prose and enforces the trading contract before anything is saved.
/// </summary>
public sealed class SignalJsonParser
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public SignalParseResult Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return SignalParseResult.Failure(new[] { "The model returned an empty response." });
        }

        var json = ExtractJsonObject(raw);
        if (json is null)
        {
            return SignalParseResult.Failure(new[]
            {
                "No JSON object could be found in the response. Return a single JSON object with top_10 and dropped_from_yesterday."
            });
        }

        OllamaSignalOutput? output;
        try
        {
            output = JsonSerializer.Deserialize<OllamaSignalOutput>(json, SerializerOptions);
        }
        catch (JsonException ex)
        {
            return SignalParseResult.Failure(new[] { $"The response was not valid JSON: {ex.Message}" }, json);
        }

        if (output is null)
        {
            return SignalParseResult.Failure(new[] { "The JSON payload deserialized to null." }, json);
        }

        output.Top10 ??= new List<OllamaTopPick>();
        output.DroppedFromYesterday ??= new List<OllamaDrop>();

        var errors = Validate(output);
        return errors.Count == 0
            ? SignalParseResult.Success(output, json)
            : SignalParseResult.Failure(errors, json);
    }

    /// <summary>
    /// Parses the answer to a whole-session request: one JSON object keyed by horizon
    /// (<c>DAY</c>, <c>WEEK</c>, <c>MONTH</c>, <c>YEAR</c>), each holding the same contract as a
    /// single-book answer. Book keys are matched case-insensitively, a book that fails validation is
    /// reported and left out, and the returned dictionary only ever contains validated books.
    /// </summary>
    public SignalSessionParseResult ParseSession(string? raw, IReadOnlyList<SignalHorizon> horizons)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return SignalSessionParseResult.Failure("The model returned an empty response.");
        }

        var json = ExtractJsonObject(raw);
        if (json is null)
        {
            return SignalSessionParseResult.Failure(
                "No JSON object could be found in the response. Return a single JSON object keyed by horizon, " +
                "with one top_10 and dropped_from_yesterday per book.");
        }

        Dictionary<string, JsonElement>? booksByKey;
        try
        {
            booksByKey = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, SerializerOptions);
        }
        catch (JsonException ex)
        {
            return SignalSessionParseResult.Failure($"The response was not valid JSON: {ex.Message}", json);
        }

        if (booksByKey is null || booksByKey.Count == 0)
        {
            return SignalSessionParseResult.Failure("The JSON payload contained no book objects.", json);
        }

        var books = new Dictionary<SignalHorizon, OllamaSignalOutput>();
        var errors = new List<string>();

        foreach (var horizon in horizons)
        {
            var key = booksByKey.Keys.FirstOrDefault(candidate =>
                string.Equals(candidate, horizon.ToString(), StringComparison.OrdinalIgnoreCase));

            if (key is null)
            {
                errors.Add($"{horizon}: the response is missing this book.");
                continue;
            }

            OllamaSignalOutput? output;
            try
            {
                output = booksByKey[key].Deserialize<OllamaSignalOutput>(SerializerOptions);
            }
            catch (JsonException ex)
            {
                errors.Add($"{horizon}: the book was not valid JSON ({ex.Message}).");
                continue;
            }

            if (output is null)
            {
                errors.Add($"{horizon}: the book deserialized to null.");
                continue;
            }

            output.Top10 ??= new List<OllamaTopPick>();
            output.DroppedFromYesterday ??= new List<OllamaDrop>();

            var bookErrors = Validate(output);
            if (bookErrors.Count == 0)
            {
                books[horizon] = output;
                continue;
            }

            errors.AddRange(bookErrors.Select(error => $"{horizon}: {error}"));
        }

        return new SignalSessionParseResult(books, errors, json);
    }

    /// <summary>
    /// Validates a structurally valid model output against the candidate universe and deterministic
    /// PSE microstructure gates (DAY static band, ATR stop floor, and per-horizon net R:R) so the
    /// single corrective retry can repair hallucinated tickers or tight-stop rejections before
    /// <see cref="SignalPipelineService"/> discards them silently.
    /// </summary>
    public IReadOnlyList<string> ValidateAgainstRequest(OllamaSignalOutput output, OllamaSignalRequest request)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(request);

        if (request.Candidates.Count == 0)
        {
            return Array.Empty<string>();
        }

        var errors = new List<string>();
        var profile = HorizonProfile.For(request.Horizon);
        var candidateByTicker = request.Candidates
            .ToDictionary(c => c.Ticker.Trim().ToUpperInvariant(), StringComparer.OrdinalIgnoreCase);

        foreach (var pick in output.Top10)
        {
            var ticker = (pick.Ticker ?? string.Empty).Trim().ToUpperInvariant();
            if (ticker.Length == 0)
            {
                continue;
            }

            if (!candidateByTicker.TryGetValue(ticker, out var candidate))
            {
                errors.Add($"{ticker}: ticker is not in CANDIDATES; only choose from the provided candidate list.");
                continue;
            }

            var plan = profile.Horizon == SignalHorizon.DAY
                ? PseBoardLotService.NormalizeTradePlanWithinStaticLimits(
                    candidate.ClosePrice,
                    pick.EntryPrice,
                    pick.StopLoss,
                    pick.TargetPrice)
                : PseBoardLotService.NormalizeTradePlan(pick.EntryPrice, pick.StopLoss, pick.TargetPrice);

            var flooredStop = PseBoardLotService.ApplyAtrStopFloor(
                plan.Entry,
                plan.StopLoss,
                candidate.Atr14,
                profile.AtrStopMultiplier);

            if (flooredStop < plan.StopLoss)
            {
                plan = profile.Horizon == SignalHorizon.DAY
                    ? PseBoardLotService.NormalizeTradePlanWithinStaticLimits(
                        candidate.ClosePrice,
                        plan.Entry,
                        flooredStop,
                        plan.Target)
                    : PseBoardLotService.NormalizeTradePlan(plan.Entry, flooredStop, plan.Target);
            }

            if (profile.RequireNetRewardRisk)
            {
                var netRr = PseBoardLotService.ComputeNetRiskReward(plan.Entry, plan.StopLoss, plan.Target);
                if (netRr < profile.MinimumNetRiskReward)
                {
                    errors.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}: after the {1} {2:0.##}x ATR stop floor (stop {3:0.###}), net reward-to-risk is {4:0.00} " +
                        "which is below the {5:0.00} minimum; widen target_price or choose another candidate.",
                        ticker,
                        profile.Horizon,
                        profile.AtrStopMultiplier,
                        plan.StopLoss,
                        netRr,
                        profile.MinimumNetRiskReward));
                }
            }
        }

        return errors;
    }

    /// <summary>
    /// Extracts the outermost balanced JSON object, ignoring braces inside strings.
    /// </summary>
    public static string? ExtractJsonObject(string raw)
    {
        var start = raw.IndexOf('{');
        if (start < 0)
        {
            return null;
        }

        var depth = 0;
        var inString = false;
        var escaped = false;

        for (var i = start; i < raw.Length; i++)
        {
            var c = raw[i];

            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '"')
                {
                    inString = false;
                }

                continue;
            }

            switch (c)
            {
                case '"':
                    inString = true;
                    break;
                case '{':
                    depth++;
                    break;
                case '}':
                    depth--;
                    if (depth == 0)
                    {
                        return raw.Substring(start, i - start + 1);
                    }

                    break;
            }
        }

        return null;
    }

    private static List<string> Validate(OllamaSignalOutput output)
    {
        var errors = new List<string>();
        var picks = output.Top10;

        if (picks.Count == 0)
        {
            errors.Add("top_10 must contain at least one pick.");
        }

        if (picks.Count > 10)
        {
            errors.Add($"top_10 must contain at most 10 picks (received {picks.Count}).");
        }

        var seenTickers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < picks.Count; index++)
        {
            var pick = picks[index];
            var ticker = (pick.Ticker ?? string.Empty).Trim().ToUpperInvariant();
            var label = ticker.Length == 0 ? $"pick #{index + 1}" : ticker;

            if (ticker.Length == 0)
            {
                errors.Add($"{label}: ticker is required.");
            }
            else if (!seenTickers.Add(ticker))
            {
                errors.Add($"{label}: duplicate ticker in top_10.");
            }

            if (pick.EntryPrice <= 0m)
            {
                errors.Add($"{label}: entry_price must be greater than zero.");
            }

            if (pick.StopLoss <= 0m || pick.StopLoss >= pick.EntryPrice)
            {
                errors.Add($"{label}: stop_loss must be greater than zero and below entry_price.");
            }

            if (pick.TargetPrice <= pick.EntryPrice)
            {
                errors.Add($"{label}: target_price must be above entry_price.");
            }

            if (pick.ConvictionScore < 0m || pick.ConvictionScore > 100m)
            {
                errors.Add($"{label}: conviction_score must be between 0 and 100.");
            }

            if (string.IsNullOrWhiteSpace(pick.Thesis))
            {
                errors.Add($"{label}: thesis is required.");
            }
        }

        foreach (var drop in output.DroppedFromYesterday)
        {
            var ticker = (drop.Ticker ?? string.Empty).Trim().ToUpperInvariant();

            if (ticker.Length == 0)
            {
                errors.Add("dropped_from_yesterday: every entry needs a ticker.");
            }

            if (!Enum.TryParse<DropCategory>(drop.DropCategory, ignoreCase: true, out var category) ||
                !Enum.IsDefined(category))
            {
                errors.Add(
                    $"{(ticker.Length == 0 ? "dropped ticker" : ticker)}: drop_category '{drop.DropCategory}' is invalid; expected INVALIDATED, TARGET_HIT or DISPLACED.");
            }

            if (string.IsNullOrWhiteSpace(drop.Reason))
            {
                errors.Add($"{(ticker.Length == 0 ? "dropped ticker" : ticker)}: drop reason is required.");
            }
        }

        return errors;
    }
}

