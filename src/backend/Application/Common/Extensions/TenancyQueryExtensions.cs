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
        var context = set.GetService<ICurrentDbContext>().Context as IApplicationDbContext;
        if (context?.DataScope.IsPlatform != true)
            throw new InvalidOperationException("A cross-shop read needs the platform scope");

        return set.IgnoreQueryFilters([QueryFilters.Tenant]);
    }
}
