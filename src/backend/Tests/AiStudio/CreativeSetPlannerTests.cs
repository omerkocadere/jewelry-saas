using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Services.AiStudio;
using Microsoft.Extensions.Options;

using KuyumSmart.Infrastructure.Services.Background;

namespace KuyumSmart.Tests.AiStudio;

public class CreativeSetPlannerTests
{
    private static CreativeSetRequest Request(int count = 4) => AiStudioTestData.SetRequest(count);

    private sealed class StubClient(string? json) : IPlannerClient
    {
        public Task<string?> RequestPlansJsonAsync(CreativeSetRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(json);
    }

    private sealed class Options(bool throwOnFailure) : IOptionsMonitor<AiStudioOptions>
    {
        private readonly AiStudioOptions _value =
            new() { Planner = new PlannerOptions { ThrowOnFailure = throwOnFailure } };
        public AiStudioOptions CurrentValue => _value;
        public AiStudioOptions Get(string? name) => _value;
        public IDisposable? OnChange(Action<AiStudioOptions, string?> listener) => null;
    }

    private static IOptionsMonitor<AiStudioOptions> StubOptions(bool throwOnFailure = false) => new Options(throwOnFailure);

    // Happy path: whole-object JSON → parsed type + colour + N plans
    [Fact]
    public async Task Parses_Type_Colour_AndPlans()
    {
        const string json = """
        {"jewelryType":"ring","metalColour":"yellow gold","plans":[
          {"concept":"a","surface":"b","composition":"c","lighting":"d","colorRelation":"e","propApproach":"f"},
          {"concept":"a2","surface":"b2","composition":"c2","lighting":"d2","colorRelation":"e2","propApproach":"f2"}
        ]}
        """;
        var planner = new CreativeSetPlanner(new StubClient(json), StubOptions(throwOnFailure: false));
        var result = await planner.PlanSetAsync(Request(count: 2), CancellationToken.None);

        Assert.Equal(JewelryType.Ring, result.JewelryType);
        Assert.Equal(MetalColour.YellowGold, result.MetalColour);
        Assert.Equal(2, result.Plans.Count);
    }

    // Unrecognised type/colour → Unknown, but plans still returned
    [Fact]
    public async Task UnknownTypeOrColour_DegradesToUnknown()
    {
        const string json = """
        {"jewelryType":"brooch","metalColour":"champagne","plans":[
          {"concept":"a","surface":"b","composition":"c","lighting":"d","colorRelation":"e","propApproach":"f"}
        ]}
        """;
        var planner = new CreativeSetPlanner(new StubClient(json), StubOptions(throwOnFailure: false));
        var result = await planner.PlanSetAsync(Request(count: 1), CancellationToken.None);

        Assert.Equal(JewelryType.Unknown, result.JewelryType);
        Assert.Equal(MetalColour.Unknown, result.MetalColour);
        Assert.Single(result.Plans);
    }

    // Null client response, fallback enabled → fallback plans + Unknown/Unknown
    [Fact]
    public async Task NullResponse_FallsBack_WithUnknownFacts()
    {
        var planner = new CreativeSetPlanner(new StubClient(null), StubOptions(throwOnFailure: false));
        var result = await planner.PlanSetAsync(Request(count: 4), CancellationToken.None);

        Assert.Equal(JewelryType.Unknown, result.JewelryType);
        Assert.Equal(MetalColour.Unknown, result.MetalColour);
        Assert.Equal(4, result.Plans.Count); // FallbackScenePlanner
    }

    [Fact]
    public async Task FallsBack_WhenLlmReturnsTooFewOrInvalid()
    {
        var planner = new CreativeSetPlanner(new StubClient("{\"plans\":[]}"), StubOptions(throwOnFailure: false));
        var result = await planner.PlanSetAsync(Request(count: 4), CancellationToken.None);
        Assert.Equal(4, result.Plans.Count);
    }

    [Fact]
    public async Task FallsBack_WhenLlmReturnsAPlanThatFailsValidation()
    {
        // "hand model" trips CreativeScenePlanValidator's forbidden-token guard — one bad plan among enough
        // candidates still can't reach the requested count, so the whole set degrades to fallback.
        const string json = """
        {"jewelryType":"ring","metalColour":"yellow gold","plans":[
          {"concept":"a","surface":"b","composition":"worn by a hand model","lighting":"d","colorRelation":"e","propApproach":"f"}
        ]}
        """;
        var planner = new CreativeSetPlanner(new StubClient(json), StubOptions(throwOnFailure: false));
        var result = await planner.PlanSetAsync(Request(count: 1), CancellationToken.None);
        Assert.Single(result.Plans);
        Assert.NotEqual("a", result.Plans[0].Concept); // came from FallbackScenePlanner, not the rejected LLM plan
    }

    [Fact]
    public async Task Throws_InsteadOfFallback_WhenThrowOnFailureIsSet()
    {
        // The DEFAULT (AiStudio:Planner:ThrowOnFailure=true): a planning failure fails the render rather than
        // quietly shipping deterministic plans the jeweler pays for and publishes.
        var planner = new CreativeSetPlanner(new StubClient(null), StubOptions(throwOnFailure: true));

        var ex = await Assert.ThrowsAsync<AiStudioRenderException>(
            () => planner.PlanSetAsync(Request(count: 4), CancellationToken.None)
        );
        // The CODE is what matters: it is stored on the job and resolved into the jeweler's own language, so a
        // bare exception here would surface as the generic "unexpected error" card.
        Assert.Equal(AiStudioErrors.ScenePlanningFailed.Code, ex.Error.Code);
    }
}
