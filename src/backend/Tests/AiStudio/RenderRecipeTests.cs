using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Tests.AiStudio;

public class RenderRecipeTests
{
    private static readonly CreativeScenePlan Plan =
        new("gifting", "velvet case", "close product-dominant", "warm glow", "green and gold", "one prop");

    [Fact]
    public void ToJson_FromJson_RoundTrips()
    {
        var recipe = new RenderRecipe("dark-luxury", Plan, AngleFreedom.Subtle, "snowy backdrop");
        var back = RenderRecipe.FromJson(recipe.ToJson());
        Assert.NotNull(back);
        Assert.Equal("dark-luxury", back!.DirectionKey);
        Assert.Equal(Plan, back.Plan);
        Assert.Equal(AngleFreedom.Subtle, back.Angle);
        Assert.Equal("snowy backdrop", back.UserDirection);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{not json")]
    [InlineData("{\"Intent\":1}")] // missing DirectionKey → incomplete
    public void FromJson_InvalidOrIncomplete_ReturnsNull(string? json)
    {
        Assert.Null(RenderRecipe.FromJson(json));
    }
}
