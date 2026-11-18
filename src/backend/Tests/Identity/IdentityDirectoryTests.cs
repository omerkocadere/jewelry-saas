using System.Globalization;
using System.Security.Claims;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Identity;

/// <summary>
/// The few facts about accounts a tenant's request may learn from outside its tenant, and the sign-in lookup, which has
/// no tenant yet. Each is asked from a scope that cannot see the account itself, so an answer read through the caller's
/// own filter would be wrong.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class IdentityDirectoryTests(SqlServerFixture fixture)
{
    [RequiresDockerFact]
    public async Task An_email_used_in_another_tenant_is_taken()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var another = await TenantSeed.TenantAsync(fixture);
        var account = await IdentityHost.AccountAsync(fixture, tenant, Roles.StoreStaff);
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.Tenant(another));
        var directory = request.ServiceProvider.GetRequiredService<IIdentityDirectory>();

        Assert.True(await directory.IsEmailTakenAsync(account.Email!.ToUpperInvariant(), null, default));
        Assert.True(await directory.IsUserNameTakenAsync(account.UserName!, null, default));
    }

    /// <summary>A deleted account keeps its e-mail: the next person to ask for it would sign in as a leaver.</summary>
    [RequiresDockerFact]
    public async Task An_email_of_a_deleted_account_is_taken()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var another = await TenantSeed.TenantAsync(fixture);
        var leaver = await IdentityHost.AccountAsync(fixture, tenant, Roles.StoreStaff, deleted: true);
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.Tenant(another));

        var taken = await request
            .ServiceProvider.GetRequiredService<IIdentityDirectory>()
            .IsEmailTakenAsync(leaver.Email!, null, default);

        Assert.True(taken);
    }

    [RequiresDockerFact]
    public async Task The_users_own_email_is_not_taken_for_them()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var account = await IdentityHost.AccountAsync(fixture, tenant, Roles.StoreStaff);
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.Tenant(tenant));
        var directory = request.ServiceProvider.GetRequiredService<IIdentityDirectory>();

        Assert.False(await directory.IsEmailTakenAsync(account.Email!, account.Id, default));
        Assert.True(await directory.IsEmailTakenAsync(account.Email!, account.Id + 1, default));
    }

    /// <summary>The impersonation banner's question: asked from the tenant being impersonated, which cannot see the
    /// SuperAdmin's account.</summary>
    [RequiresDockerFact]
    public async Task A_platform_users_name_is_found_from_a_tenant_scope()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var admin = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin, "Ada", "Lovelace");
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.Tenant(tenant));

        var name = await request
            .ServiceProvider.GetRequiredService<IIdentityDirectory>()
            .GetPlatformUserDisplayNameAsync(admin.Id, default);

        Assert.Equal("Ada Lovelace", name);
    }

    /// <summary>Asked from the account's own tenant, where it is plainly visible: a tenant account is still no platform one.</summary>
    [RequiresDockerFact]
    public async Task A_tenant_users_id_gives_no_platform_name()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var account = await IdentityHost.AccountAsync(fixture, tenant, Roles.TenantAdmin, "Grace", "Hopper");
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.Tenant(tenant));

        var name = await request
            .ServiceProvider.GetRequiredService<IIdentityDirectory>()
            .GetPlatformUserDisplayNameAsync(account.Id, default);

        Assert.Null(name);
    }

    /// <summary>
    /// Every method is a way out of the tenant, so the list is a decision: a new one fails here until this test names
    /// it.
    /// </summary>
    [Fact]
    public void IIdentityDirectory_has_exactly_its_three_methods()
    {
        var members = typeof(IIdentityDirectory).GetMembers().Select(m => m.ToString()).Order();

        Assert.Equal(
            [
                "System.Threading.Tasks.Task`1[System.Boolean] IsEmailTakenAsync(System.String, System.Nullable`1[System.Int32], System.Threading.CancellationToken)",
                "System.Threading.Tasks.Task`1[System.Boolean] IsUserNameTakenAsync(System.String, System.Nullable`1[System.Int32], System.Threading.CancellationToken)",
                "System.Threading.Tasks.Task`1[System.String] GetPlatformUserDisplayNameAsync(Int32, System.Threading.CancellationToken)",
            ],
            members
        );
    }

    /// <summary>
    /// A login has no tenant: the request is anonymous. It finds the account in whichever tenant it is, signs the
    /// session in as that tenant's, and a deleted account is not found at all.
    /// </summary>
    [RequiresDockerFact]
    public async Task Login_finds_a_tenant_user_and_keeps_soft_delete()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var account = await IdentityHost.AccountAsync(fixture, tenant, Roles.StoreStaff);
        var leaver = await IdentityHost.AccountAsync(fixture, tenant, Roles.StoreStaff, deleted: true);
        await using var host = new IdentityHost(fixture);

        await using (var request = host.Request(DataScope.None))
        {
            var login = await request
                .ServiceProvider.GetRequiredService<IUserAuthService>()
                .LoginAsync(account.Email!, IdentityHost.Password);
            Assert.True(login.IsSuccess, login.IsFailure ? login.Error.Code : null);
        }

        var session = Assert.Single(host.SignIns.SignedIn);
        Assert.Equal(account.Id, session.GetUserId());
        Assert.Equal(tenant, session.GetTenantId());
        var stored = await IdentityHost.StoredAsync(fixture, account.Id);
        Assert.Equal(account.SessionVersion + 1, stored.SessionVersion);
        Assert.Equal(stored.SessionVersion, session.GetSessionVersion());

        await using (var request = host.Request(DataScope.None))
        {
            var refused = await request
                .ServiceProvider.GetRequiredService<IUserAuthService>()
                .LoginAsync(leaver.Email!, IdentityHost.Password);
            Assert.Equal(UserErrors.InvalidCredentials, refused.Error);
        }

        Assert.Single(host.SignIns.SignedIn);
    }

    /// <summary>
    /// The lockout count is the account's own row, saved by Identity on the instance the login found: a wrong password
    /// is counted, not lost and not thrown over.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_wrong_password_is_counted_against_the_account()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var account = await IdentityHost.AccountAsync(fixture, tenant, Roles.StoreStaff);
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.None);

        var refused = await request
            .ServiceProvider.GetRequiredService<IUserAuthService>()
            .LoginAsync(account.Email!, "not-the-password");

        Assert.Equal(UserErrors.InvalidCredentials, refused.Error);
        Assert.Equal(1, (await IdentityHost.StoredAsync(fixture, account.Id)).AccessFailedCount);
        Assert.Empty(host.SignIns.SignedIn);
    }

    /// <summary>
    /// A SuperAdmin has no tenant: the login finds the platform account, counts a wrong password against it, and signs
    /// the right one in with no tenant and a new session version of its own.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_platform_account_signs_in_and_its_wrong_password_is_counted()
    {
        var admin = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin);
        await using var host = new IdentityHost(fixture);

        await using (var request = host.Request(DataScope.None))
        {
            var refused = await request
                .ServiceProvider.GetRequiredService<IUserAuthService>()
                .LoginAsync(admin.Email!, "not-the-password");
            Assert.Equal(UserErrors.InvalidCredentials, refused.Error);
        }

        Assert.Equal(1, (await IdentityHost.StoredAsync(fixture, admin.Id)).AccessFailedCount);

        await using (var request = host.Request(DataScope.None))
        {
            var login = await request
                .ServiceProvider.GetRequiredService<IUserAuthService>()
                .LoginAsync(admin.Email!, IdentityHost.Password);
            Assert.True(login.IsSuccess, login.IsFailure ? login.Error.Code : null);
        }

        var session = Assert.Single(host.SignIns.SignedIn);
        Assert.Equal(admin.Id, session.GetUserId());
        Assert.Null(session.GetTenantId());
        Assert.True(session.IsSuperAdmin());
        var stored = await IdentityHost.StoredAsync(fixture, admin.Id);
        Assert.Equal(admin.SessionVersion + 1, stored.SessionVersion);
        Assert.Equal(stored.SessionVersion, session.GetSessionVersion());
        Assert.Equal(0, stored.AccessFailedCount);
    }
}
