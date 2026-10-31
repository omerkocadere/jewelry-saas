using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Users.ChangePassword;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Users;

/// <summary>
/// A signed-in account changes its own password by naming the current one. The change rotates the security stamp, so
/// every session the account holds — this device's and any other — fails its next three-minute check; it is no login,
/// so the session version stays where it is and no session reads as taken over. A wrong current password changes
/// nothing and is refused on that field, as a 400: a 401 would read to the SPA as a session that ended.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class PasswordChangeTests(SqlServerFixture fixture)
{
    private const string NewPassword = "yeni-sifre-42";

    private static ChangePasswordCommandHandler Handler(IServiceProvider services) =>
        new(
            services.GetRequiredService<ICurrentUser>(),
            services.GetRequiredService<IUserManager>(),
            new FakeLocalizer()
        );

    private static bool Opens(ApplicationUser stored, string password) =>
        new PasswordHasher<ApplicationUser>().VerifyHashedPassword(stored, stored.PasswordHash!, password)
        != PasswordVerificationResult.Failed;

    [RequiresDockerFact]
    public async Task The_new_password_replaces_the_old_and_every_session_ends_at_its_next_check()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var user = await IdentityHost.AccountAsync(fixture, tenant, Roles.StoreStaff);
        var session = IdentityHost.SessionOf(user, Roles.StoreStaff);
        await using var host = new IdentityHost(fixture);

        await using (var request = host.Request(DataScope.Tenant(tenant), session))
        {
            var changed = await Handler(request.ServiceProvider)
                .Handle(new ChangePasswordCommand(IdentityHost.Password, NewPassword), default);

            Assert.True(changed.IsSuccess, changed.IsFailure ? changed.Error.Code : null);
        }

        var stored = await IdentityHost.StoredAsync(fixture, user.Id);
        Assert.True(Opens(stored, NewPassword));
        Assert.False(Opens(stored, IdentityHost.Password));
        Assert.NotEqual(user.SecurityStamp, stored.SecurityStamp);
        Assert.Equal(user.SessionVersion, stored.SessionVersion);
        Assert.Empty(host.SignIns.SignedIn);

        // Any cookie the account held — the one that asked, or one on another device — carries the old stamp.
        await using var check = host.Request(scope: null);
        var verdict = await IdentityHost.CheckCookieAsync(check, session);
        Assert.Null(verdict.Principal);
        Assert.False(verdict.HttpContext.Response.Headers.ContainsKey("X-Session-Takeover"));
    }

    [RequiresDockerFact]
    public async Task A_wrong_current_password_is_refused_on_its_field_and_changes_nothing()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var user = await IdentityHost.AccountAsync(fixture, tenant, Roles.TenantAdmin);
        var session = IdentityHost.SessionOf(user, Roles.TenantAdmin);
        await using var host = new IdentityHost(fixture);

        await using (var request = host.Request(DataScope.Tenant(tenant), session))
        {
            var refused = await Handler(request.ServiceProvider)
                .Handle(new ChangePasswordCommand("bu-degil", NewPassword), default);

            Assert.True(refused.IsFailure);
            Assert.Equal(ErrorType.Validation, refused.Error.Type);
            Assert.NotNull(refused.Error.ValidationErrors);
            var field = Assert.Single(refused.Error.ValidationErrors);
            Assert.Equal(nameof(ChangePasswordCommand.CurrentPassword), field.Key);
            Assert.Equal([UserErrors.CurrentPasswordIncorrect.DeveloperMessage], field.Value);
        }

        var stored = await IdentityHost.StoredAsync(fixture, user.Id);
        Assert.True(Opens(stored, IdentityHost.Password));
        Assert.False(Opens(stored, NewPassword));
        Assert.Equal(user.SecurityStamp, stored.SecurityStamp);
        // Nor does a wrong guess count towards the lockout: the endpoint's own rate limit is all that slows a stolen
        // session guessing the password it does not know.
        Assert.Equal(0, stored.AccessFailedCount);

        await using var check = host.Request(scope: null);
        Assert.NotNull((await IdentityHost.CheckCookieAsync(check, session)).Principal);
    }

    /// <summary>A SuperAdmin's request runs on the platform, where its own account lives.</summary>
    [RequiresDockerFact]
    public async Task A_SuperAdmin_changes_their_own_password_from_the_platform()
    {
        var admin = await IdentityHost.AccountAsync(fixture, tenant: null, Roles.SuperAdmin);
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.Platform, IdentityHost.SessionOf(admin, Roles.SuperAdmin));

        var changed = await Handler(request.ServiceProvider)
            .Handle(new ChangePasswordCommand(IdentityHost.Password, NewPassword), default);

        Assert.True(changed.IsSuccess, changed.IsFailure ? changed.Error.Code : null);
        Assert.True(Opens(await IdentityHost.StoredAsync(fixture, admin.Id), NewPassword));
    }
}
