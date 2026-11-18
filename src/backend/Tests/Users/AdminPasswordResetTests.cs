using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Users.ResetPassword;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Tests.TestSupport;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Users;

/// <summary>
/// An admin resets other accounts' passwords, never their own. A self-reset asks for no current password, so a session
/// that is not its owner's — a counter PC left signed in — would take the tenant's most powerful account through it; the
/// owner changes their own from the profile, which does ask.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class AdminPasswordResetTests(SqlServerFixture fixture)
{
    private const string NewPassword = "yeni-sifre-42";

    private static Task<Result> ResetAsync(AsyncServiceScope request, int userId) =>
        request
            .ServiceProvider.GetRequiredService<ISender>()
            .Send(new ResetUserPasswordCommand(userId.ToString(System.Globalization.CultureInfo.InvariantCulture), NewPassword));

    private static bool Opens(ApplicationUser stored, string password) =>
        new PasswordHasher<ApplicationUser>().VerifyHashedPassword(stored, stored.PasswordHash!, password)
        != PasswordVerificationResult.Failed;

    [RequiresDockerFact]
    public async Task A_TenantAdmin_cannot_reset_their_own_password()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var admin = await IdentityHost.AccountAsync(fixture, tenant, Roles.TenantAdmin);
        await using var host = new IdentityHost(fixture, services => services.AddCommandPipeline());
        await using var request = host.Request(DataScope.Tenant(tenant), IdentityHost.SessionOf(admin, Roles.TenantAdmin));

        var refused = await ResetAsync(request, admin.Id);

        Assert.Equal(UserErrors.ResetOwnPassword, refused.Error);
        var stored = await IdentityHost.StoredAsync(fixture, admin.Id);
        Assert.True(Opens(stored, IdentityHost.Password));
        Assert.Equal(admin.SecurityStamp, stored.SecurityStamp);
    }

    [RequiresDockerFact]
    public async Task A_SuperAdmin_cannot_reset_their_own_password()
    {
        var admin = await IdentityHost.AccountAsync(fixture, tenant: null, Roles.SuperAdmin);
        await using var host = new IdentityHost(fixture, services => services.AddCommandPipeline());
        await using var request = host.Request(DataScope.Platform, IdentityHost.SessionOf(admin, Roles.SuperAdmin));

        var refused = await ResetAsync(request, admin.Id);

        Assert.Equal(UserErrors.ResetOwnPassword, refused.Error);
        Assert.True(Opens(await IdentityHost.StoredAsync(fixture, admin.Id), IdentityHost.Password));
    }

    [RequiresDockerFact]
    public async Task A_TenantAdmin_still_resets_a_colleagues_password()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var admin = await IdentityHost.AccountAsync(fixture, tenant, Roles.TenantAdmin);
        var colleague = await IdentityHost.AccountAsync(fixture, tenant, Roles.StoreStaff);
        await using var host = new IdentityHost(fixture, services => services.AddCommandPipeline());
        await using var request = host.Request(DataScope.Tenant(tenant), IdentityHost.SessionOf(admin, Roles.TenantAdmin));

        var reset = await ResetAsync(request, colleague.Id);

        Assert.True(reset.IsSuccess, reset.IsFailure ? reset.Error.Code : null);
        Assert.True(Opens(await IdentityHost.StoredAsync(fixture, colleague.Id), NewPassword));
    }
}
