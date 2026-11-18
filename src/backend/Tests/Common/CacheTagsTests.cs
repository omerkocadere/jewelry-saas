using KuyumSmart.Application.Common;

namespace KuyumSmart.Tests.Common;

/// <summary>What the SuperAdmin cache screen is told about each tag.</summary>
public class CacheTagsTests
{
    /// <summary>
    /// A tag only a manual cache writes under is still a tenant's: the commands that clear it prefix it with the
    /// tenant, so the screen must offer it per tenant — a bare clear would reach none of its entries.
    /// </summary>
    [Fact]
    public void ATagOnlyAManualCacheWrites_IsTenantScoped()
    {
        var scoped = CacheTags.GetRegisteredTags().ToDictionary(tag => tag.Tag, tag => tag.IsTenantScoped);

        Assert.True(scoped[CacheTags.PriceScreens]);
        Assert.True(scoped[CacheTags.Stores]);
    }

    /// <summary>Tags written and cleared bare stay global.</summary>
    [Fact]
    public void AGlobalTag_StaysGlobal()
    {
        var scoped = CacheTags.GetRegisteredTags().ToDictionary(tag => tag.Tag, tag => tag.IsTenantScoped);

        Assert.False(scoped[CacheTags.Tenants]);
        Assert.False(scoped[CacheTags.SubscriptionStatus]);
        Assert.False(scoped[CacheTags.GoldCoins]);
    }
}
