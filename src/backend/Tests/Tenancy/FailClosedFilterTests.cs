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
/// The tenant filter is one equality, <c>TenantId = @tenant</c>: a tenant reads its own rows, and a scope that names no
/// tenant — <c>None</c>, or the platform without <c>AcrossTenants()</c> — reads no tenant's. The accounts take the same
/// comparison on their nullable column, so a scope with no tenant reads the platform's own accounts and no tenant's.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class FailClosedFilterTests(SqlServerFixture fixture)
{
    /// <summary>The SQL a tenant's read sends: the tenant compared by equality, with nothing beside it that lifts it.</summary>
    [Fact]
    public void Tenant_filter_is_one_equality()
    {
        using var db = ModelOnlyContext.Create(DataScope.Tenant(1));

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
    /// Two tenants have rows; a scope that names neither — no one's, or the platform's without <c>AcrossTenants()</c> —
    /// reads none of either, in any tenant's table.
    /// </summary>
    [RequiresDockerTheory]
    [InlineData(DataScopeKind.None)]
    [InlineData(DataScopeKind.Platform)]
    public async Task A_scope_without_a_tenant_reads_no_tenants_rows(DataScopeKind kind)
    {
        var (tenant, other) = await TwoStockedTenantsAsync();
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
            await TenantSeed.ClearShelvesAsync(fixture, tenant, other);
        }
    }

    /// <summary>
    /// Every row a tenant reads, in every tenant's table and the accounts, is its own: another tenant's member and a
    /// platform account are both outside it.
    /// </summary>
    [RequiresDockerFact]
    public async Task Tenant_A_reads_none_of_tenant_B()
    {
        var (tenant, other) = await TwoStockedTenantsAsync();
        await TenantSeed.UserAsync(fixture, tenant, Roles.StoreStaff);
        await TenantSeed.UserAsync(fixture, other, Roles.StoreStaff);
        await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin);
        try
        {
            await using var db = fixture.CreateContext(DataScope.Tenant(tenant));

            foreach (var type in TenantEntityTypes(db))
            {
                var tenants = await TenantIdsAsync(db, type);
                Assert.True(tenants.All(id => id == tenant), $"{type.Name} read tenants {string.Join(", ", tenants)}");
            }

            Assert.Equal([tenant], await db.Users.Select(u => u.TenantId).Distinct().ToListAsync());
            Assert.Equal(2, await db.Products.CountAsync());
        }
        finally
        {
            await TenantSeed.ClearShelvesAsync(fixture, tenant, other);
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
    /// The accounts' filter compares a nullable column with the scope's tenant: the platform's null reads the
    /// platform's accounts, by <c>IS NULL</c>, and no tenant's.
    /// </summary>
    [RequiresDockerFact]
    public async Task Users_query_in_platform_sees_platform_users() =>
        await AssertReadsPlatformAccountsOnlyAsync(DataScope.Platform);

    /// <summary>
    /// A scope that names no one reads the accounts as the platform does: the platform's own (<c>TenantId IS NULL</c>)
    /// and no tenant's — spec §8.1, by EF's null semantics. Anonymous requests read accounts through the identity
    /// directory, never off this set.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_none_scope_reads_platform_accounts_only() =>
        await AssertReadsPlatformAccountsOnlyAsync(DataScope.None);

    private async Task AssertReadsPlatformAccountsOnlyAsync(DataScope scope)
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var platform = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin);
        var member = await IdentityHost.AccountAsync(fixture, tenant, Roles.TenantAdmin);
        await using var db = fixture.CreateContext(scope);
        var users = ((IApplicationDbContext)db).Users;

        var read = await users.Select(u => new { u.Id, u.TenantId }).ToListAsync();

        Assert.Contains(read, u => u.Id == platform.Id);
        Assert.DoesNotContain(read, u => u.Id == member.Id);
        Assert.All(read, u => Assert.Null(u.TenantId));
        Assert.Contains("[TenantId] IS NULL", users.ToQueryString());
    }

    /// <summary>Two tenants, each with pieces on a shelf of its own: rows of both in the products and stores.</summary>
    private async Task<(int Tenant, int Other)> TwoStockedTenantsAsync()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var other = await TenantSeed.TenantAsync(fixture);
        await TenantSeed.ProductsAsync(fixture, tenant, 2);
        await TenantSeed.ProductsAsync(fixture, other, 1);
        return (tenant, other);
    }

    /// <summary>Every tenant's entity of the model: each <c>DbSet</c> of <see cref="IApplicationDbContext"/> and any other.</summary>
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
