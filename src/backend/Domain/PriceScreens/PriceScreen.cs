using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.PriceScreens;

/// <summary>How a price screen is lit. Dark is the default: a store window is bright and a TV is far.</summary>
public enum PriceScreenTheme
{
    Dark = 1,
    Light = 2,
}

/// <summary>
/// A TV in a tenant, paired once from a phone, that shows the tenant's own buy and sell prices.
/// </summary>
/// <remarks>
/// <para><b>Prices are not stored here.</b> A screen names what it shows; every figure on it comes from
/// the counter's own valuation engine at the moment it is drawn, so a screen and the counter can never
/// quote the same valuable two ways.</para>
///
/// <para><b>Hard-deleted.</b> A removed screen has no history worth keeping, and its cookie keeps
/// arriving from the TV — the row's absence is what tells that TV to go back to its pairing code.</para>
/// </remarks>
public class PriceScreen : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>The tenant branch the TV hangs in. Its name heads the screen.</summary>
    public int StoreId { get; set; }

    public virtual Store? Store { get; set; }

    /// <summary>What the owner calls it on the admin screen — "Vitrin TV", "Kasa arkası".</summary>
    public string Name { get; set; } = string.Empty;

    public PriceScreenTheme Theme { get; set; } = PriceScreenTheme.Dark;

    /// <summary>A line the owner wants running along the bottom, or <c>null</c> for none.</summary>
    public string? Announcement { get; set; }

    /// <summary>
    /// The <see cref="ValuableRef.AssetKey"/>s this screen shows — <c>BAR:24</c>, <c>COIN:3</c>,
    /// <c>CASH:USD</c>. Order on the screen is the catalog's, not this list's.
    /// </summary>
    public List<string> VisibleAssets { get; set; } = [];

    /// <summary>When the TV last connected or checked in. The admin screen's online/offline badge.</summary>
    public DateTimeOffset? LastSeenAt { get; set; }
}
