using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// A place the shop keeps value — a drawer at a counter, or an account at a bank.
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
///
/// <para><b>A bank account is one of these rather than a lookup beside them.</b> It was a lookup —
/// a name a card tender pointed at, with no balance and no movements — on the reasoning that the shop
/// already has its balance at the bank and a second copy would drift. What that left out is that the
/// shop's money has one cost in fine gold wherever it sits: half a jeweler's turnover arrives by card,
/// and while it reached no movement, half the shop's lira sat outside the model that prices every
/// payout. Bringing it in needed no new arithmetic, because <c>VaultAssetPosition</c> never asked which
/// drawer a valuable was in. The drift the old note feared is real and is answered the way a drawer
/// answers it: by counting — <c>VaultCount</c> against a statement.</para>
///
/// <para><b>The invariants are here, not in the handlers.</b> A drawer has a store and a bank account
/// has none; a bank account has a currency and holds only that money. Three writers set these fields
/// today and the fourth would be the one that forgot, so the fields are private and the two factories
/// are the only way in.</para>
/// </remarks>
public class Vault : FullAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>Whether this is somewhere a person opens, or an account at a bank.</summary>
    public VaultKind Kind { get; private set; } = VaultKind.Drawer;

    /// <summary>
    /// The store this drawer stands in. <c>null</c> for a bank account, which stands in no branch.
    /// </summary>
    /// <remarks>
    /// Nullable rather than pointed at a nominated "head office" store: a fake row would satisfy every
    /// query and quietly make a bank account eligible for the one rule that reads this — a transfer
    /// between two drawers must not cross stores, because that is a journey somebody makes. A havale is
    /// not a journey, and <c>null</c> is what says so.
    /// </remarks>
    public int? StoreId { get; private set; }

    public virtual Store? Store { get; set; }

    /// <summary>
    /// The money a bank account is held in. <c>null</c> for a drawer, which holds whatever it is given.
    /// </summary>
    /// <remarks>
    /// Set when the account is opened and never afterwards. Changing it under a balance would leave
    /// lira booked as dollars with nothing to reconcile against; a shop with a second currency opens a
    /// second account, which is what it has at the bank anyway.
    /// </remarks>
    public SettlementUnit? Currency { get; private set; }

    /// <summary>The account number, as the shop would read it out. <c>null</c> for a drawer.</summary>
    public string? Iban { get; private set; }

    /// <summary>What the shop calls it — "Kasa 2", "Garanti ticari".</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The shop's own short label — "A", "Vitrin", "Kasa 2". Not unique; a name is.</summary>
    public string? Code { get; set; }

    public string? Description { get; set; }

    /// <summary>
    /// A closed vault takes no new movements but keeps its history and its balances, which is what a
    /// deleted one could not do.
    /// </summary>
    public bool IsActive { get; set; } = true;

    public virtual ICollection<VaultUser> AssignedUsers { get; set; } = [];

    public virtual ICollection<VaultBalance> Balances { get; set; } = [];

    private Vault() { }

    /// <summary>Opens a drawer in a store.</summary>
    /// <exception cref="ArgumentException"><paramref name="storeId"/> is not a store id.</exception>
    public static Vault OpenDrawer(string name, int storeId, string? code = null, string? description = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(storeId);

        return new Vault
        {
            Kind = VaultKind.Drawer,
            Name = name,
            StoreId = storeId,
            Code = code,
            Description = description,
        };
    }

    /// <summary>
    /// Opens an account at a bank — somewhere a card settles and a havale lands.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="currency"/> is a metal, or a money nothing can price in fine gold. Both would
    /// make the account unable to take anything: an arrival that cannot be sealed is refused by
    /// <c>VaultPosting</c>, and one that slipped through would make <c>CarryingUnitCost</c> answer
    /// nothing for that valuable for good. Sterling is the case that exists — a debt may be carried in
    /// it, and it cannot enter a holding.
    /// </exception>
    public static Vault OpenBankAccount(
        string name,
        SettlementUnit currency,
        string? iban = null,
        string? description = null
    )
    {
        if (!currency.IsCurrency())
            throw new ArgumentException($"{currency} is a metal, and a bank account holds money.", nameof(currency));

        if (!currency.CanBeSealedInHas())
        {
            throw new ArgumentException(
                $"Nothing can price {currency} in fine gold, so an account in it could never take a movement.",
                nameof(currency)
            );
        }

        return new Vault
        {
            Kind = VaultKind.Bank,
            Name = name,
            Currency = currency,
            Iban = iban,
            Description = description,
        };
    }

    /// <summary>Moves a drawer to another store.</summary>
    /// <exception cref="InvalidOperationException">This is a bank account, which stands in no store.</exception>
    public void MoveTo(int storeId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(storeId);

        if (Kind is not VaultKind.Drawer)
            throw new InvalidOperationException("A bank account stands in no store and cannot be moved to one.");

        StoreId = storeId;
    }

    /// <summary>Corrects the account number.</summary>
    /// <exception cref="InvalidOperationException">This is a drawer, which has none.</exception>
    public void UpdateIban(string? iban)
    {
        if (Kind is not VaultKind.Bank)
            throw new InvalidOperationException("A drawer has no account number.");

        Iban = iban;
    }

    /// <summary>
    /// Whether this vault can hold <paramref name="asset"/> at all.
    /// </summary>
    /// <remarks>
    /// A drawer holds whatever a counter trades. A bank account holds its own money and nothing else —
    /// there is no branch that will take three çeyrek, and lira credited to a dollar account is a
    /// balance the statement will never agree with. Asked before a movement is written rather than
    /// discovered when the two disagree.
    /// </remarks>
    public bool Holds(ValuableRef asset) =>
        Kind is VaultKind.Drawer || (asset.Kind is ValuableKind.Cash && asset.Currency == Currency);

    /// <summary>True when <paramref name="userId"/> is assigned to this vault.</summary>
    /// <remarks>
    /// Requires <see cref="AssignedUsers"/> to have been loaded. Handlers that hold only an id ask the
    /// database directly instead — this is for the paths that already have the vault in hand.
    /// </remarks>
    public bool IsAssignedTo(int? userId) => userId is { } id && AssignedUsers.Any(u => u.UserId == id);
}
