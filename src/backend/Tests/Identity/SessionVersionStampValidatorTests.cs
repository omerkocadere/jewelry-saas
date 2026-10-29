using System.Globalization;
using System.Security.Claims;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Infrastructure.Tenancy;
using KuyumSmart.Tests.TestSupport;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;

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
        var shop = await ShopSeed.ShopAsync(fixture);
        var user = await SignedUpAsync(shop, sessionVersion: 3);
        await using var services = Services();
        await using var request = services.CreateAsyncScope();

        var check = Check(request.ServiceProvider, Cookie(user, shop, sessionVersion: 3));
        await request.ServiceProvider.GetRequiredService<ISecurityStampValidator>().ValidateAsync(check);

        Assert.Equal(
            user.Id.ToString(CultureInfo.InvariantCulture),
            check.Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
        );
        Assert.True(check.ShouldRenew, "The principal was not refreshed from the user found.");

        // Neither set nor read: the pipeline's DataScopeMiddleware can still set it.
        request.ServiceProvider.GetRequiredService<DataScopeHolder>().Set(DataScope.Shop(shop));
    }

    /// <summary>
    /// The lookup reads the shop the cookie's tenant claim names, so a cookie naming another shop finds no such
    /// user there and is rejected — a lookup in the platform scope would have found them.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_cookie_naming_another_shop_finds_no_user_there()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var another = await ShopSeed.ShopAsync(fixture);
        var user = await SignedUpAsync(shop, sessionVersion: 3);
        await using var services = Services();
        await using var request = services.CreateAsyncScope();

        var check = Check(request.ServiceProvider, Cookie(user, another, sessionVersion: 3));
        await request.ServiceProvider.GetRequiredService<ISecurityStampValidator>().ValidateAsync(check);

        Assert.Null(check.Principal);
        Assert.False(check.HttpContext.Response.Headers.ContainsKey("X-Session-Takeover"));
    }

    /// <summary>The check moved into a scope of its own; what it decides did not.</summary>
    [RequiresDockerFact]
    public async Task A_session_a_newer_login_displaced_is_rejected_as_a_takeover()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var user = await SignedUpAsync(shop, sessionVersion: 4);
        await using var services = Services();
        await using var request = services.CreateAsyncScope();

        var check = Check(request.ServiceProvider, Cookie(user, shop, sessionVersion: 3));
        await request.ServiceProvider.GetRequiredService<ISecurityStampValidator>().ValidateAsync(check);

        Assert.Null(check.Principal);
        Assert.Equal("true", check.HttpContext.Response.Headers["X-Session-Takeover"]);
    }

    /// <summary>A shop user with a stamp and a session version, as a login leaves one.</summary>
    private async Task<ApplicationUser> SignedUpAsync(int shop, long sessionVersion)
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(shop));
        var name = $"u{Guid.NewGuid():N}"[..16];
        var user = new ApplicationUser
        {
            UserName = name,
            NormalizedUserName = name.ToUpperInvariant(),
            Email = $"{name}@example.com",
            NormalizedEmail = $"{name}@EXAMPLE.COM".ToUpperInvariant(),
            TenantId = shop,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            SessionVersion = sessionVersion,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    /// <summary>The app's own Identity registration, over the fixture's database.</summary>
    private ServiceProvider Services() =>
        FixtureServices.Create(
            fixture,
            services =>
                services
                    .AddLocalization()
                    .AddIdentityServices(new HostingEnvironment { EnvironmentName = Environments.Development })
        );

    /// <summary>The cookie's principal, as the claims factory wrote it at login.</summary>
    private static ClaimsPrincipal Cookie(ApplicationUser user, int shop, long sessionVersion) =>
        new(
            new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
                    new Claim(ClaimTypes.Name, user.UserName!),
                    new Claim(new ClaimsIdentityOptions().SecurityStampClaimType, user.SecurityStamp!),
                    new Claim(ClaimsPrincipalExtensions.TenantIdClaimType, shop.ToString(CultureInfo.InvariantCulture)),
                    new Claim(
                        ClaimsPrincipalExtensions.SessionVersionClaimType,
                        sessionVersion.ToString(CultureInfo.InvariantCulture)
                    ),
                ],
                IdentityConstants.ApplicationScheme
            )
        );

    /// <summary>The cookie handler's question, on a request that has no principal and no data scope yet.</summary>
    private static CookieValidatePrincipalContext Check(IServiceProvider requestServices, ClaimsPrincipal principal)
    {
        var http = new DefaultHttpContext { RequestServices = requestServices };
        requestServices.GetRequiredService<IHttpContextAccessor>().HttpContext = http;

        // No issue time: the validator checks every time rather than once the interval has passed.
        return new CookieValidatePrincipalContext(
            http,
            new AuthenticationScheme(IdentityConstants.ApplicationScheme, null, typeof(CookieAuthenticationHandler)),
            new CookieAuthenticationOptions(),
            new AuthenticationTicket(principal, new AuthenticationProperties(), IdentityConstants.ApplicationScheme)
        );
    }
}
