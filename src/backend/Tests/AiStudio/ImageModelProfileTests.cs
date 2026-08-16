using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Services.AiStudio.Providers.FalAi;
using KuyumSmart.Infrastructure.Services.AiStudio.Providers.KieAi;
using KuyumSmart.Infrastructure.Services.AiStudio.Providers;
using KuyumSmart.Infrastructure.Services.AiStudio;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>
/// Per-model request schemas. These are pure functions over a <see cref="RenderSpec"/>, so they are the cheapest
/// place to catch the mistakes that actually happen here: a key name that differs between two vendors serving
/// the same model family, a knob sent to a model that rejects it, or an aspect ratio snapping to the wrong enum.
/// </summary>
public class ImageModelProfileTests
{
    private static RenderSpec Spec(
        string? systemPrompt = null,
        string modelId = "fal-ai/nano-banana-2/edit",
        int width = 1080,
        int height = 1080,
        AiImageTier tier = AiImageTier.Social,
        string prompt = "a prompt"
    ) => new(prompt, 7, modelId, width, height, tier, systemPrompt);

    private static IOptionsMonitor<AiStudioOptions> FakeOptions() =>
        new StaticOptionsMonitor<AiStudioOptions>(new AiStudioOptions { FalAi = new FalAiOptions { SafetyTolerance = "4" } });

    private static string Json(object body) => JsonSerializer.Serialize(body);

    // ─── fal: the system_prompt channel ──────────────────────────────────────
    // The deterministic identity/protection layer must ride alongside the creative prompt when the composer
    // supplied one, and be entirely absent from the body — not just null/empty — when it didn't, since fal
    // treats a present-but-empty system_prompt as an (empty) instruction rather than "no instruction".

    [Fact]
    public void FalNanoBanana_IncludesSystemPrompt_WhenPresent()
    {
        var body = new FalNanoBananaEditProfile(FakeOptions()).BuildInput(Spec("identity rules"), ["https://x/y.webp"]);

        Assert.Contains("identity rules", Json(body));
    }

    [Fact]
    public void FalNanoBanana_OmitsSystemPromptKey_WhenNull()
    {
        var body = new FalNanoBananaEditProfile(FakeOptions()).BuildInput(Spec(null), ["https://x/y.webp"]);

        Assert.DoesNotContain("system_prompt", Json(body));
    }

    [Fact]
    public void FalNanoBanana_OmitsSystemPromptKey_WhenBlank()
    {
        var body = new FalNanoBananaEditProfile(FakeOptions()).BuildInput(Spec("   "), ["https://x/y.webp"]);

        Assert.DoesNotContain("system_prompt", Json(body));
    }

    // ─── kie: different keys for the same concepts ───────────────────────────

    [Fact]
    public void KieNanoBananaEdit_SendsImageUrls_AndNoFalOnlyKnobs()
    {
        var body = new KieNanoBananaEditProfile().BuildInput(Spec(), ["https://x/y.webp"]);
        var json = Json(body);

        Assert.Contains("image_urls", json);
        // kie's nano-banana-edit exposes none of these; sending them risks a 500 on an API that answers
        // validation failures with HTTP 200.
        Assert.DoesNotContain("resolution", json);
        Assert.DoesNotContain("seed", json);
        Assert.DoesNotContain("safety_tolerance", json);
        Assert.DoesNotContain("system_prompt", json);
    }

    [Fact]
    public void KieNanoBanana2_SendsImageInput_NotImageUrls()
    {
        var body = new KieNanoBanana2Profile().BuildInput(Spec(modelId: "nano-banana-2"), ["https://x/y.webp"]);
        var json = Json(body);

        // The single easiest key to get wrong: nano-banana-2 takes `image_input`, its sibling takes `image_urls`.
        Assert.Contains("image_input", json);
        Assert.DoesNotContain("image_urls", json);
    }

    [Theory]
    [InlineData(AiImageTier.Premium, "2K")]
    [InlineData(AiImageTier.Social, "1K")]
    public void KieNanoBanana2_MapsTierToResolution(AiImageTier tier, string expected)
    {
        var body = new KieNanoBanana2Profile().BuildInput(Spec(modelId: "nano-banana-2", tier: tier), ["https://x/y"]);

        Assert.Contains(expected, Json(body));
    }

    // ─── kie: the identity lock has nowhere else to go ───────────────────────

    // Both kie profiles are covered, not just the registered one: the shelved nano-banana-edit profile is only
    // worth keeping if it still works the day someone re-registers it.
    public static TheoryData<IImageModelProfile, int> KieProfilesAndPromptCaps =>
        new() { { new KieNanoBanana2Profile(), 20000 }, { new KieNanoBananaEditProfile(), 5000 } };

    [Theory]
    [MemberData(nameof(KieProfilesAndPromptCaps))]
    public void KieProfiles_FoldSystemPromptIntoPrompt(IImageModelProfile profile, int _)
    {
        var json = Json(profile.BuildInput(Spec("IDENTITY-LOCK"), ["https://x/y.webp"]));

        // kie has no system channel, so the lock must survive inside `prompt` — losing it silently is how a ring
        // comes back as a different ring.
        Assert.Contains("IDENTITY-LOCK", json);
        Assert.DoesNotContain("system_prompt", json);
    }

    [Theory]
    [MemberData(nameof(KieProfilesAndPromptCaps))]
    public void KieProfiles_TrimTheCreativeHalf_NotTheIdentityLock(IImageModelProfile profile, int promptCap)
    {
        // A creative prompt far past the model's cap: the lock must still be intact, and first, afterwards.
        var body = profile.BuildInput(Spec("IDENTITY-LOCK", prompt: new string('x', promptCap + 3000)), ["https://x/y.webp"]);

        var prompt = JsonSerializer.SerializeToElement(body).GetProperty("prompt").GetString()!;
        Assert.StartsWith("IDENTITY-LOCK", prompt);
        Assert.True(prompt.Length <= promptCap, $"prompt was {prompt.Length} chars, over the model's {promptCap} cap");
    }

    /// <summary>
    /// Both tiers run the SAME model on both vendors, separating on its resolution bucket rather than on two
    /// different models. That is what lets one profile per vendor be the whole registered surface — reintroducing
    /// a second model for the Social tier would silently need a second profile wired, and the catalog would
    /// return null for it instead.
    /// </summary>
    [Fact]
    public void BothVendors_RunOneEditModelAcrossBothTiers()
    {
        Assert.Equal(
            new KieAiOptions().ModelForTier(AiImageTier.Premium),
            new KieAiOptions().ModelForTier(AiImageTier.Social)
        );
        Assert.Equal(
            new FalAiOptions().ModelForTier(AiImageTier.Premium),
            new FalAiOptions().ModelForTier(AiImageTier.Social)
        );
    }

    // ─── the cross-vendor collision this whole Vendor tag exists to prevent ──

    private static ImageModelCatalog FullCatalog() =>
        new(
            [
                new FalNanoBananaEditProfile(FakeOptions()),
                new FalMaiImageEditProfile(),
                new KieNanoBananaEditProfile(),
                new KieNanoBanana2Profile(),
            ]
        );

    /// <summary>
    /// The invariant the <c>Vendor</c> tag buys: a resolved profile ALWAYS belongs to the vendor that is about to
    /// send the request. Both vendors ship a model whose id contains "nano-banana", so a family match alone would
    /// let fal's profile claim kie's model and build a fal-shaped body for it — a request that fails while naming
    /// the wrong field. (Note this is scoped to the active vendor by design; putting a kie id under the fal
    /// options section is a configuration error, not something the catalog can or should second-guess.)
    /// </summary>
    [Theory]
    [InlineData(AiImageProviderKind.FalAi, "fal-ai/nano-banana-2/edit")]
    [InlineData(AiImageProviderKind.FalAi, "microsoft/mai-image-2.5/edit")]
    [InlineData(AiImageProviderKind.KieAi, "google/nano-banana-edit")]
    [InlineData(AiImageProviderKind.KieAi, "nano-banana-2")]
    public void Catalog_OnlyEverResolvesAProfileOfTheRequestedVendor(AiImageProviderKind vendor, string modelId)
    {
        var profile = FullCatalog().Resolve(vendor, modelId);

        Assert.NotNull(profile);
        Assert.Equal(vendor, profile.Vendor);
    }

    [Fact]
    public void Catalog_PicksTheRightProfileWithinAVendor()
    {
        var catalog = FullCatalog();

        // The two kie Nano Banana profiles have genuinely different schemas and overlapping names, so the more
        // specific one has to win for its own id.
        Assert.IsType<KieNanoBananaEditProfile>(catalog.Resolve(AiImageProviderKind.KieAi, "google/nano-banana-edit"));
        Assert.IsType<KieNanoBanana2Profile>(catalog.Resolve(AiImageProviderKind.KieAi, "nano-banana-2"));
        Assert.IsType<FalNanoBananaEditProfile>(catalog.Resolve(AiImageProviderKind.FalAi, "fal-ai/nano-banana-2/edit"));
        Assert.IsType<FalMaiImageEditProfile>(catalog.Resolve(AiImageProviderKind.FalAi, "microsoft/mai-image-2.5/edit"));
    }

    [Fact]
    public void Catalog_ReturnsNull_ForAnUnknownModelId()
    {
        var catalog = new ImageModelCatalog([new FalNanoBananaEditProfile(FakeOptions())]);

        Assert.Null(catalog.Resolve(AiImageProviderKind.FalAi, "fal-ai/some-model-we-never-wired"));
    }
}
