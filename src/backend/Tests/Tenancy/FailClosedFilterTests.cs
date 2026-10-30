using System.Reflection;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Users.GetProfile;
using KuyumSmart.Domain.Common;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// The tenant filter is one equality, <c>TenantId = @shop</c>: a shop reads its own rows, and a scope that names no
/// shop — <c>None</c>, or the platform without <c>AcrossShops()</c> — reads no shop's. The accounts take the same
/// comparison on their nullable column, so a scope with no shop reads the platform's own accounts and no shop's.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class FailClosedFilterTests(SqlServerFixture fixture)
{
    /// <summary>The SQL a shop's read sends: the shop compared by equality, with nothing beside it that lifts it.</summary>
    [Fact]
    public void Tenant_filter_is_one_equality()
    {
        using var db = ModelOnlyContext.Create(DataScope.Shop(1));

        foreach (
            var sql in new[]
            {
                db.Products.ToQueryString(),
                db.TrackedOrders.ToQueryString(),
                ((IApplicationDbContext)db).Users.ToQueryString(),
            }
        )
        {
            Assert.Contains("[TenantId] = @", sql);
            Assert.DoesNotContain(" OR ", sql);
        }
    }

    /// <summary>
    /// Two shops have rows; a scope that names neither — no one's, or the platform's without <c>AcrossShops()</c> —
    /// reads none of either, in any shop's table.
    /// </summary>
    [RequiresDockerTheory]
    [InlineData(DataScopeKind.None)]
    [InlineData(DataScopeKind.Platform)]
    public async Task A_scope_without_a_shop_reads_no_shops_rows(DataScopeKind kind)
    {
        var (shop, other) = await TwoStockedShopsAsync();
        try
        {
            await using var db = fixture.CreateContext(
                kind is DataScopeKind.None ? DataScope.None : DataScope.Platform
            );

            foreach (var type in TenantEntityTypes(db))
                Assert.True(await CountAsync(db, type) == 0, $"{type.Name} read rows in the {kind} scope");
        }
        finally
        {
            await ShopSeed.ClearShelvesAsync(fixture, shop, other);
        }
    }

    /// <summary>
    /// Every row a shop reads, in every shop's table and the accounts, is its own: another shop's member and a
    /// platform account are both outside it.
    /// </summary>
    [RequiresDockerFact]
    public async Task Shop_A_reads_none_of_shop_B()
    {
        var (shop, other) = await TwoStockedShopsAsync();
        await ShopSeed.UserAsync(fixture, shop, Roles.StoreStaff);
        await ShopSeed.UserAsync(fixture, other, Roles.StoreStaff);
        await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin);
        try
        {
            await using var db = fixture.CreateContext(DataScope.Shop(shop));

            foreach (var type in TenantEntityTypes(db))
            {
                var shops = await TenantIdsAsync(db, type);
                Assert.True(shops.All(id => id == shop), $"{type.Name} read shops {string.Join(", ", shops)}");
            }

            Assert.Equal([shop], await db.Users.Select(u => u.TenantId).Distinct().ToListAsync());
            Assert.Equal(2, await db.Products.CountAsync());
        }
        finally
        {
            await ShopSeed.ClearShelvesAsync(fixture, shop, other);
        }
    }

    /// <summary>
    /// A SuperAdmin's request runs in the platform scope, where the accounts' filter reads <c>TenantId IS NULL</c>:
    /// their own account is one of those, so their profile loads.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_SuperAdmin_profile_loads()
    {
        var admin = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin, "Ada", "Lovelace");
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.Platform, IdentityHost.SessionOf(admin, Roles.SuperAdmin));
        var services = request.ServiceProvider;

        var profile = await new GetUserProfileQueryHandler(
            services.GetRequiredService<ICurrentUser>(),
            services.GetRequiredService<IApplicationDbContext>(),
            services.GetRequiredService<IUserManager>(),
            services.GetRequiredService<ISubscriptionStatusService>(),
            services.GetRequiredService<IIdentityDirectory>()
        ).Handle(new GetUserProfileQuery(), default);

        Assert.True(profile.IsSuccess, profile.IsFailure ? profile.Error.Code : null);
        Assert.Equal(
            (admin.Id, "Ada Lovelace", (int?)null),
            (profile.Value.Id, profile.Value.FullName, profile.Value.TenantId)
        );
        Assert.Equal([Roles.SuperAdmin], profile.Value.Roles);
    }

    /// <summary>
    /// The accounts' filter compares a nullable column with the scope's shop: the platform's null reads the platform's
    /// accounts, by <c>IS NULL</c>, and no shop's.
    /// </summary>
    [RequiresDockerFact]
    public async Task Users_query_in_platform_sees_platform_users() =>
        await AssertReadsPlatformAccountsOnlyAsync(DataScope.Platform);

    /// <summary>
    /// A scope that names no one reads the accounts as the platform does: the platform's own (<c>TenantId IS NULL</c>)
    /// and no shop's — spec §8.1, by EF's null semantics. Anonymous requests read accounts through the identity
    /// directory, never off this set.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_none_scope_reads_platform_accounts_only() =>
        await AssertReadsPlatformAccountsOnlyAsync(DataScope.None);

    private async Task AssertReadsPlatformAccountsOnlyAsync(DataScope scope)
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var platform = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin);
        var member = await IdentityHost.AccountAsync(fixture, shop, Roles.TenantAdmin);
        await using var db = fixture.CreateContext(scope);
        var users = ((IApplicationDbContext)db).Users;

        var read = await users.Select(u => new { u.Id, u.TenantId }).ToListAsync();

        Assert.Contains(read, u => u.Id == platform.Id);
        Assert.DoesNotContain(read, u => u.Id == member.Id);
        Assert.All(read, u => Assert.Null(u.TenantId));
        Assert.Contains("[TenantId] IS NULL", users.ToQueryString());
    }

    /// <summary>Two shops, each with pieces on a shelf of its own: rows of both in the products and stores.</summary>
    private async Task<(int Shop, int Other)> TwoStockedShopsAsync()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var other = await ShopSeed.ShopAsync(fixture);
        await ShopSeed.ProductsAsync(fixture, shop, 2);
        await ShopSeed.ProductsAsync(fixture, other, 1);
        return (shop, other);
    }

    /// <summary>Every shop's entity of the model: each <c>DbSet</c> of <see cref="IApplicationDbContext"/> and any other.</summary>
    private static IEnumerable<Type> TenantEntityTypes(ApplicationDbContext db) =>
        db
            .Model.GetEntityTypes()
            .Where(t => !t.IsOwned() && typeof(ITenantEntity).IsAssignableFrom(t.ClrType))
            .Select(t => t.ClrType)
            .Distinct();

    private static Task<int> CountAsync(ApplicationDbContext db, Type type) =>
        (Task<int>)Generic(nameof(CountOfAsync), type).Invoke(null, [db])!;

    private static Task<List<int>> TenantIdsAsync(ApplicationDbContext db, Type type) =>
        (Task<List<int>>)Generic(nameof(TenantIdsOfAsync), type).Invoke(null, [db])!;

    private static MethodInfo Generic(string name, Type type) =>
        typeof(FailClosedFilterTests)
            .GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(type);

    private static Task<int> CountOfAsync<T>(ApplicationDbContext db)
        where T : class, ITenantEntity => db.Set<T>().CountAsync();

    private static Task<List<int>> TenantIdsOfAsync<T>(ApplicationDbContext db)
        where T : class, ITenantEntity => db.Set<T>().Select(e => e.TenantId).Distinct().ToListAsync();
}
