using KuyumSmart.Application.Tenants.SetCompliance;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Compliance;

/// <summary>The platform's MASAK switch: a platform admin has no shop, so the handler must name the one it changes.</summary>
[Collection(SqlServerCollection.Name)]
public class TenantComplianceSwitchTests(SqlServerFixture fixture)
{
    private async Task<int> ShopWithSettingsAsync()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        await using var db = fixture.CreateContext();
        db.TenantSettings.Add(new TenantSettings { TenantId = shop });
        await db.SaveChangesAsync();
        return shop;
    }

    private async Task<bool> IsOnAsync(int shop)
    {
        await using var db = fixture.CreateContext();
        return await db
            .TenantSettings.IgnoreQueryFilters()
            .Where(s => s.TenantId == shop)
            .Select(s => s.ComplianceEnabled)
            .SingleAsync();
    }

    private async Task<Result> SetAsync(int shop, bool enabled)
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        return await new SetTenantComplianceCommandHandler(db).Handle(
            new SetTenantComplianceCommand(shop, enabled),
            CancellationToken.None
        );
    }

    [RequiresDockerFact]
    public async Task TurningOneShopOff_LeavesTheOthersOn_AndOnTurnsItBack()
    {
        var shop = await ShopWithSettingsAsync();
        var other = await ShopWithSettingsAsync();
        Assert.True(await IsOnAsync(shop));

        Assert.True((await SetAsync(shop, false)).IsSuccess);
        Assert.False(await IsOnAsync(shop));
        Assert.True(await IsOnAsync(other));

        Assert.True((await SetAsync(shop, true)).IsSuccess);
        Assert.True(await IsOnAsync(shop));
    }

    [RequiresDockerFact]
    public async Task AShopWithoutSettings_IsNotFound()
    {
        var result = await SetAsync(int.MaxValue, false);

        Assert.Equal(TenantErrors.NotFound.Code, result.Error.Code);
    }
}
