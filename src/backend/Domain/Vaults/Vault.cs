using System.Linq.Expressions;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// A place the tenant keeps value — a drawer at a counter, or an account at a bank.
/// </summary>
/// <remarks>
/// <para>Barcoded stock is a <c>Product</c> and stays with its <see cref="Store"/>; it never appears
/// here. That split is what keeps the existing transfer and inventory flows untouched: a tenant can run
/// seven drawers inside one store without any of them becoming a location a product can be in.</para>
///
/// <para><b>Who may use a drawer is a row, with one exception the store itself owns.</b> A user
/// belongs to one store at most and the <c>store_id</c> claim carries that single value — but two or
/// three sellers share one drawer and one seller may work several, so the relationship is many-to-many
/// and cannot ride in the token. <see cref="VaultUser"/> answers it. The exception is the store's own
/// kasa (<see cref="IsStoreDefault"/>), which everyone standing in that store works. Both halves are
/// <see cref="WorkedBy"/>, and every handler that touches a drawer has to ask it: the tenant filter
/// does not narrow to a store, and narrows to a drawer even less.</para>
///
/// <para><b>A bank account is one of these rather than a lookup beside them.</b> It was a lookup —
/// a name a card tender pointed at, with no balance and no movements — on the reasoning that the tenant
/// already has its balance at the bank and a second copy would drift. What that left out is that half
/// a jeweler's turnover arrives by card: while it reached no movement, half the tenant's lira existed as
/// fiş rows and nowhere else, and no screen could say what the tenant holds. As a vault an account has
/// a balance, a history and a has value like any drawer. The drift the old note feared is real and is
/// answered the way a drawer answers it: by counting — <c>VaultCount</c> against a statement.</para>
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
    /// lira booked as dollars with nothing to reconcile against; a tenant with a second currency opens a
    /// second account, which is what it has at the bank anyway.
    /// </remarks>
    public SettlementUnit? Currency { get; private set; }

    /// <summary>The account number, as the tenant would read it out. <c>null</c> for a drawer.</summary>
    public string? Iban { get; private set; }

    /// <summary>What the tenant calls it — "Kasa 2", "Garanti ticari".</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The tenant's own short label — "A", "Vitrin", "Kasa 2". Not unique; a name is.</summary>
    public string? Code { get; set; }

    public string? Description { get; set; }

    /// <summary>
    /// A closed vault takes no new movements but keeps its history and its balances, which is what a
    /// deleted one could not do.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Whether this is its store's own kasa: the drawer every seller in the store works, and the one
    /// money lands in unless somebody names another.
    /// </summary>
    /// <remarks>
    /// <para><b>Why a store has one at all.</b> Money handed over the counter has to land somewhere the
    /// drawer count can find it. While a collection could name no drawer, a customer's ₺100.000 settled
    /// their debt and reached no till — the count came out ₺100.000 over and nothing on any screen said
    /// why. A kasa that exists from the moment the store does, that every seller in it can post to and
    /// that every picker starts on, is what lets "a drawer is required" cost the counter nothing.</para>
    ///
    /// <para><b>Set once, by <see cref="OpenStoreDefault"/>, and never moved.</b> One per store is held
    /// by a unique index; a kasa carried to another branch would leave its own store without one and
    /// give the other two. It can still be closed — a closed kasa is simply not offered, and nothing
    /// then starts on it.</para>
    /// </remarks>
    public bool IsStoreDefault { get; private set; }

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

    /// <summary>Opens the kasa a store starts with — see <see cref="IsStoreDefault"/>.</summary>
    /// <remarks>
    /// Takes the store rather than its id: the kasa is opened in the same unit of work as the store,
    /// before the store has an id, and the navigation is what lets one save write both. A store that
    /// already has one is named by it as well, so the kasa knows where it stands before it is saved.
    /// The tenant is the store's own — set by hand when a tenant is being provisioned, and stamped with
    /// the scope's when the kasa is added otherwise, exactly as it is for the store.
    /// </remarks>
    public static Vault OpenStoreDefault(Store store, string name)
    {
        ArgumentNullException.ThrowIfNull(store);

        return new Vault
        {
            Kind = VaultKind.Drawer,
            Name = name,
            Store = store,
            StoreId = store.Id > 0 ? store.Id : null,
            TenantId = store.TenantId,
            IsStoreDefault = true,
        };
    }

    /// <summary>
    /// Opens an account at a bank — somewhere a card settles and a havale lands.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="currency"/> is a metal, or a money nothing can give a has value. Both would make
    /// the account unable to take anything: every door money comes in by refuses a money that cannot
    /// be valued in has (<see cref="SettlementUnitExtensions.CanBeValuedInHas"/>), so the account could
    /// never hold its own currency. Sterling is the case that exists — a debt may be carried in it, and
    /// it cannot enter a holding.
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

        if (!currency.CanBeValuedInHas())
        {
            throw new ArgumentException(
                $"Nothing can value {currency} in fine gold, so an account in it could never take a movement.",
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
    /// <returns>
    /// <see cref="VaultErrors.NotADrawer"/> for a bank account, which stands in no store;
    /// <see cref="VaultErrors.StoreDefaultStaysInItsStore"/> for a store's own kasa, which belongs to the
    /// store it was opened with — moving it would leave that store with none for the counter to start on
    /// and give the other two. Nothing changes on a refusal.
    /// </returns>
    public Result MoveTo(int storeId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(storeId);

        if (Kind is not VaultKind.Drawer)
            return Result.Failure(VaultErrors.NotADrawer);

        if (IsStoreDefault && storeId != StoreId)
            return Result.Failure(VaultErrors.StoreDefaultStaysInItsStore);

        StoreId = storeId;
        return Result.Success();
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

    /// <summary>
    /// Whether the user <paramref name="userId"/>, standing in <paramref name="storeId"/>, works a
    /// vault: they are assigned to it, or it is their own store's kasa.
    /// </summary>
    /// <remarks>
    /// <para><b>An expression, because this is the rule and it is read in SQL.</b> Every read that
    /// narrows vaults to a person — the Kasa screen, the pickers, who may receive a transfer, who may
    /// post to a drawer — composes this one predicate into its query, so there is no second copy for
    /// one of them to have forgotten the store's kasa in.</para>
    ///
    /// <para><b>Admins are not in it.</b> They reach every vault by a separate, wider rule that the
    /// caller applies first; this is the answer for everybody else. A null user matches no assignment
    /// and a null store matches no kasa, so an anonymous caller — or a SuperAdmin, who carries neither —
    /// works nothing.</para>
    /// </remarks>
    public static Expression<Func<Vault, bool>> WorkedBy(int? userId, int? storeId) =>
        v =>
            v.AssignedUsers.Any(u => u.UserId == userId)
            || (v.IsStoreDefault && storeId != null && v.StoreId == storeId);
}
