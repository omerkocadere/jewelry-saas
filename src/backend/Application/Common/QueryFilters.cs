namespace KuyumSmart.Application.Common;

/// <summary>
/// Names of the global query filters configured in <c>ApplicationDbContext</c>.
/// Use these constants with <c>IgnoreQueryFilters([...])</c> to lift a single filter while keeping
/// the other. Only <c>TenancyQueryExtensions</c> lifts <see cref="Tenant"/> (<c>AcrossTenants()</c>, in
/// the platform scope); the soft-delete helpers in <c>QueryableExtensions</c> lift <see cref="SoftDelete"/>.
/// </summary>
/// <remarks>
/// <para>
/// EF Core 10+ named query filters allow per-filter opt-out. Two filters are registered:
/// <list type="bullet">
/// <item>
///   <term><see cref="SoftDelete"/></term>
///   <description>Excludes rows where <c>IsDeleted = true</c>. Applied only to entities that
///   themselves implement <c>ISoftDeletable</c>. Dependents are not mirrored automatically;
///   they rely on principal-side scoping (queries start from the principal via
///   <c>Include(...)</c> or projections).</description>
/// </item>
/// <item>
///   <term><see cref="Tenant"/></term>
///   <description>Restricts rows to the tenant the data scope names: <c>TenantId = @tenant</c>. A scope
///   that names no tenant reads no tenant's rows, and the accounts' nullable column reads the platform's
///   own (<c>TenantId IS NULL</c>). Applied only to entities that themselves
///   implement <c>ITenantEntity</c> / <c>IMayBelongToTenant</c>. Dependents without a
///   tenant column must be scoped by querying through their principal — see
///   <c>docs/platform/EF-GLOBAL-QUERY-FILTER-WARNING.md</c>.</description>
/// </item>
/// </list>
/// </para>
/// <para>
/// Always reference these constants instead of inline string literals so the filter contract
/// stays grep-able and rename-safe across the Application and Infrastructure layers.
/// </para>
/// </remarks>
public static class QueryFilters
{
    /// <summary>Soft-delete filter: <c>!e.IsDeleted</c>.</summary>
    public const string SoftDelete = "SoftDelete";

    /// <summary>Multi-tenancy filter: <c>e.TenantId == TenantId</c>, the tenant the data scope names.</summary>
    public const string Tenant = "TenantFilter";
}
