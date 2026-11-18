using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>A tenant with a row of its own in Tenants and users in it — what a test of something that tells or scopes by tenant needs.</summary>
internal static class TenantSeed
{
    public static async Task<int> TenantAsync(SqlServerFixture fixture)
    {
        await using var db = fixture.CreateContext();
        var tenant = new Domain.Tenants.Tenant { Name = $"Tenant {Guid.NewGuid():N}"[..20] };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        return tenant.Id;
    }

    /// <summary>Pieces on the shelf of a new store of <paramref name="tenantId"/>'s; returns their ids, oldest first.</summary>
    /// <remarks>Categories are the platform's: any one there is will do, and one is made only when there are none.</remarks>
    public static async Task<int[]> ProductsAsync(SqlServerFixture fixture, int tenantId, int count)
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(tenantId));
        var store = new Store { TenantId = tenantId, Name = "Raf" };
        var category = await db.Categories.FirstOrDefaultAsync() ?? new Category { Code = "TNC", Name = "Tenancy" };
        var products = Enumerable
            .Range(0, count)
            .Select(_ => new Product
            {
                TenantId = tenantId,
                Store = store,
                Category = category,
                Code = $"T{Guid.NewGuid():N}"[..ProductCodeRules.MaxLength],
            })
            .ToList();
        db.Products.AddRange(products);
        await db.SaveChangesAsync();
        return [.. products.Select(p => p.Id)];
    }

    /// <summary>
    /// Takes away what <see cref="ProductsAsync"/> put on these tenants' shelves, the binned pieces too, their photos, and
    /// their stores with any stock count opened in them.
    /// </summary>
    /// <remarks>
    /// The container is shared, and the vault tests start by deleting every store: a piece or a count left standing in
    /// one stops them at its foreign key.
    /// </remarks>
    public static async Task ClearShelvesAsync(SqlServerFixture fixture, params int[] tenantIds)
    {
        await using var db = fixture.CreateContext();
        await db
            .ProductImages.IgnoreQueryFilters()
            .Where(i =>
                db.Products.IgnoreQueryFilters().Any(p => p.Id == i.ProductId && tenantIds.Contains(p.TenantId))
            )
            .ExecuteDeleteAsync();
        await db.Products.IgnoreQueryFilters().Where(p => tenantIds.Contains(p.TenantId)).ExecuteDeleteAsync();
        await db.InventoryStocks.IgnoreQueryFilters().Where(s => tenantIds.Contains(s.TenantId)).ExecuteDeleteAsync();
        await db.Stores.IgnoreQueryFilters().Where(s => tenantIds.Contains(s.TenantId)).ExecuteDeleteAsync();
    }

    public static async Task<int> UserAsync(SqlServerFixture fixture, int tenantId, string role)
    {
        await using var db = fixture.CreateContext();
        var name = $"u{Guid.NewGuid():N}"[..16];
        var user = new ApplicationUser
        {
            UserName = name,
            NormalizedUserName = name.ToUpperInvariant(),
            Email = $"{name}@example.com",
            NormalizedEmail = $"{name}@EXAMPLE.COM".ToUpperInvariant(),
            TenantId = tenantId,
        };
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
        return user.Id;
    }
}
