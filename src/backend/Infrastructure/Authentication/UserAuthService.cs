using System.Security.Claims;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Telemetry;
using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Authentication;

/// <summary>
/// Handles session-based authentication: login, impersonation cookie setup, and session restore.
/// Owns <see cref="SignInManager{TUser}"/> and <see cref="IUserClaimsPrincipalFactory{TUser}"/> —
/// the only consumers of these dependencies in the auth layer.
/// </summary>
/// <remarks>
/// <para><b>Each step reads an account where it lives.</b> A login has no shop yet, and an impersonation ends inside
/// the shop the SuperAdmin is no row of, so both find their account through <see cref="IdentityDirectory"/>, across
/// shops. What a sign-in then writes to the account (the lockout count, the session version) is written in the
/// account's own scope: its shop's, or the platform's for an account without one. An impersonation starts on the
/// platform, where the SuperAdmin stands, and reads its target there.</para>
/// </remarks>
internal sealed partial class UserAuthService(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IUserClaimsPrincipalFactory<ApplicationUser> claimsPrincipalFactory,
    ApplicationDbContext dbContext,
    IdentityDirectory directory,
    IDataScopeRunner scopes,
    ILogger<UserAuthService> logger
) : IUserAuthService
{
    // Pre-computed once at class load time. Used to equalize response time on the "email not
    // found" path to prevent timing-based user enumeration.
    private static readonly string s_dummyHash = new PasswordHasher<ApplicationUser>().HashPassword(
        new ApplicationUser(),
        "dummy-sentinel-ks-v1"
    );

    public async Task<Result> LoginAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        // Step 1: Find the account in whichever shop it is: the request is anonymous, so it has none.
        // SoftDelete stays on — soft-deleted users cannot authenticate.
        // Uses NormalizedUserName (UserNameIndex = UNIQUE) rather than NormalizedEmail
        // (EmailIndex = non-unique) — consistent with IdentityDirectory.IsEmailTakenAsync. In this
        // system UserName == Email so NormalizeName and NormalizeEmail produce identical output, but
        // hitting the unique index is more correct.
        var user = await directory.FindForSignInAsync(userManager.NormalizeName(email), cancellationToken);

        if (user is null)
        {
            // Equalize response time with the "user found, wrong password" path to prevent
            // timing-based user enumeration. Without this, a missing account returns in ~1ms
            // (DB lookup only) while a bad password takes ~100ms (PBKDF2 hash work).
            _ = userManager.PasswordHasher.VerifyHashedPassword(new ApplicationUser(), s_dummyHash, password);
            LogLoginFailedUserNotFound(LogCodes.LoginFail, email);
            return Result.Failure(UserErrors.InvalidCredentials);
        }

        return await InOwnScopeAsync(user, services => SignInAsync(services, user, password, cancellationToken));
    }

    public async Task<Result> SignInAsImpersonatedUserAsync(
        int userId,
        int impersonatorId,
        CancellationToken cancellationToken = default
    )
    {
        // The SuperAdmin's request is the platform's, and the target is in some shop: read across shops.
        // SoftDelete stays on — impersonating a deleted user must be prevented.
        // userManager.FindByIdAsync() does not accept a CancellationToken, so dbContext is used
        // directly to honour request cancellation.
        var user = await dbContext.Users.AcrossShops().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
            return Result.Failure(ImpersonationErrors.UserNotFound);

        // Build full ClaimsPrincipal via Identity's factory (includes roles, security stamp, etc.)
        var principal = await claimsPrincipalFactory.CreateAsync(user);

        // Embed impersonator_id claim so ExitImpersonationCommand can restore the SuperAdmin session
        if (principal.Identity is not ClaimsIdentity identity)
            return Result.Failure(ImpersonationErrors.PrincipalCreationFailed);

        identity.AddClaim(new Claim(ClaimsPrincipalExtensions.ImpersonatorIdClaimType, impersonatorId.ToString()));

        // Session cookie (IsPersistent = false) — impersonation ends on browser close
        await signInManager.Context.SignInAsync(
            IdentityConstants.ApplicationScheme,
            principal,
            new AuthenticationProperties { IsPersistent = false }
        );

        LogImpersonationStarted(LogCodes.ImpersonateStart, impersonatorId, userId);
        return Result.Success();
    }

    public async Task<Result> SignInWithIdAsync(
        int userId,
        bool isPersistent,
        CancellationToken cancellationToken = default
    )
    {
        // The request is the impersonated shop's, and the SuperAdmin is no row of it: the directory
        // finds the platform account. SoftDelete stays on.
        var user = await directory.FindPlatformUserAsync(userId, cancellationToken);
        if (user is null)
            return Result.Failure(ImpersonationErrors.UserNotFound);

        await InOwnScopeAsync(user, services => StartSessionAsync(services, user, isPersistent, cancellationToken));
        LogImpersonationExited(LogCodes.ImpersonateEnd, userId);
        return Result.Success();
    }

    /// <summary>Runs <paramref name="work"/> where the account's own rows are: its shop, or the platform.</summary>
    private Task<T> InOwnScopeAsync<T>(ApplicationUser user, Func<IServiceProvider, Task<T>> work) =>
        user.TenantId is { } shop ? scopes.InShopAsync(shop, work) : scopes.InPlatformAsync(work);

    /// <inheritdoc cref="InOwnScopeAsync{T}"/>
    private Task InOwnScopeAsync(ApplicationUser user, Func<IServiceProvider, Task> work) =>
        user.TenantId is { } shop ? scopes.InShopAsync(shop, work) : scopes.InPlatformAsync(work);

    /// <summary>Steps 2 to 4 of the login, in the account's own scope.</summary>
    private async Task<Result> SignInAsync(
        IServiceProvider services,
        ApplicationUser user,
        string password,
        CancellationToken cancellationToken
    )
    {
        // Tracked here, before Identity looks the user up again while saving: its own lookups then resolve
        // to this instance, and the lockout state CheckPasswordSignInAsync may save is this one's.
        services.GetRequiredService<ApplicationDbContext>().Users.Attach(user);

        // Step 2: Validate credentials without signing in yet.
        // CheckPasswordSignInAsync respects lockout; it does NOT set the auth cookie.
        var check = await services
            .GetRequiredService<SignInManager<ApplicationUser>>()
            .CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);

        if (check.IsLockedOut)
        {
            LogLoginLockedOut(LogCodes.LoginFail, user.Id);
            return Result.Failure(UserErrors.AccountLockedOut);
        }

        if (!check.Succeeded)
        {
            LogLoginFailedBadPassword(LogCodes.LoginFail, user.Id);
            return Result.Failure(UserErrors.InvalidCredentials);
        }

        // Steps 3 and 4: a new session version, then a persistent 7-day sliding cookie.
        await StartSessionAsync(services, user, isPersistent: true, cancellationToken);
        LogLoginSuccess(LogCodes.LoginOk, user.Id);
        KuyumSmartTelemetry.Metrics.UserLogins.Add(
            1,
            new KeyValuePair<string, object?>(KuyumSmartTelemetry.Tags.TenantId, user.TenantId)
        );
        return Result.Success();
    }

    /// <summary>
    /// Bumps the account's session version and signs it in with that version, through the account's own scope's
    /// services.
    /// </summary>
    private static async Task StartSessionAsync(
        IServiceProvider services,
        ApplicationUser user,
        bool isPersistent,
        CancellationToken cancellationToken
    )
    {
        // Atomically increment SessionVersion and retrieve the exact value written.
        // Uses provider-aware SQL (SQL Server: OUTPUT INSERTED, PostgreSQL: RETURNING) to
        // close the race window where two concurrent logins could both read the same
        // post-increment value and share the same cookie version (sv):
        //   T0: Login A increments → 6.  T1: Login B increments → 7.
        //   Without atomic return: A reloads 7, B reloads 7 → both cookies get sv=7, both survive.
        //   With atomic return:    A gets 6 returned, B gets 7 returned → unique sv per session.
        // On an impersonation's exit it also enforces the one-session-per-user invariant: without it,
        // the admin's pre-impersonation session and the exit session would carry the same sv value and
        // both pass SessionVersionStampValidator simultaneously.
        user.SessionVersion = await services
            .GetRequiredService<ApplicationDbContext>()
            .IncrementSessionVersionAsync(user.Id, cancellationToken);

        await services.GetRequiredService<SignInManager<ApplicationUser>>().SignInAsync(user, isPersistent);
    }

    [LoggerMessage(LogLevel.Information, "Login succeeded [{LogCode}] for UserId {UserId}.")]
    private partial void LogLoginSuccess(string logCode, int userId);

    [LoggerMessage(LogLevel.Warning, "Login failed [{LogCode}]: no account found for {Email}.")]
    private partial void LogLoginFailedUserNotFound(string logCode, string email);

    [LoggerMessage(LogLevel.Warning, "Login failed [{LogCode}]: bad password for UserId {UserId}.")]
    private partial void LogLoginFailedBadPassword(string logCode, int userId);

    [LoggerMessage(LogLevel.Warning, "Login failed [{LogCode}]: account locked out for UserId {UserId}.")]
    private partial void LogLoginLockedOut(string logCode, int userId);

    [LoggerMessage(
        LogLevel.Information,
        "Impersonation started [{LogCode}]: SuperAdmin {ImpersonatorId} → User {TargetUserId}."
    )]
    private partial void LogImpersonationStarted(string logCode, int impersonatorId, int targetUserId);

    [LoggerMessage(LogLevel.Information, "Impersonation exited [{LogCode}]: restored session for UserId {UserId}.")]
    private partial void LogImpersonationExited(string logCode, int userId);
}
