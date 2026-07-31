using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>
/// The channel table is the single source of truth for the credit charge (spec §13: Social = 1.0, Premium
/// (2K) = 1.5, Upscale = 1.0). Locking the exact decimals here guards against a silent pricing drift and
/// proves the charge is a plain decimal credit — no internal "unit" conversion.
/// </summary>
public class AiStudioChannelsTests
{
    [Theory]
    [InlineData(AiStudioChannel.InstagramFeed)]
    [InlineData(AiStudioChannel.StoryReels)]
    [InlineData(AiStudioChannel.Square)]
    [InlineData(AiStudioChannel.Website)]
    public void SocialChannels_Cost_OneCredit(AiStudioChannel channel)
    {
        Assert.Equal(1.0m, AiStudioChannels.CreditCost(channel));
        Assert.Equal(AiImageTier.Social, AiStudioChannels.Tier(channel));
    }

    [Theory]
    [InlineData(AiStudioChannel.Ecommerce)]
    [InlineData(AiStudioChannel.Magazine)]
    public void PremiumChannels_Cost_OneAndAHalfCredits(AiStudioChannel channel)
    {
        Assert.Equal(1.5m, AiStudioChannels.CreditCost(channel));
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
    public void Definition_UnknownChannel_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AiStudioChannels.Definition((AiStudioChannel)999));
    }
}
