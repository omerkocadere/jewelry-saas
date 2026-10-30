using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// A drawer whose assignee has left can still be saved, and the leaver goes only when someone unticks
/// them — but nobody who has left is ever handed a drawer.
/// </summary>
/// <remarks>
/// Against a real server because the rule turns on the soft-delete filter: a leaver is invisible to
/// <c>Users</c>, and the edit form sends the whole staff list back on every save. Checking every id
/// in it refused the save of any drawer a departed seller had been on — renaming it included — with a
/// "user not found" the admin could do nothing about.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultAssignmentTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    [RequiresDockerFact]
    public async Task ALeaverOnTheDrawer_StaysUntilUnticked_AndNoLeaverIsEverAdded()
    {
        var created = new List<ApplicationUser>();
        int vaultId;
        ApplicationUser staying,
            leaver,
            leftElsewhere;

        await using (var seed = fixture.CreateContext())
        {
            if (!await seed.Tenants.AnyAsync())
            {
                seed.Tenants.Add(new Tenant { Name = "Goldman" });
                await seed.SaveChangesAsync();
            }

            var store = new Store { TenantId = Tenant, Name = $"Avcılar {Guid.NewGuid():N}"[..20] };
            seed.Stores.Add(store);
            await seed.SaveChangesAsync();

            ApplicationUser User()
            {
                var name = $"asg{Guid.NewGuid():N}"[..16];
                var user = new ApplicationUser
                {
                    UserName = name,
                    NormalizedUserName = name.ToUpperInvariant(),
                    Email = $"{name}@example.com",
                    NormalizedEmail = $"{name}@EXAMPLE.COM".ToUpperInvariant(),
                    TenantId = Tenant,
                };
                created.Add(user);
                return user;
            }

            staying = User();
            leaver = User();
            leftElsewhere = User();
            seed.Users.AddRange(created);
            await seed.SaveChangesAsync();

            var drawer = Vault.OpenDrawer($"Vitrin {Guid.NewGuid():N}"[..20], store.Id);
            drawer.AssignedUsers.Add(new VaultUser { UserId = staying.Id });
            drawer.AssignedUsers.Add(new VaultUser { UserId = leaver.Id });
            seed.Vaults.Add(drawer);

            leaver.IsDeleted = true;
            leftElsewhere.IsDeleted = true;
            await seed.SaveChangesAsync();
            vaultId = drawer.Id;
        }

        try
        {
            // The form sends back exactly what it opened with — the leaver included.
            Assert.True(await ApplyAsync(vaultId, [staying.Id, leaver.Id]));
            Assert.Equal([staying.Id, leaver.Id], await AssignedAsync(vaultId));

            // Someone who has left is never a newcomer.
            Assert.False(await ApplyAsync(vaultId, [staying.Id, leaver.Id, leftElsewhere.Id]));

            // Unticked, the leaver goes.
            Assert.True(await ApplyAsync(vaultId, [staying.Id]));
            Assert.Equal([staying.Id], await AssignedAsync(vaultId));

            // And having gone, cannot be put back.
            Assert.False(await ApplyAsync(vaultId, [staying.Id, leaver.Id]));
        }
        finally
        {
            await using var db = fixture.CreateContext();
            var ids = created.Where(u => u.Id != 0).Select(u => u.Id).ToList();
            await db.VaultUsers.IgnoreQueryFilters().Where(u => u.VaultId == vaultId).ExecuteDeleteAsync();
            await db.Users.IgnoreQueryFilters().Where(u => ids.Contains(u.Id)).ExecuteDeleteAsync();
        }
    }

    /// <summary>
    /// The tenant's drawer is handed only to the tenant's own people: a member of another tenant and a platform account
    /// are both refused, by the tenant filter alone, and the drawer keeps its staff — while a newcomer of the tenant's
    /// own is taken, so the refusals are the filter's and not a door shut on everyone.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnotherTenantsMember_OrAPlatformAccount_IsNeverAdded()
    {
        await using (var seed = fixture.CreateContext())
        {
            if (!await seed.Tenants.AnyAsync())
            {
                seed.Tenants.Add(new Tenant { Name = "Goldman" });
                await seed.SaveChangesAsync();
            }
        }

        var other = await TenantSeed.TenantAsync(fixture);
        var stranger = await IdentityHost.AccountAsync(fixture, other, Roles.StoreStaff);
        var platform = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin);
        var member = await IdentityHost.AccountAsync(fixture, Tenant, Roles.StoreStaff);
        var colleague = await IdentityHost.AccountAsync(fixture, Tenant, Roles.StoreStaff);
        int vaultId;
        await using (var seed = fixture.CreateContext())
        {
            var store = new Store { TenantId = Tenant, Name = $"Kadıköy {Guid.NewGuid():N}"[..20] };
            seed.Stores.Add(store);
            await seed.SaveChangesAsync();
            var drawer = Vault.OpenDrawer($"Kasa {Guid.NewGuid():N}"[..20], store.Id);
            drawer.AssignedUsers.Add(new VaultUser { UserId = member.Id });
            seed.Vaults.Add(drawer);
            await seed.SaveChangesAsync();
            vaultId = drawer.Id;
        }

        try
        {
            Assert.False(await ApplyAsync(vaultId, [member.Id, stranger.Id]));
            Assert.False(await ApplyAsync(vaultId, [member.Id, platform.Id]));
            Assert.Equal([member.Id], await AssignedAsync(vaultId));

            Assert.True(await ApplyAsync(vaultId, [member.Id, colleague.Id]));
            Assert.Equal([member.Id, colleague.Id], await AssignedAsync(vaultId));
        }
        finally
        {
            await using var db = fixture.CreateContext();
            await db.VaultUsers.IgnoreQueryFilters().Where(u => u.VaultId == vaultId).ExecuteDeleteAsync();
        }
    }

    private async Task<bool> ApplyAsync(int vaultId, int[] userIds)
    {
        await using var db = fixture.CreateContext();

        var result = await VaultAssignment.ApplyAsync(
            db,
            vaultId,
            userIds,
            TimeProvider.System,
            CancellationToken.None
        );
        if (result.IsSuccess)
            await db.SaveChangesAsync();

        return result.IsSuccess;
    }

    private async Task<int[]> AssignedAsync(int vaultId)
    {
        await using var db = fixture.CreateContext();

        return await db
            .VaultUsers.Where(vu => vu.VaultId == vaultId)
            .Select(vu => vu.UserId)
            .OrderBy(id => id)
            .ToArrayAsync();
    }
}
