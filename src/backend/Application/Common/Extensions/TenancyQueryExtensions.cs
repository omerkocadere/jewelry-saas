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
        if (users is not IInfrastructure<IServiceProvider> set)
            throw new InvalidOperationException("A cross-shop read starts from the set itself, not a query over it");

        RequirePlatform(set);
        return users.IgnoreQueryFilters([QueryFilters.Tenant]);
    }

    private static void RequirePlatform(IInfrastructure<IServiceProvider> set)
    {
        var context = set.GetService<ICurrentDbContext>().Context as IApplicationDbContext;
        if (context?.DataScope.IsPlatform != true)
            throw new InvalidOperationException("A cross-shop read needs the platform scope");
    }
}
