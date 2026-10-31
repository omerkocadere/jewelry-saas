using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// The StoreStaff account the SQL tests read as, when the answer depends on which drawers are theirs.
/// </summary>
/// <remarks>
/// <para><b>A real row, because the rule is a join.</b> A seller reaches a drawer through
/// <c>VaultUser</c>, which carries a foreign key to the user — so the session's id has to name an
/// account that exists, or the assignment cannot be written at all.</para>
///
/// <para>Created on first use and kept: the tests on the shared container clear the tables they read,
/// and none of them reads users.</para>
/// </remarks>
internal static class CounterSeller
{
    /// <summary>
    /// Finds or creates the account on <see cref="FakeCurrentUser.DefaultTenant"/>, whose row the fixture holds, and
    /// returns a session as it.
    /// </summary>
    public static async Task<FakeCurrentUser> EnsureAsync(ApplicationDbContext db)
    {
        var account = await db.Users.FirstOrDefaultAsync(u => u.NormalizedUserName == "TEZGAH");

        if (account is null)
        {
            account = new ApplicationUser
            {
                UserName = "tezgah",
                NormalizedUserName = "TEZGAH",
                Email = "tezgah@example.com",
                NormalizedEmail = "TEZGAH@EXAMPLE.COM",
                TenantId = FakeCurrentUser.DefaultTenant,
            };
            db.Users.Add(account);
            await db.SaveChangesAsync();
        }

        return new FakeCurrentUser { Role = AppRoles.StoreStaff, UserId = account.Id };
    }
}
