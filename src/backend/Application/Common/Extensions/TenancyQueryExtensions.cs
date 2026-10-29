using Microsoft.EntityFrameworkCore.Infrastructure;

namespace KuyumSmart.Application.Common.Extensions;

/// <summary>The one way to read across shops.</summary>
public static class TenancyQueryExtensions
{
    /// <summary>Every shop's rows of the set: the tenant filter lifted by name, soft delete kept.</summary>
    /// <exception cref="InvalidOperationException">The context's data scope is not <c>Platform</c>.</exception>
    /// <remarks>
    /// <para>Refused outside the platform scope, so a shop's request cannot read another shop's rows by reaching for
    /// it, and an unscoped job cannot read every shop by forgetting to say whose rows it wants.</para>
    ///
    /// <para>A platform read for one named shop is this plus an explicit <c>Where(x =&gt; x.TenantId == id)</c>.</para>
    /// </remarks>
    public static IQueryable<T> AcrossShops<T>(this DbSet<T> set)
        where T : class
    {
        RequirePlatform(set);
        return set.IgnoreQueryFilters([QueryFilters.Tenant]);
    }

    /// <summary>
    /// Every shop's accounts: <see cref="AcrossShops{T}(DbSet{T})"/> for <c>IApplicationDbContext.Users</c>, the set
    /// Application is handed by the interface its accounts implement rather than as a set.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The context's data scope is not <c>Platform</c>, or <paramref name="users"/> is a query over the accounts
    /// rather than the set, which cannot say whose context it belongs to.
    /// </exception>
    public static IQueryable<IUser> AcrossShops(this IQueryable<IUser> users)
    {
        RequirePlatform(SetOf(users));
        return users.IgnoreQueryFilters([QueryFilters.Tenant]);
    }

    /// <summary>Whether the context <paramref name="users"/> belongs to reads in the platform scope.</summary>
    /// <remarks>
    /// For a helper handed the accounts rather than the context — the user-name lookups — that chooses between
    /// <see cref="AcrossShops(IQueryable{IUser})"/> and the set as the scope filters it.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="users"/> is a query over the accounts rather than the set, which cannot say whose context it
    /// belongs to.
    /// </exception>
    internal static bool InPlatform(this IQueryable<IUser> users) => IsPlatform(SetOf(users));

    private static IInfrastructure<IServiceProvider> SetOf(IQueryable<IUser> users) =>
        users as IInfrastructure<IServiceProvider>
        ?? throw new InvalidOperationException("A cross-shop read starts from the set itself, not a query over it");

    private static void RequirePlatform(IInfrastructure<IServiceProvider> set)
    {
        if (!IsPlatform(set))
            throw new InvalidOperationException("A cross-shop read needs the platform scope");
    }

    private static bool IsPlatform(IInfrastructure<IServiceProvider> set) =>
        (set.GetService<ICurrentDbContext>().Context as IApplicationDbContext)?.DataScope.IsPlatform == true;
}
