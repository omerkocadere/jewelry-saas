using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Identity;

/// <inheritdoc />
/// <remarks>
/// <para><b>Every read is the platform's.</b> Each runs in a platform scope of its own
/// (<see cref="IDataScopeRunner.InPlatformAsync{T}"/>), whatever the caller's, and reads <c>AcrossTenants()</c>. Soft
/// delete stays on, except in the two uniqueness checks, where a deleted account still holds its name.</para>
///
/// <para><b>Three members for <see cref="UserAuthService"/> alone</b>, off the interface because they hand back or
/// write the account itself rather than a fact about it. Two are lookups: the sign-in's, which has no tenant yet, and
/// the impersonator's own account when an impersonation ends inside the tenant. The account comes back detached. The
/// third is the one write a sign-in makes outside its request's scope, the new session version, so no sign-in opens a
/// scope of its own.</para>
/// </remarks>
internal sealed class IdentityDirectory(IDataScopeRunner scopes, ILookupNormalizer normalizer) : IIdentityDirectory
{
    /// <remarks>
    /// The app writes an account's e-mail as its user name too, so an e-mail is taken exactly when its user name is:
    /// the lookup reads <c>NormalizedUserName</c>, whose index is the unique one.
    /// </remarks>
    public Task<bool> IsEmailTakenAsync(string email, int? exceptUserId, CancellationToken ct) =>
        IsUserNameTakenAsync(email, exceptUserId, ct);

    public Task<bool> IsUserNameTakenAsync(string userName, int? exceptUserId, CancellationToken ct)
    {
        var normalized = normalizer.NormalizeName(userName);
        return scopes.InPlatformAsync(services =>
            Accounts(services)
                .WithDeleted()
                .AnyAsync(
                    u => u.NormalizedUserName == normalized && (exceptUserId == null || u.Id != exceptUserId.Value),
                    ct
                )
        );
    }

    public Task<string?> GetPlatformUserDisplayNameAsync(int userId, CancellationToken ct) =>
        scopes.InPlatformAsync(services =>
            PlatformAccounts(services)
                .Where(u => u.Id == userId)
                .Select(u => (u.FirstName + " " + u.LastName).Trim())
                .FirstOrDefaultAsync(ct)
        );

    /// <summary>The account that signs in with <paramref name="normalizedUserName"/>, in whichever tenant it is.</summary>
    /// <remarks>A deleted account is not found: it cannot sign in.</remarks>
    public Task<ApplicationUser?> FindForSignInAsync(string normalizedUserName, CancellationToken ct) =>
        scopes.InPlatformAsync(services =>
            Accounts(services).AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedUserName == normalizedUserName, ct)
        );

    /// <summary>The platform account (one with no tenant) with this id, or <c>null</c> for any other.</summary>
    /// <remarks>A deleted account is not found.</remarks>
    public Task<ApplicationUser?> FindPlatformUserAsync(int userId, CancellationToken ct) =>
        scopes.InPlatformAsync(services =>
            PlatformAccounts(services).AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
        );

    /// <summary>
    /// Bumps <paramref name="account"/>'s session version where its rows are, its tenant or the platform, and returns
    /// the new one.
    /// </summary>
    /// <remarks>
    /// The write is the account's, and no caller stands where it lives: a login is anonymous, and an impersonation's
    /// exit runs in the tenant the SuperAdmin is no row of.
    /// </remarks>
    public Task<long> IncrementSessionVersionAsync(ApplicationUser account, CancellationToken ct) =>
        account.TenantId is { } tenant
            ? scopes.InTenantAsync(tenant, services => IncrementAsync(services, account.Id, ct))
            : scopes.InPlatformAsync(services => IncrementAsync(services, account.Id, ct));

    private static Task<long> IncrementAsync(IServiceProvider services, int userId, CancellationToken ct) =>
        services.GetRequiredService<ApplicationDbContext>().IncrementSessionVersionAsync(userId, ct);

    private static IQueryable<ApplicationUser> Accounts(IServiceProvider services) =>
        services.GetRequiredService<ApplicationDbContext>().Users.AcrossTenants();

    /// <summary>The accounts with no tenant, said outright rather than left to the platform scope's own
    /// filter.</summary>
    private static IQueryable<ApplicationUser> PlatformAccounts(IServiceProvider services) =>
        Accounts(services).Where(u => u.TenantId == null);
}
