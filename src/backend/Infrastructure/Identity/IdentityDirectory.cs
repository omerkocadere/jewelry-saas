using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Identity;

/// <inheritdoc />
/// <remarks>
/// <para><b>Every read is the platform's.</b> Each runs in a platform scope of its own
/// (<see cref="IDataScopeRunner.InPlatformAsync{T}"/>), whatever the caller's, and reads <c>AcrossShops()</c>. Soft
/// delete stays on, except in the two uniqueness checks, where a deleted account still holds its name.</para>
///
/// <para><b>Two lookups for <see cref="UserAuthService"/> alone</b>, off the interface because they hand back the
/// account itself rather than a fact about it: the sign-in, which has no shop yet, and the impersonator's own account
/// when an impersonation ends inside the shop. The account comes back detached, for the sign-in to act on in the
/// account's own scope.</para>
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

    /// <summary>The account that signs in with <paramref name="normalizedUserName"/>, in whichever shop it is.</summary>
    /// <remarks>A deleted account is not found: it cannot sign in.</remarks>
    public Task<ApplicationUser?> FindForSignInAsync(string normalizedUserName, CancellationToken ct) =>
        scopes.InPlatformAsync(services =>
            Accounts(services).AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedUserName == normalizedUserName, ct)
        );

    /// <summary>The platform account (one with no shop) with this id, or <c>null</c> for any other.</summary>
    /// <remarks>A deleted account is not found.</remarks>
    public Task<ApplicationUser?> FindPlatformUserAsync(int userId, CancellationToken ct) =>
        scopes.InPlatformAsync(services =>
            PlatformAccounts(services).AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
        );

    private static IQueryable<ApplicationUser> Accounts(IServiceProvider services) =>
        services.GetRequiredService<ApplicationDbContext>().Users.AcrossShops();

    /// <summary>The accounts with no shop, said outright rather than left to the platform scope's own filter.</summary>
    private static IQueryable<ApplicationUser> PlatformAccounts(IServiceProvider services) =>
        Accounts(services).Where(u => u.TenantId == null);
}
