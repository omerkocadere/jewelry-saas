using KuyumSmart.Application.AiStudio.Studio.Rendering;

namespace KuyumSmart.Tests.AiStudio;

public class RenderRecipeTests
{
    private static readonly CreativeScenePlan Plan =
        new("gifting", "velvet case", "close product-dominant", "warm glow", "green and gold", "one prop");

    [Fact]
    public void ToJson_FromJson_RoundTrips()
    {
        var recipe = new RenderRecipe("dark-luxury", Plan, "snowy backdrop");
        var back = RenderRecipe.FromJson(recipe.ToJson());
        Assert.NotNull(back);
        Assert.Equal("dark-luxury", back.DirectionKey);
        Assert.Equal(Plan, back.Plan);
        Assert.Equal("snowy backdrop", back.UserDirection);
    }

    [Fact]
    public void FromJson_ReadsARecipeStoredWithTheRetiredAngleField()
    {
        // Every recipe written before the per-variation angle budget was retired carries an "angle" member.
        // Those rows still power "generate in this style", so the extra member must be skipped, not fatal.
        var stored = """
            {"directionKey":"marble-stone","plan":{"concept":"minimal luxury slab","surface":"polished white marble slab","composition":"centered","lighting":"soft wrap key","colorRelation":"muted neutrals","propApproach":"no props"},"angle":1,"userDirection":null}
            """;

        var recipe = RenderRecipe.FromJson(stored);

        Assert.NotNull(recipe);
        Assert.Equal("marble-stone", recipe.DirectionKey);
        Assert.Equal("no props", recipe.Plan.PropApproach);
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
