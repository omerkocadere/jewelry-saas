namespace KuyumSmart.Application.Common;

/// <summary>
/// Names of the global query filters configured in <c>ApplicationDbContext</c>.
/// Use these constants with <c>IgnoreQueryFilters([...])</c> to selectively bypass a single
/// filter while keeping others active — e.g. SuperAdmin cross-tenant queries that must still
/// honour soft-delete.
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
///   <description>Restricts rows to <c>CurrentTenantId</c> (or all rows when SuperAdmin
///   bypass mode is active and no tenant is set). Applied only to entities that themselves
///   implement <c>ITenantEntity</c> / <c>IMayBelongToTenant</c>. Dependents without a
///   tenant column must be scoped by querying through their principal — see
///   <c>docs/EF-GLOBAL-QUERY-FILTER-WARNING.md</c>.</description>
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

    /// <summary>Multi-tenancy filter: <c>CurrentTenantId == null || e.TenantId == CurrentTenantId</c>.</summary>
    public const string Tenant = "TenantFilter";
}
