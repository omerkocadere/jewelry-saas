using System.Reflection;
using System.Runtime.CompilerServices;

namespace KuyumSmart.Application.Common;

/// <summary>
/// Central registry of cache tag constants used by <c>ICacheableQuery</c> and
/// <c>ICacheInvalidating</c> implementations for tag-based cache invalidation.
/// </summary>
/// <remarks>
/// <para><b>Naming convention</b>: lowercase, hyphen-separated (e.g., <c>"tenant-report"</c>).</para>
/// <para><b>Tenant isolation</b>: For tenant-scoped queries/commands (<c>ITenantScoped</c>),
/// <c>CachingBehaviour</c> and <c>CacheInvalidationBehaviour</c> auto-prefix tags
/// with <c>"t:{tenantId}:"</c>.</para>
/// </remarks>
public static class CacheTags
{
    /// <summary>Global tag applied to every cached entry. Use to clear the entire cache.</summary>
    public const string All = "all";

    /// <summary>Category list cache (global — not tenant-scoped).</summary>
    public const string Categories = "categories";

    /// <summary>Minted-coin catalog cache (global — not tenant-scoped, like <see cref="Categories"/>).</summary>
    public const string GoldCoins = "gold-coins";

    /// <summary>Store list cache (tenant-scoped).</summary>
    public const string Stores = "stores";

    /// <summary>Tenant category settings cache (tenant-scoped).</summary>
    public const string TenantCategorySettings = "tenant-category-settings";

    /// <summary>Tenant report/dashboard cache (tenant-scoped).</summary>
    public const string TenantReport = "tenant-report";

    /// <summary>
    /// Tenant sales analytics cache (tenant-scoped). Deliberately separate from
    /// <see cref="TenantReport"/> even though the same nine commands can move both: creating a
    /// product invalidates the inventory report but can never change a sale, and a jeweler entering
    /// stock all afternoon would otherwise keep the dashboard's sales half permanently cold.
    /// </summary>
    public const string SalesReport = "sales-report";

    /// <summary>
    /// Realised has-profit report cache (tenant-scoped). Separate from <see cref="SalesReport"/>
    /// because they read different tables and move on different events: the sales analytics run off
    /// <c>Products.Sold*</c>, while profit runs off <c>SaleDocuments</c> and its lines. Marking a
    /// product sold from the product screen moves the first and not the second.
    /// </summary>
    public const string ProfitReport = "profit-report";

    /// <summary>
    /// Customer tag catalog cache (tenant-scoped). The customer list itself is deliberately not
    /// cached: it carries current-account balances, which every collection at the counter changes.
    /// </summary>
    public const string CustomerTags = "customer-tags";

    /// <summary>
    /// The shop's bank accounts (tenant-scoped). A handful of rows that change about never and are
    /// read on every POS load — unlike the sale documents themselves, which are never cached because
    /// a seller refreshes the list while working.
    /// </summary>
    public const string BankAccounts = "bank-accounts";

    /// <summary>
    /// The card commission sheets (tenant-scoped). Read by the tender dialog on every card line, so
    /// it carries the same argument as <see cref="BankAccounts"/> — a handful of rows a shop edits
    /// once a year, fetched at the counter with a customer waiting.
    /// </summary>
    public const string CardCommissions = "card-commissions";

    /// <summary>Tenant list/search cache (global — SuperAdmin only).</summary>
    public const string Tenants = "tenants";

    /// <summary>SuperAdmin dashboard statistics cache (global).</summary>
    public const string Dashboard = "dashboard";

    /// <summary>Tenant settings cache (currency, label defaults) — tenant-scoped.</summary>
    public const string TenantSettings = "tenant-settings";

    public const string SubscriptionPlans = "subscription-plans";

    /// <summary>AI Studio prepaid credit package catalog cache (global — SuperAdmin-managed).</summary>
    public const string CreditPackages = "credit-packages";

    /// <summary>AI Studio creative direction catalog cache (global — seed + SuperAdmin-managed).</summary>
    public const string AiStudioDirections = "ai-studio-directions";

    /// <summary>Subscription status cache per tenant (tenant-scoped by key, but not via ITenantScoped pipeline).</summary>
    public const string SubscriptionStatus = "subscription-status";

    /// <summary>A shop's price screens and what each shows. Tenant-scoped.</summary>
    public const string PriceScreens = "price-screens";

    /// <summary>
    /// Builds a tenant-scoped tag: <c>"t:{tenantId}:{tag}"</c>.
    /// Used internally by <c>CachingBehaviour</c> and <c>CacheInvalidationBehaviour</c>.
    /// </summary>
    public static string ForTenant(int tenantId, string tag) => $"t:{tenantId}:{tag}";

    /// <summary>
    /// Returns all registered cache tags with metadata, for SuperAdmin cache management UI.
    /// Auto-discovered from <c>public const string</c> fields in this class.
    /// <c>IsTenantScoped</c> is determined by scanning the <see cref="ITenantScoped"/> requests that name a
    /// tag — an <see cref="ICacheableQuery"/> caching under it or an <see cref="ICacheInvalidating"/> command
    /// clearing it. Both pipelines prefix such a tag with the shop, so a tag only a manual cache writes
    /// (<see cref="PriceScreens"/>) is still found through the commands that clear it.
    /// </summary>
    public static IReadOnlyList<CacheTagInfo> GetRegisteredTags() => RegisteredTagsLazy.Value;

    private static readonly Lazy<IReadOnlyList<CacheTagInfo>> RegisteredTagsLazy = new(DiscoverRegisteredTags);

    private static List<CacheTagInfo> DiscoverRegisteredTags()
    {
        // 1. Collect all public const string fields from CacheTags → these are the tag values.
        var tagValues = typeof(CacheTags)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToHashSet(StringComparer.Ordinal);

        // 2. Scan the ITenantScoped requests that name a tag — queries caching under it, commands clearing
        //    it — to determine which tags are tenant-scoped.
        var tenantScopedTags = new HashSet<string>(StringComparer.Ordinal);
        var tenantScopedTypes = typeof(ICacheableQuery)
            .Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(ITenantScoped).IsAssignableFrom(t));

        foreach (var type in tenantScopedTypes)
        {
            if (!typeof(ICacheableQuery).IsAssignableFrom(type) && !typeof(ICacheInvalidating).IsAssignableFrom(type))
                continue;

            // Create uninitialized instance — safe because Tags and InvalidationTags only reference static constants.
            var instance = RuntimeHelpers.GetUninitializedObject(type);

            if (instance is ICacheableQuery { Tags: { } tags })
                tenantScopedTags.UnionWith(tags);

            if (instance is ICacheInvalidating { InvalidationTags: { } invalidated })
                tenantScopedTags.UnionWith(invalidated);
        }

        return tagValues.Select(tag => new CacheTagInfo(tag, tenantScopedTags.Contains(tag))).ToList();
    }
}

/// <summary>
/// Describes a registered cache tag for the SuperAdmin cache management UI.
/// </summary>
/// <param name="Tag">The cache tag value (e.g., <c>"stores"</c>).</param>
/// <param name="IsTenantScoped">
/// When <c>true</c>, the tag must be prefixed with <c>"t:{tenantId}:"</c> to target a specific tenant's cache.
/// </param>
public sealed record CacheTagInfo(string Tag, bool IsTenantScoped);
