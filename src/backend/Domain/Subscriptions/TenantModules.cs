namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// The product areas a plan opens: the counter, the online orders, and the order-tracking panel — any of them, in any
/// combination. Combined as bit flags for compact storage.
/// </summary>
/// <remarks>
/// <para>Each endpoint group names the area it belongs to (<c>IEndpointGroup.RequiredModule</c>, Core by default),
/// and one endpoint filter refuses a tenant whose plan lacks it; the menu locks the same rows.</para>
/// <para>RFID, AI Studio, e-commerce, e-invoice and accounting were modules of their own once. They were folded
/// into <see cref="Core"/> (migration <c>CollapseModulesToCoreAndMarketplace</c>): every screen of the counter is
/// part of "everything". An area is a module only when a tenant buys it apart from the counter — the online orders, and
/// the tracking panel a web shop with no counter at all runs its orders on.</para>
/// </remarks>
[Flags]
public enum TenantModules
{
    /// <summary>No area — never a plan's whole value; the plan validator refuses it.</summary>
    None = 0,

    /// <summary>Everything at the counter: products, POS, sales, customers, vaults, RFID, AI Studio, reports.</summary>
    Core = 1 << 0,

    /// <summary>Pazar Yeri Siparişleri — the tenant's online orders (ikas today), read live from the channel.</summary>
    Marketplace = 1 << 1,

    /// <summary>
    /// Sipariş Takip — one list of every order, typed from WhatsApp or read in from the web shop, tracked through
    /// production and shipping.
    /// </summary>
    OrderTracking = 1 << 2,
}

/// <summary>
/// A set of modules both ways: one flags value, as a plan stores it, and a list of names, as the wire carries it.
/// </summary>
/// <remarks>
/// A list, because a <c>[Flags]</c> enum written whole is "Core, Marketplace" — one string the client would have to
/// split and join itself, and the OpenAPI document cannot describe.
/// </remarks>
public static class TenantModulesExtensions
{
    /// <summary>Each module the value holds, in declaration order. <see cref="TenantModules.None"/> is none of them.</summary>
    public static IReadOnlyList<TenantModules> Split(this TenantModules modules) =>
        [.. Enum.GetValues<TenantModules>().Where(m => m is not TenantModules.None && modules.HasFlag(m))];

    /// <summary>The modules as one value. Nothing is <see cref="TenantModules.None"/>.</summary>
    public static TenantModules Combine(this IEnumerable<TenantModules> modules) =>
        modules.Aggregate(TenantModules.None, (all, module) => all | module);
}
