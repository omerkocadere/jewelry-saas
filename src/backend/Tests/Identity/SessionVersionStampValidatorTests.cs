using System.Globalization;
using System.Security.Claims;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.Common;
using KuyumSmart.Infrastructure.Tenancy;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Identity;

/// <summary>
/// The cookie's three-minute re-check runs inside authentication, before the request has a principal or a data
/// scope. It looks the user up in the scope of the principal it is checking, and leaves the request's own alone.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class SessionVersionStampValidatorTests(SqlServerFixture fixture)
{
    [RequiresDockerFact]
    public async Task The_security_stamp_check_finds_the_user_in_the_principals_own_scope()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var user = await IdentityHost.AccountAsync(fixture, tenant, Roles.StoreStaff);
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(scope: null);

        var check = await IdentityHost.CheckCookieAsync(request, IdentityHost.SessionOf(user, Roles.StoreStaff));

        Assert.Equal(
            user.Id.ToString(CultureInfo.InvariantCulture),
            check.Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
        );
        Assert.True(check.ShouldRenew, "The principal was not refreshed from the user found.");

        // Neither set nor read: the pipeline's DataScopeMiddleware can still set it.
        request.ServiceProvider.GetRequiredService<DataScopeHolder>().SetOnce(DataScope.Tenant(tenant));
    }

    /// <summary>
    /// The lookup reads the tenant the cookie's tenant claim names, so a cookie naming another tenant finds no such
    /// user there and is rejected — a lookup in the platform scope would have found them.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_cookie_naming_another_tenant_finds_no_user_there()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var another = await TenantSeed.TenantAsync(fixture);
        var user = await IdentityHost.AccountAsync(fixture, tenant, Roles.StoreStaff);
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(scope: null);

        var check = await IdentityHost.CheckCookieAsync(
            request,
            IdentityHost.SessionOf(user, Roles.StoreStaff, claimedTenant: another)
        );

        Assert.Null(check.Principal);
        Assert.False(check.HttpContext.Response.Headers.ContainsKey("X-Session-Takeover"));
    }

    /// <summary>
    /// An account with no tenant that is no SuperAdmin has no scope (<c>PrincipalScope</c>), here as in the request:
    /// the re-check finds no account for it and the cookie is rejected. A SuperAdmin's, the platform's, is still found.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_cookie_with_no_tenant_that_is_no_SuperAdmins_is_rejected()
    {
        var stray = await IdentityHost.AccountAsync(fixture, tenant: null, Roles.TenantAdmin);
        var admin = await IdentityHost.AccountAsync(fixture, tenant: null, Roles.SuperAdmin);
        await using var host = new IdentityHost(fixture);

        await using (var request = host.Request(scope: null))
        {
            var check = await IdentityHost.CheckCookieAsync(request, IdentityHost.SessionOf(stray, Roles.TenantAdmin));

            Assert.Null(check.Principal);
            Assert.False(check.HttpContext.Response.Headers.ContainsKey("X-Session-Takeover"));
        }

        await using (var request = host.Request(scope: null))
        {
            var check = await IdentityHost.CheckCookieAsync(request, IdentityHost.SessionOf(admin, Roles.SuperAdmin));

            Assert.Equal(
                admin.Id.ToString(CultureInfo.InvariantCulture),
                check.Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
            );
        }
    }

    /// <summary>The check moved into a scope of its own; what it decides did not.</summary>
    [RequiresDockerFact]
    public async Task A_session_a_newer_login_displaced_is_rejected_as_a_takeover()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var user = await IdentityHost.AccountAsync(fixture, tenant, Roles.StoreStaff);
        var cookie = IdentityHost.SessionOf(user, Roles.StoreStaff);
        await IdentityHost.SignedInElsewhereAsync(fixture, user);
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(scope: null);

        var check = await IdentityHost.CheckCookieAsync(request, cookie);

        Assert.Null(check.Principal);
        Assert.Equal("true", check.HttpContext.Response.Headers["X-Session-Takeover"]);
    }
}
