using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Who hears about a transfer: whoever works either drawer, the store behind a kasa, and the admins —
/// never the person who made it.
/// </summary>
/// <remarks>
/// Against a real server because the audience is one <c>UNION</c> of three reads — assignments, a
/// kasa's store and a role — and what matters is what the database returns for it: each person once,
/// and nobody from the branch next door.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultTransferAudienceTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    [RequiresDockerFact]
    public async Task TheAudience_IsEveryoneWhoWorksEitherEnd_AndTheAdmins_ButNeverTheActor()
    {
        await using var db = fixture.CreateContext();
        var created = new List<ApplicationUser>();

        try
        {
            if (!await db.Tenants.AnyAsync())
            {
                db.Tenants.Add(new Tenant { Name = "Goldman" });
                await db.SaveChangesAsync();
            }

            var avcilar = new Store { TenantId = Tenant, Name = "Avcılar" };
            var kadikoy = new Store { TenantId = Tenant, Name = "Kadıköy" };
            db.Stores.AddRange(avcilar, kadikoy);
            await db.SaveChangesAsync();

            ApplicationUser User(int? storeId)
            {
                var name = $"aud{Guid.NewGuid():N}"[..16];
                var user = new ApplicationUser
                {
                    UserName = name,
                    NormalizedUserName = name.ToUpperInvariant(),
                    Email = $"{name}@example.com",
                    NormalizedEmail = $"{name}@EXAMPLE.COM".ToUpperInvariant(),
                    TenantId = Tenant,
                    StoreId = storeId,
                };
                created.Add(user);
                return user;
            }

            var onTheDrawer = User(storeId: null);
            var actor = User(storeId: null);
            var inTheKasasStore = User(avcilar.Id);
            var admin = User(storeId: null);
            var nextBranch = User(kadikoy.Id);
            db.Users.AddRange(created);
            await db.SaveChangesAsync();

            var role = await db.Roles.FirstOrDefaultAsync(r => r.NormalizedName == "TENANTADMIN");
            if (role is null)
            {
                role = new IdentityRole<int> { Name = AppRoles.TenantAdmin, NormalizedName = "TENANTADMIN" };
                db.Roles.Add(role);
                await db.SaveChangesAsync();
            }

            db.UserRoles.Add(new IdentityUserRole<int> { UserId = admin.Id, RoleId = role.Id });

            // The source is an ordinary drawer, worked by whoever is assigned to it; the target is
            // Avcılar's kasa, worked by everyone standing in Avcılar.
            var drawer = Vault.OpenDrawer($"Vitrin {Guid.NewGuid():N}"[..20], avcilar.Id);
            drawer.AssignedUsers.Add(new VaultUser { UserId = onTheDrawer.Id });
            drawer.AssignedUsers.Add(new VaultUser { UserId = actor.Id });
            var kasa = Vault.OpenStoreDefault(avcilar, $"Kasa {Guid.NewGuid():N}"[..20]);
            db.Vaults.AddRange(drawer, kasa);
            await db.SaveChangesAsync();

            var recipients = await VaultTransferAudience.RecipientsAsync(
                db,
                new RoleQueries(db),
                drawer.Id,
                kasa.Id,
                actor.Id,
                CancellationToken.None
            );

            // Admins other tests left on the shared container are admins too; what this pins is that
            // ours is there, the branch next door is not, and nobody is named twice.
            Assert.Contains(onTheDrawer.Id, recipients);
            Assert.Contains(inTheKasasStore.Id, recipients);
            Assert.Contains(admin.Id, recipients);
            Assert.DoesNotContain(actor.Id, recipients);
            Assert.DoesNotContain(nextBranch.Id, recipients);
            Assert.Equal(recipients.Count, recipients.Distinct().Count());
        }
        finally
        {
            // A user standing in a store keeps it from being deleted, and the neighbours on this
            // container clear stores freely — so what this class added goes, users last.
            var ids = created.Where(u => u.Id != 0).Select(u => u.Id).ToList();
            await db.VaultUsers.IgnoreQueryFilters().Where(u => ids.Contains(u.UserId)).ExecuteDeleteAsync();
            await db.UserRoles.Where(r => ids.Contains(r.UserId)).ExecuteDeleteAsync();
            await db.Users.IgnoreQueryFilters().Where(u => ids.Contains(u.Id)).ExecuteDeleteAsync();
        }
    }

    /// <summary>
    /// The one member the audience reads, over the same context — the shape <c>UserManagerService</c>
    /// gives it. Everything else throws, so a test that starts leaning on another member says so.
    /// </summary>
    private sealed class RoleQueries(ApplicationDbContext db) : IUserManager
    {
        public IQueryable<int> GetUserIdsByRoleQueryable(string roleName) =>
            db
                .UserRoles.Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.NormalizedName })
                .Where(x => x.NormalizedName == roleName.ToUpperInvariant())
                .Select(x => x.UserId);

        public Task<IUser?> FindByEmailAsync(string email) => throw new NotSupportedException();

        public Task<IUser?> FindByIdAsync(int userId) => throw new NotSupportedException();

        public Task<Result<IUser>> CreateUserAsync(
            string email,
            string password,
            string firstName = "",
            string lastName = "",
            string? phoneNumber = null,
            int? tenantId = null,
            int? storeId = null
        ) => throw new NotSupportedException();

        public Task<Result> SetUserStoreAsync(IUser user, int? storeId) => throw new NotSupportedException();

        public Task<Result> DeleteUserAsync(int userId) => throw new NotSupportedException();

        public Task<Result> DeleteUserAsync(IUser user) => throw new NotSupportedException();

        public Task<Result> AddToRoleAsync(int userId, string role) => throw new NotSupportedException();

        public Task<Result> AddToRoleAsync(IUser user, string role) => throw new NotSupportedException();

        public Task<IList<string>> GetRolesAsync(int userId) => throw new NotSupportedException();

        public Task<Dictionary<int, IList<string>>> GetRolesForUsersBatchAsync(List<int> userIds) =>
            throw new NotSupportedException();

        public Task<List<int>> GetUserIdsByRoleAsync(string roleName, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<List<int>> GetTenantAdminsAndTargetStoreOfficersAsync(
            int targetStoreId,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task<bool> RoleExistsAsync(string role) => throw new NotSupportedException();

        public Task<Result> EnsureRoleExistsAsync(string role) => throw new NotSupportedException();

        public Task<Result<IUser>> UpdateUserProfileAsync(
            int userId,
            string firstName,
            string lastName,
            string? phoneNumber,
            string email,
            string? preferredLanguage = null
        ) => throw new NotSupportedException();

        public Task<Result<IUser>> UpdateUserProfileAsync(
            IUser user,
            string firstName,
            string lastName,
            string? phoneNumber,
            string email,
            string? preferredLanguage = null
        ) => throw new NotSupportedException();

        public Task<Result> AdminResetPasswordAsync(IUser user, string newPassword) =>
            throw new NotSupportedException();

        public Task<Result> UpdateUserRoleAsync(IUser user, string newRole) => throw new NotSupportedException();

        public Task<bool> IsLastTenantAdminAsync(int? tenantId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> IsEmailTakenAsync(
            string email,
            int? excludeUserId = null,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();
    }
}
