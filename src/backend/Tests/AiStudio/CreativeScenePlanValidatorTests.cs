using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Infrastructure.Services.AiStudio;

namespace KuyumSmart.Tests.AiStudio;

public class CreativeScenePlanValidatorTests
{
    private static CreativeScenePlan Valid() =>
        new("gifting", "velvet case", "close, product-dominant", "warm glow", "green and gold", "one prop");

    [Fact]
    public void Accepts_AndTrims_ValidPlan()
    {
        var raw = Valid() with { Concept = "  gifting   moment " };
        Assert.True(CreativeScenePlanValidator.TryAccept(raw, out var clean));
        Assert.Equal("gifting moment", clean.Concept);
    }

    [Theory]
    [InlineData("")]                              // blank
    [InlineData("add a model wearing the ring")]  // forbidden person (phrase token)
    public void Rejects_ForbiddenOrBlank(string badComposition) =>
        Assert.False(CreativeScenePlanValidator.TryAccept(Valid() with { Composition = badComposition }, out _));

    [Theory]
    [InlineData("top-down flat lay")]     // a standard jewelry composition, NOT a banned angle command
    [InlineData("overhead soft light")]   // a lighting term, NOT an angle command
    [InlineData("lit from behind")]        // backlight, NOT "show the back of the product"
    [InlineData("a high angle hero shot")] // composition language — angle is code-owned, not word-policed
    public void Accepts_PhotographyLanguage_NoAngleWordPolicing(string field) =>
        Assert.True(CreativeScenePlanValidator.TryAccept(Valid() with { Composition = field, Lighting = field }, out _));

    [Fact]
    public void Accepts_LegitimateJewelryCopy_WithoutOverBlocking()
    {
        // "handmade" and "hand-cut" should NOT be blocked anymore (bare "hand" removed, phrase tokens used instead)
        var plan = Valid() with { Concept = "handmade heirloom", PropApproach = "hand-cut velvet swatch" };
        Assert.True(CreativeScenePlanValidator.TryAccept(plan, out var clean));
        Assert.Equal("handmade heirloom", clean.Concept);
        Assert.Equal("hand-cut velvet swatch", clean.PropApproach);
    }

    [Theory]
    [InlineData("worn by a hand model")]  // phrase token "hand model" — a person/hand on the product
    [InlineData("model wearing the piece")]
    public void Rejects_PhraseTokens(string badComposition) =>
        Assert.False(CreativeScenePlanValidator.TryAccept(Valid() with { Composition = badComposition }, out _));

    [Fact]
    public void Rejects_AndClears_SanitizedOutput()
    {
        // When rejection occurs, out parameter should be set to default (null)
        var bad = Valid() with { Composition = "worn by a hand model" };
        Assert.False(CreativeScenePlanValidator.TryAccept(bad, out var sanitized));
        Assert.Null(sanitized);
    }

    [Fact]
    public void Rejects_NullField_WithoutThrowing()
    {
        // A missing field in LLM JSON deserializes to null despite NRT annotations — must reject, never NRE.
        var bad = Valid() with { Surface = null! };
        Assert.False(CreativeScenePlanValidator.TryAccept(bad, out var sanitized));
        Assert.Null(sanitized);
    }
}
