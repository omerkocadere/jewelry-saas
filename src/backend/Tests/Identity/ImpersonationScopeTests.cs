using System.Security.Claims;
using KuyumSmart.Application.Admin.Impersonate;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Users.GetProfile;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Tests.TestSupport;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Identity;

/// <summary>
/// An impersonation crosses scopes twice: it starts on the platform, where the SuperAdmin stands, and becomes the
/// target's shop; it ends in that shop and comes back to the platform. Each step reads the account it needs from
/// where that account lives, and the banner names the SuperAdmin throughout.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class ImpersonationScopeTests(SqlServerFixture fixture)
{
    [RequiresDockerFact]
    public async Task Impersonation_start_finds_the_target_from_platform()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var admin = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin, "Ada", "Lovelace");
        var target = await IdentityHost.AccountAsync(fixture, shop, Roles.TenantAdmin);
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.Platform, IdentityHost.SessionOf(admin, Roles.SuperAdmin));

        var started = await Start(request.ServiceProvider).Handle(new ImpersonateUserCommand(target.Id), default);

        Assert.True(started.IsSuccess, started.IsFailure ? started.Error.Code : null);
        var session = Assert.Single(host.SignIns.SignedIn);
        Assert.Equal(target.Id, session.GetUserId());
        Assert.Equal(shop, session.GetTenantId());
        Assert.Equal(admin.Id, session.GetImpersonatorId());
        Assert.False(session.IsSuperAdmin());
    }

    [RequiresDockerFact]
    public async Task Impersonation_start_refuses_a_deleted_target()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var admin = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin);
        var leaver = await IdentityHost.AccountAsync(fixture, shop, Roles.TenantAdmin, deleted: true);
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.Platform, IdentityHost.SessionOf(admin, Roles.SuperAdmin));

        var refused = await Start(request.ServiceProvider).Handle(new ImpersonateUserCommand(leaver.Id), default);

        Assert.Equal(ImpersonationErrors.UserNotFound, refused.Error);
        Assert.Empty(host.SignIns.SignedIn);
    }

    /// <summary>
    /// The exit runs in the target's shop, which cannot see the SuperAdmin's account; the session it signs in is the
    /// SuperAdmin's own, with no shop, and a new session version of its own.
    /// </summary>
    [RequiresDockerFact]
    public async Task Exit_returns_the_SuperAdmin_session()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var admin = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin);
        var target = await IdentityHost.AccountAsync(fixture, shop, Roles.TenantAdmin);
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(
            DataScope.Shop(shop),
            IdentityHost.SessionOf(target, Roles.TenantAdmin, impersonatorId: admin.Id)
        );

        var exited = await new ExitImpersonationCommandHandler(
            request.ServiceProvider.GetRequiredService<ICurrentUser>(),
            request.ServiceProvider.GetRequiredService<IUserAuthService>()
        ).Handle(new ExitImpersonationCommand(), default);

        Assert.True(exited.IsSuccess, exited.IsFailure ? exited.Error.Code : null);
        var session = Assert.Single(host.SignIns.SignedIn);
        Assert.Equal(admin.Id, session.GetUserId());
        Assert.Null(session.GetTenantId());
        Assert.Null(session.GetImpersonatorId());
        Assert.True(session.IsSuperAdmin());
        var stored = await IdentityHost.StoredAsync(fixture, admin.Id);
        Assert.Equal(admin.SessionVersion + 1, stored.SessionVersion);
        Assert.Equal(stored.SessionVersion, session.GetSessionVersion());
    }

    [RequiresDockerFact]
    public async Task The_banner_names_the_impersonator()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var admin = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin, "Ada", "Lovelace");
        var target = await IdentityHost.AccountAsync(fixture, shop, Roles.TenantAdmin);
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(
            DataScope.Shop(shop),
            IdentityHost.SessionOf(target, Roles.TenantAdmin, impersonatorId: admin.Id)
        );
        var services = request.ServiceProvider;

        var profile = await new GetUserProfileQueryHandler(
            services.GetRequiredService<ICurrentUser>(),
            services.GetRequiredService<IApplicationDbContext>(),
            services.GetRequiredService<IUserManager>(),
            services.GetRequiredService<ISubscriptionStatusService>(),
            services.GetRequiredService<IIdentityDirectory>()
        ).Handle(new GetUserProfileQuery(), default);

        Assert.True(profile.IsSuccess, profile.IsFailure ? profile.Error.Code : null);
        Assert.Equal(target.Id, profile.Value.Id);
        Assert.True(profile.Value.IsImpersonating);
        Assert.Equal("Ada Lovelace", profile.Value.ImpersonatorName);
    }

    /// <summary>
    /// The three-minute re-check of an impersonated cookie: the target has since signed in on their own device, so the
    /// session version no longer matches, and the session is the SuperAdmin's to keep all the same — still in the
    /// target's shop, still naming the SuperAdmin.
    /// </summary>
    [RequiresDockerFact]
    public async Task An_impersonated_session_survives_the_security_stamp_check()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var admin = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin);
        var target = await IdentityHost.AccountAsync(fixture, shop, Roles.TenantAdmin);
        var cookie = IdentityHost.SessionOf(target, Roles.TenantAdmin, impersonatorId: admin.Id);
        await using (var db = fixture.CreateContext(FakeCurrentUser.OnTenant(shop)))
            await db
                .Users.Where(u => u.Id == target.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(u => u.SessionVersion, target.SessionVersion + 1));
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(scope: null);

        var check = new CookieValidatePrincipalContext(
            request.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext!,
            new AuthenticationScheme(IdentityConstants.ApplicationScheme, null, typeof(CookieAuthenticationHandler)),
            new CookieAuthenticationOptions(),
            new AuthenticationTicket(cookie, new AuthenticationProperties(), IdentityConstants.ApplicationScheme)
        );
        await request.ServiceProvider.GetRequiredService<ISecurityStampValidator>().ValidateAsync(check);

        var kept = Assert.IsType<ClaimsPrincipal>(check.Principal);
        Assert.Equal(target.Id, kept.GetUserId());
        Assert.Equal(shop, kept.GetTenantId());
        Assert.Equal(admin.Id, kept.GetImpersonatorId());
    }

    private static ImpersonateUserCommandHandler Start(IServiceProvider services) =>
        new(
            services.GetRequiredService<ICurrentUser>(),
            services.GetRequiredService<IUserManager>(),
            services.GetRequiredService<IUserAuthService>()
        );
}
