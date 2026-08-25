using KuyumSmart.Domain.Stores;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// A drawer, safe or depot that holds unbarcoded valuables — cash, minted coins, scrap and bullion.
/// </summary>
/// <remarks>
/// <para>Barcoded stock is a <c>Product</c> and stays with its <see cref="Store"/>; it never appears
/// here. That split is what keeps the existing transfer and inventory flows untouched: a shop can run
/// seven drawers inside one store without any of them becoming a location a product can be in.</para>
///
/// <para><b>Who may use a drawer is a row, not a claim.</b> A user belongs to one store at most and
/// the <c>store_id</c> claim carries that single value — but two or three sellers share one drawer and
/// one seller may work several, so the relationship is many-to-many and cannot ride in the token.
/// <see cref="VaultUser"/> is the only answer, and every handler that touches a drawer has to ask it.
/// The tenant filter does not narrow to a store, and narrows to a drawer even less.</para>
/// </remarks>
public class Vault : FullAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int StoreId { get; set; }

    public virtual Store? Store { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>The shop's own short label — "A", "Vitrin", "Kasa 2". Not unique; a name is.</summary>
    public string? Code { get; set; }

    public string? Description { get; set; }

    /// <summary>
    /// A closed drawer takes no new movements but keeps its history and its balances, which is what a
    /// deleted one could not do.
    /// </summary>
    public bool IsActive { get; set; } = true;

    public virtual ICollection<VaultUser> AssignedUsers { get; set; } = [];

    public virtual ICollection<VaultBalance> Balances { get; set; } = [];

    /// <summary>True when <paramref name="userId"/> is assigned to this drawer.</summary>
    /// <remarks>
    /// Requires <see cref="AssignedUsers"/> to have been loaded. Handlers that hold only an id ask the
    /// database directly instead — this is for the paths that already have the drawer in hand.
    /// </remarks>
    public bool IsAssignedTo(int? userId) => userId is { } id && AssignedUsers.Any(u => u.UserId == id);
}
