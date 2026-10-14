using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>A shop with a row of its own in Tenants and users in it — what a test of something that tells or scopes by shop needs.</summary>
internal static class ShopSeed
{
    public static async Task<int> ShopAsync(SqlServerFixture fixture)
    {
        await using var db = fixture.CreateContext();
        var tenant = new Domain.Tenants.Tenant { Name = $"Shop {Guid.NewGuid():N}"[..20] };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        return tenant.Id;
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
