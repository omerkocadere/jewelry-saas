using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.OrderTracking.Setup.SetDhlExport;
using KuyumSmart.Application.Users.Common;
using KuyumSmart.Application.Users.GetProfile;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The side menu's "Kargolar" row asks the signed-in profile whether the tenant's DHL switch is on, so the menu
/// needs no request of its own: on for the tenant whose plan holds the order panel and whose owner turned it on,
/// off for everyone else.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class DhlExportProfileTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 9, 0, 0, TimeSpan.Zero);

    private async Task TurnOnAsync(int tenant)
    {
        await using var write = fixture.CreateContext(FakeCurrentUser.OnTenant(tenant));
        var turned = await new SetDhlExportCommandHandler(write, new FixedTimeProvider(Now)).Handle(
            new SetDhlExportCommand(true),
            CancellationToken.None
        );
        Assert.True(turned.IsSuccess);
    }

    private async Task<UserProfileDto> ProfileOfAsync(
        int? tenant,
        string role,
        TenantModules modules = TenantModules.Core | TenantModules.OrderTracking
    )
    {
        var account = await IdentityHost.AccountAsync(fixture, tenant, role);
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(
            tenant is { } id ? DataScope.Tenant(id) : DataScope.Platform,
            IdentityHost.SessionOf(account, role)
        );
        var services = request.ServiceProvider;

        var profile = await new GetUserProfileQueryHandler(
            services.GetRequiredService<ICurrentUser>(),
            services.GetRequiredService<IApplicationDbContext>(),
            services.GetRequiredService<IUserManager>(),
            new FixedSubscription(AccessLevel.Full, modules: modules),
            services.GetRequiredService<IIdentityDirectory>()
        ).Handle(new GetUserProfileQuery(), default);

        Assert.True(profile.IsSuccess, profile.IsFailure ? profile.Error.Code : null);
        return profile.Value;
    }

    [RequiresDockerFact]
    public async Task The_profile_says_on_once_the_owner_turned_it_on()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        await TurnOnAsync(tenant);

        // Every tenant role is told, the counter's staff included: the page's endpoints are theirs.
        Assert.True((await ProfileOfAsync(tenant, Roles.TenantAdmin)).DhlExportOn);
        Assert.True((await ProfileOfAsync(tenant, Roles.StoreStaff)).DhlExportOn);
    }

    [RequiresDockerFact]
    public async Task The_profile_says_off_while_the_switch_was_never_touched()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);

        Assert.False((await ProfileOfAsync(tenant, Roles.TenantAdmin)).DhlExportOn);
    }

    [RequiresDockerFact]
    public async Task The_profile_says_off_when_the_plan_has_no_order_panel()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        await TurnOnAsync(tenant);

        Assert.False((await ProfileOfAsync(tenant, Roles.TenantAdmin, TenantModules.Core)).DhlExportOn);
    }

    [RequiresDockerFact]
    public async Task Another_tenants_switch_is_not_this_ones()
    {
        var other = await TenantSeed.TenantAsync(fixture);
        await TurnOnAsync(other);
        var tenant = await TenantSeed.TenantAsync(fixture);

        Assert.False((await ProfileOfAsync(tenant, Roles.TenantAdmin)).DhlExportOn);
    }

    [RequiresDockerFact]
    public async Task A_SuperAdmin_has_no_tenant_and_so_no_switch()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        await TurnOnAsync(tenant);

        Assert.False((await ProfileOfAsync(null, Roles.SuperAdmin)).DhlExportOn);
    }
}
