using System.Reflection;
using Microsoft.AspNetCore.RateLimiting;
using PseSignalDesk.WebApi.Controllers;
using PseSignalDesk.WebApi.Services;

namespace PseSignalDesk.Tests.WebApi;

/// <summary>
/// Every endpoint that fans out to an upstream feed or spends model credit must carry its hourly
/// policy. The limiter is opt-in per action, so a refactor that drops the attribute removes the
/// protection silently — these tests are the tripwire.
/// </summary>
public sealed class SignalsControllerRateLimitTests
{
    /// <summary>
    /// The actions live on the split <c>api/signals</c> controllers, so every case names the
    /// controller that owns it: a refactor that moves an action without its attribute must fail here.
    /// </summary>
    public static TheoryData<Type, string> ExpensiveEndpoints => new()
    {
        { typeof(SignalsController), nameof(SignalsController.RunNow) },
        { typeof(TrainingController), nameof(TrainingController.RunBacktest) },
        { typeof(TrainingController), nameof(TrainingController.Train) },
        { typeof(TrainingController), nameof(TrainingController.TrainAll) },
        { typeof(ScorecardController), nameof(ScorecardController.EvalLlm) }
    };

    [Theory]
    [MemberData(nameof(ExpensiveEndpoints))]
    public void Expensive_endpoint_carries_the_shared_rate_limit_policy(Type controller, string action)
    {
        var method = controller.GetMethod(action, BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(method);

        var attribute = method.GetCustomAttribute<EnableRateLimitingAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(DeskRateLimitPolicies.Expensive, attribute.PolicyName);
    }

    [Fact]
    public void Whole_session_run_carries_its_own_tighter_policy()
    {
        // One run-all call can spend four rankings while the expensive budget counts requests,
        // so the endpoint must never fall back to the shared policy or to no policy at all.
        var method = typeof(SignalsController).GetMethod(
            nameof(SignalsController.RunAll),
            BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(method);

        var attribute = method.GetCustomAttribute<EnableRateLimitingAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(DeskRateLimitPolicies.Session, attribute.PolicyName);
    }

    public static TheoryData<Type, string> StoredReadEndpoints => new()
    {
        { typeof(SignalsController), nameof(SignalsController.GetLatest) },
        { typeof(SignalsController), nameof(SignalsController.GetByDate) },
        { typeof(SignalsController), nameof(SignalsController.GetDates) },
        { typeof(ScorecardController), nameof(ScorecardController.GetScorecard) },
        { typeof(TrainingController), nameof(TrainingController.GetDeskMemory) }
    };

    [Theory]
    [MemberData(nameof(StoredReadEndpoints))]
    public void Stored_reads_are_not_capped(Type controller, string action)
    {
        // The terminal re-reads its stored session freely; capping those would break the desk, not
        // protect the upstream feeds.
        var method = controller.GetMethod(action, BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(method);
        Assert.Null(method.GetCustomAttribute<EnableRateLimitingAttribute>());
    }

    [Fact]
    public void Research_lookup_carries_the_upstream_policy()
    {
        var method = typeof(ResearchController).GetMethod(
            nameof(ResearchController.GetResearch),
            BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(method);

        var attribute = method.GetCustomAttribute<EnableRateLimitingAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(DeskRateLimitPolicies.Upstream, attribute.PolicyName);
    }

    [Theory]
    [InlineData(nameof(KnowledgeController.Reindex))]
    [InlineData(nameof(KnowledgeController.Upload))]
    public void Knowledge_ingestion_carries_the_model_policy(string action)
    {
        var method = typeof(KnowledgeController).GetMethod(action, BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(method);

        var attribute = method.GetCustomAttribute<EnableRateLimitingAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(DeskRateLimitPolicies.Model, attribute.PolicyName);
    }
}
