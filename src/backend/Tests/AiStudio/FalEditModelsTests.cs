using System.Text.Json;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Services.AiStudio;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>Covers the <c>system_prompt</c> seam on <see cref="NanoBananaEditModel.BuildRequestBody"/>: the
/// deterministic identity/protection layer must ride alongside the creative prompt when the composer supplied
/// one, and must be entirely absent from the request body — not just null/empty — when it didn't, since fal
/// treats a present-but-empty <c>system_prompt</c> as an (empty) instruction rather than "no instruction".</summary>
public class FalEditModelsTests
{
    private static RenderSpec Spec(string? systemPrompt) =>
        new("a prompt", 7, "fal-ai/nano-banana-2/edit", 1080, 1080, AiImageTier.Social, systemPrompt);

    /// <summary>Always returns the same <see cref="AiStudioOptions"/> — sufficient for a unit test that never
    /// hot-reloads config.</summary>
    private sealed class StaticOptionsMonitor(AiStudioOptions value) : IOptionsMonitor<AiStudioOptions>
    {
        public AiStudioOptions CurrentValue { get; } = value;

        public AiStudioOptions Get(string? name) => CurrentValue;

        public IDisposable? OnChange(Action<AiStudioOptions, string?> listener) => null;
    }

    private static IOptionsMonitor<AiStudioOptions> FakeOptions() =>
        new StaticOptionsMonitor(new AiStudioOptions { FalAi = new FalAiOptions { SafetyTolerance = "4" } });

    [Fact]
    public void BuildRequestBody_IncludesSystemPrompt_WhenPresent()
    {
        var model = new NanoBananaEditModel(FakeOptions());

        var body = model.BuildRequestBody(Spec("identity rules"), ["https://x/y.webp"]);

        Assert.Contains("identity rules", JsonSerializer.Serialize(body));
    }

    [Fact]
    public void BuildRequestBody_OmitsSystemPromptKey_WhenNull()
    {
        var model = new NanoBananaEditModel(FakeOptions());

        var body = model.BuildRequestBody(Spec(null), ["https://x/y.webp"]);

        Assert.DoesNotContain("system_prompt", JsonSerializer.Serialize(body));
    }

    [Fact]
    public void BuildRequestBody_OmitsSystemPromptKey_WhenBlank()
    {
        var model = new NanoBananaEditModel(FakeOptions());

        var body = model.BuildRequestBody(Spec("   "), ["https://x/y.webp"]);

        Assert.DoesNotContain("system_prompt", JsonSerializer.Serialize(body));
    }
}
