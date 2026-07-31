using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Tests.AiStudio;

public class MetalColourResolverTests
{
    [Theory]
    [InlineData("yellow gold", MetalColour.YellowGold)]
    [InlineData("White Gold", MetalColour.WhiteGold)]   // case-insensitive
    [InlineData("rose gold", MetalColour.RoseGold)]
    [InlineData("two-tone", MetalColour.TwoTone)]
    [InlineData("other", MetalColour.Other)]
    [InlineData("18k champagne", MetalColour.Unknown)]  // unrecognised → safe default
    [InlineData("", MetalColour.Unknown)]
    [InlineData(null, MetalColour.Unknown)]
    public void Maps_PlannerLabel_ToHueFamily(string? label, MetalColour expected) =>
        Assert.Equal(expected, MetalColourResolver.FromPlannerLabel(label));
}
