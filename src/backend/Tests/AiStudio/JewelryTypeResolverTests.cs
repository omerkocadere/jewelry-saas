using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Tests.AiStudio;

public class JewelryTypeResolverTests
{
    [Theory]
    [InlineData("ring", JewelryType.Ring)]
    [InlineData("Necklace", JewelryType.Necklace)] // case-insensitive
    [InlineData("earring", JewelryType.Earring)]
    [InlineData("bracelet", JewelryType.Bracelet)]
    [InlineData("set", JewelryType.Set)]
    [InlineData("brooch", JewelryType.Unknown)] // unrecognised → safe default
    [InlineData("3", JewelryType.Unknown)] // regression: Enum.TryParse would have returned Earring
    [InlineData("", JewelryType.Unknown)]
    [InlineData(null, JewelryType.Unknown)]
    public void Maps_PlannerLabel(string? label, JewelryType expected) =>
        Assert.Equal(expected, JewelryTypeResolver.FromPlannerLabel(label));
}
