using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>
/// The channel table is the single source of truth for the credit charge. Every channel renders a 2K master
/// for 1.0 credit, so these tests lock the flat price, the flat tier, and the four distinct shapes.
/// </summary>
public class AiStudioChannelsTests
{
    [Theory]
    [InlineData(AiStudioChannel.InstagramFeed)]
    [InlineData(AiStudioChannel.StoryReels)]
    [InlineData(AiStudioChannel.Square)]
    [InlineData(AiStudioChannel.Website)]
    public void EveryChannel_Costs_OneCredit_AtTheSameTier(AiStudioChannel channel)
    {
        Assert.Equal(1.0m, AiStudioChannels.CreditCost(channel));
        Assert.Equal(AiImageTier.Premium, AiStudioChannels.Tier(channel));
    }

    [Fact]
    public void UpscaleCreditCost_IsOneCredit()
    {
        Assert.Equal(1.0m, AiStudioChannels.UpscaleCreditCost);
    }

    [Fact]
    public void All_ExposesEveryChannel_OrderedByEnum()
    {
        var channels = AiStudioChannels.All.Select(d => d.Channel).ToArray();

        Assert.Equal(Enum.GetValues<AiStudioChannel>(), channels);
    }

    [Fact]
    public void EveryChannel_HasADistinctShape()
    {
        // Two channels with the same aspect differ in nothing the jeweler can see, so they would be two tiles
        // producing one image. Every channel now renders the same 2K master at the same price, which makes the
        // shape the only thing separating them.
        var aspects = AiStudioChannels.All.Select(d => (double)d.Width / d.Height).ToArray();

        Assert.Equal(aspects.Length, aspects.Distinct().Count());
    }

    [Fact]
    public void Definition_UnknownChannel_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AiStudioChannels.Definition((AiStudioChannel)999));
    }
}
