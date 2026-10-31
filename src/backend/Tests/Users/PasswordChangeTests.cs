using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Users.ChangePassword;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Tests.TestSupport;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Users;

/// <summary>
/// A signed-in account changes its own password by naming the current one. The change rotates the security stamp, so
/// every session the account holds — this device's and any other — fails its next three-minute check; it is no login,
/// so the session version stays where it is and no session reads as taken over. A wrong current password changes
/// nothing and is refused on that field, as a 400: a 401 would read to the SPA as a session that ended. Nobody changes
/// it on the owner's behalf: an impersonated session is refused.
/// </summary>
/// <remarks>
/// Each command goes through <c>ISender</c> and the app's own behaviours, as a request's does: the validator, the
/// tenant gate and the handler all have their say.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class PasswordChangeTests(SqlServerFixture fixture)
{
    private const string NewPassword = "yeni-sifre-42";

    private IdentityHost Host() => new(fixture, services => services.AddCommandPipeline());

    private static Task<Result> SendAsync(AsyncServiceScope request, string currentPassword) =>
        request.ServiceProvider.GetRequiredService<ISender>().Send(new ChangePasswordCommand(currentPassword, NewPassword));

    private static bool Opens(ApplicationUser stored, string password) =>
        new PasswordHasher<ApplicationUser>().VerifyHashedPassword(stored, stored.PasswordHash!, password)
        != PasswordVerificationResult.Failed;

    [RequiresDockerFact]
    public async Task The_new_password_replaces_the_old_and_every_session_ends_at_its_next_check()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var user = await IdentityHost.AccountAsync(fixture, tenant, Roles.StoreStaff);
        var session = IdentityHost.SessionOf(user, Roles.StoreStaff);
        await using var host = Host();

        await using (var request = host.Request(DataScope.Tenant(tenant), session))
        {
            var changed = await SendAsync(request, IdentityHost.Password);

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
        await using var host = Host();

        await using (var request = host.Request(DataScope.Tenant(tenant), session))
        {
            var refused = await SendAsync(request, "bu-degil");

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

    /// <summary>
    /// A SuperAdmin's request runs on the platform, where its own account lives, and has no tenant: the request must
    /// pass the tenant gate as well as the handler.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_SuperAdmin_changes_their_own_password_from_the_platform()
    {
        var admin = await IdentityHost.AccountAsync(fixture, tenant: null, Roles.SuperAdmin);
        await using var host = Host();
        await using var request = host.Request(DataScope.Platform, IdentityHost.SessionOf(admin, Roles.SuperAdmin));

        var changed = await SendAsync(request, IdentityHost.Password);

        Assert.True(changed.IsSuccess, changed.IsFailure ? changed.Error.Code : null);
        Assert.True(Opens(await IdentityHost.StoredAsync(fixture, admin.Id), NewPassword));
    }

    /// <summary>
    /// A password is its owner's secret, and the record would name the owner: a SuperAdmin acting as the user is
    /// refused even with the right current password, and nothing changes. Support resets it through the admin route.
    /// </summary>
    [RequiresDockerFact]
    public async Task An_impersonated_session_is_refused_and_changes_nothing()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var admin = await IdentityHost.AccountAsync(fixture, tenant: null, Roles.SuperAdmin);
        var user = await IdentityHost.AccountAsync(fixture, tenant, Roles.StoreStaff);
        await using var host = Host();

        await using (
            var request = host.Request(
                DataScope.Tenant(tenant),
                IdentityHost.SessionOf(user, Roles.StoreStaff, impersonatorId: admin.Id)
            )
        )
        {
            var refused = await SendAsync(request, IdentityHost.Password);

            Assert.Equal(UserErrors.ImpersonatedPasswordChange, refused.Error);
            Assert.Equal(ErrorType.Forbidden, refused.Error.Type);
        }

        var stored = await IdentityHost.StoredAsync(fixture, user.Id);
        Assert.True(Opens(stored, IdentityHost.Password));
        Assert.Equal(user.SecurityStamp, stored.SecurityStamp);
    }
}

/// <summary>
/// A security act is never gated by billing: a suspended tenant, or one down to the payment page, still changes its own
/// password, while its other writes stay closed.
/// </summary>
public class PasswordChangeSubscriptionGateTests
{
    [Theory]
    [InlineData(AccessLevel.ReadOnly)]
    [InlineData(AccessLevel.PaymentOnly)]
    public async Task A_tenant_behind_on_payment_still_changes_its_own_password(AccessLevel level)
    {
        Assert.True(await SubscriptionGate.LetsThroughAsync("POST", "/api/Users/change-password", level));
        // The same tenant's other account writes stay closed: the exemption is this route's alone.
        Assert.False(await SubscriptionGate.LetsThroughAsync("POST", "/api/Users", level));
        Assert.False(await SubscriptionGate.LetsThroughAsync("POST", "/api/Users/7/reset-password", level));
    }

    /// <summary>
    /// The exemption is the one endpoint, exactly: its method and its whole path, in any casing. A longer name, a path
    /// under it, another method on it, or the same name under a user's id all stay closed.
    /// </summary>
    [Theory]
    [InlineData("POST", "/api/users/CHANGE-PASSWORD", true)]
    [InlineData("POST", "/api/Users/change-password-x", false)]
    [InlineData("POST", "/api/Users/change-passwords", false)]
    [InlineData("POST", "/api/Users/7/change-password", false)]
    [InlineData("POST", "/api/Users/change-password/reset-password", false)]
    [InlineData("PUT", "/api/Users/change-password", false)]
    [InlineData("DELETE", "/api/Users/change-password", false)]
    public async Task Only_the_password_change_itself_is_let_through(string method, string path, bool open)
    {
        Assert.Equal(open, await SubscriptionGate.LetsThroughAsync(method, path, AccessLevel.ReadOnly));
        Assert.Equal(open, await SubscriptionGate.LetsThroughAsync(method, path, AccessLevel.PaymentOnly));
    }
}
