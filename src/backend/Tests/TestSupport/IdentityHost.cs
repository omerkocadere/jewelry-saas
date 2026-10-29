using System.Globalization;
using System.Security.Claims;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// The app's own Identity, sign-in and user-management services over the fixture's database, for a test of an
/// identity path: it runs where the app runs it, in a request of a named data scope, as a named principal.
/// </summary>
/// <remarks>
/// A sign-in is caught by <see cref="SignIns"/> instead of being written as a cookie, so a test reads the principal
/// the session would carry.
/// </remarks>
internal sealed class IdentityHost : IAsyncDisposable
{
    /// <summary>The password every <see cref="AccountAsync"/> account signs in with.</summary>
    public const string Password = "kuyum-test-1";

    private readonly ServiceProvider _services;

    public IdentityHost(SqlServerFixture fixture)
    {
        _services = FixtureServices.Create(
            fixture,
            services =>
                services
                    .AddLocalization()
                    .AddIdentityServices(new HostingEnvironment { EnvironmentName = Environments.Development })
                    .AddAuthenticationServices()
                    .AddSingleton<ISubscriptionStatusService>(new FixedSubscription(AccessLevel.Full))
                    .AddSingleton<IAuthenticationService>(SignIns)
        );
    }

    /// <summary>Every principal a sign-in handed to the cookie, oldest first.</summary>
    public SignInRecorder SignIns { get; } = new();

    /// <summary>A request as <paramref name="principal"/> (anonymous when null), in <paramref name="scope"/>.</summary>
    /// <param name="scope">
    /// The scope <c>DataScopeMiddleware</c> would have set. Null leaves it unset, as it still is while the cookie is
    /// being checked.
    /// </param>
    public AsyncServiceScope Request(DataScope? scope, ClaimsPrincipal? principal = null)
    {
        var request = _services.CreateAsyncScope();
        if (scope is { } set)
            request.ServiceProvider.GetRequiredService<DataScopeHolder>().Set(set);

        request.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        {
            RequestServices = request.ServiceProvider,
            User = principal ?? new ClaimsPrincipal(new ClaimsIdentity()),
        };
        return request;
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    /// <summary>
    /// An account as the app writes one: its e-mail is its user name, it has <see cref="Password"/>, a security stamp,
    /// a session version and one role. <paramref name="shop"/> null is a platform account.
    /// </summary>
    public static async Task<ApplicationUser> AccountAsync(
        SqlServerFixture fixture,
        int? shop,
        string role,
        string firstName = "Test",
        string lastName = "User",
        bool deleted = false
    )
    {
        await using var db = fixture.CreateContext();
        var email = $"u{Guid.NewGuid():N}"[..16] + "@example.com";
        var user = new ApplicationUser
        {
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            FirstName = firstName,
            LastName = lastName,
            TenantId = shop,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            SessionVersion = 1,
            IsDeleted = deleted,
        };
        user.PasswordHash = new PasswordHasher<ApplicationUser>().HashPassword(user, Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var normalized = role.ToUpperInvariant();
        var identityRole = await db.Roles.FirstOrDefaultAsync(r => r.NormalizedName == normalized);
        if (identityRole is null)
        {
            identityRole = new IdentityRole<int> { Name = role, NormalizedName = normalized };
            db.Roles.Add(identityRole);
            await db.SaveChangesAsync();
        }

        db.UserRoles.Add(new IdentityUserRole<int> { UserId = user.Id, RoleId = identityRole.Id });
        await db.SaveChangesAsync();
        return user;
    }

    /// <summary>The account as it is stored now, whichever shop it is in and whether or not it was deleted.</summary>
    public static async Task<ApplicationUser> StoredAsync(SqlServerFixture fixture, int userId)
    {
        await using var db = fixture.CreateContext();
        return await db.Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == userId);
    }

    /// <summary>
    /// The principal a session of <paramref name="user"/> carries, as the claims factory writes it: their id, name,
    /// stamp, session version, shop and role — and, for an impersonation, the SuperAdmin acting as them.
    /// </summary>
    public static ClaimsPrincipal SessionOf(ApplicationUser user, string role, int? impersonatorId = null)
    {
        List<Claim> claims =
        [
            new(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
            new(ClaimTypes.Name, user.UserName!),
            new(new ClaimsIdentityOptions().SecurityStampClaimType, user.SecurityStamp!),
            new(
                ClaimsPrincipalExtensions.SessionVersionClaimType,
                user.SessionVersion.ToString(CultureInfo.InvariantCulture)
            ),
            new(ClaimTypes.Role, role),
        ];
        if (user.TenantId is { } shop)
            claims.Add(new(ClaimsPrincipalExtensions.TenantIdClaimType, shop.ToString(CultureInfo.InvariantCulture)));
        if (impersonatorId is { } impersonator)
            claims.Add(
                new(
                    ClaimsPrincipalExtensions.ImpersonatorIdClaimType,
                    impersonator.ToString(CultureInfo.InvariantCulture)
                )
            );

        return new ClaimsPrincipal(new ClaimsIdentity(claims, IdentityConstants.ApplicationScheme));
    }
}

/// <summary>Stands in for the cookie: keeps what a sign-in would have written, and signs nothing out.</summary>
internal sealed class SignInRecorder : IAuthenticationService
{
    private readonly List<ClaimsPrincipal> _signedIn = [];

    /// <summary>Every principal signed in, oldest first.</summary>
    public IReadOnlyList<ClaimsPrincipal> SignedIn => _signedIn;

    public Task SignInAsync(
        HttpContext context,
        string? scheme,
        ClaimsPrincipal principal,
        AuthenticationProperties? properties
    )
    {
        _signedIn.Add(principal);
        return Task.CompletedTask;
    }

    public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
        Task.CompletedTask;

    public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
        Task.FromResult(AuthenticateResult.NoResult());

    public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
        Task.CompletedTask;

    public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
        Task.CompletedTask;
}
