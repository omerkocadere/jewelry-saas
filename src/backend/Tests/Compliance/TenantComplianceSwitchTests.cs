using KuyumSmart.Application.Tenants.SetCompliance;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Compliance;

/// <summary>The platform's MASAK switch: a platform admin has no tenant, so the handler must name the one it changes.</summary>
[Collection(SqlServerCollection.Name)]
public class TenantComplianceSwitchTests(SqlServerFixture fixture)
{
    private async Task<int> TenantWithSettingsAsync()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        await using var db = fixture.CreateContext();
        db.TenantSettings.Add(new TenantSettings { TenantId = tenant });
        await db.SaveChangesAsync();
        return tenant;
    }

    private async Task<bool> IsOnAsync(int tenant)
    {
        await using var db = fixture.CreateContext();
        return await db
            .TenantSettings.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenant)
            .Select(s => s.ComplianceEnabled)
            .SingleAsync();
    }

    private async Task<Result> SetAsync(int tenant, bool enabled)
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        return await new SetTenantComplianceCommandHandler(db).Handle(
            new SetTenantComplianceCommand(tenant, enabled),
            CancellationToken.None
        );
    }

    [RequiresDockerFact]
    public async Task TurningOneTenantOff_LeavesTheOthersOn_AndOnTurnsItBack()
    {
        var tenant = await TenantWithSettingsAsync();
        var other = await TenantWithSettingsAsync();
        Assert.True(await IsOnAsync(tenant));

        Assert.True((await SetAsync(tenant, false)).IsSuccess);
        Assert.False(await IsOnAsync(tenant));
        Assert.True(await IsOnAsync(other));

        Assert.True((await SetAsync(tenant, true)).IsSuccess);
        Assert.True(await IsOnAsync(tenant));
    }

    [RequiresDockerFact]
    public async Task ATenantWithoutSettings_IsNotFound()
    {
        var result = await SetAsync(int.MaxValue, false);

        Assert.Equal(TenantErrors.NotFound.Code, result.Error.Code);
    }
}
