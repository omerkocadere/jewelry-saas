namespace KuyumSmart.Domain.Vaults;

public static class VaultErrors
{
    public static Error NotFound(int vaultId) =>
        Error.NotFound("Vault.Get.NotFound", "Vault {0} was not found.", vaultId);

    public static Error NameAlreadyExists(string name) =>
        Error.Conflict("Vault.Name.AlreadyExists", "A vault named '{0}' already exists.", name);

    /// <summary>
    /// The caller is not assigned to this drawer.
    /// </summary>
    /// <remarks>
    /// Forbidden rather than not-found: the drawer is a real thing the tenant's staff talk about by
    /// name, and answering "no such vault" to a seller who was simply not assigned to it sends them
    /// looking for a bug instead of to their manager. Tenant isolation is a different question and is
    /// already answered by the global filter before this is ever reached.
    /// </remarks>
    public static readonly Error NotAssigned = Error.Forbidden(
        "Vault.NotAssigned",
        "You are not assigned to this vault."
    );

    public static readonly Error Inactive = Error.Conflict(
        "Vault.Inactive",
        "This vault is closed and takes no new movements."
    );

    /// <summary>
    /// The drawer does not hold enough of the valuable to take the movement out.
    /// </summary>
    /// <remarks>
    /// <para>A state conflict, not a validation failure: the request is perfectly well formed and
    /// would have worked a minute ago. The seller fixes it by counting the drawer, not by correcting
    /// a field.</para>
    ///
    /// <para><b>Carries no asset argument.</b> The only name this layer holds is the
    /// <c>AssetKey</c> — <c>COIN:1</c> — and a jeweler reading "the vault does not hold enough of
    /// 'COIN:1'" learns nothing from it. Coin names are catalog data resolved client-side from
    /// <c>goldCoin.{Code}</c>, and the caller already knows which valuable it asked for.</para>
    /// </remarks>
    public static readonly Error InsufficientQuantity = Error.Conflict(
        "Vault.InsufficientQuantity",
        "The vault does not hold enough of this valuable."
    );

    /// <summary>
    /// Money is arriving in a currency the pricing engine carries no has pair for — in practice
    /// sterling.
    /// </summary>
    /// <remarks>
    /// <para>A vault is totalled in has, and a money nothing quotes can never be given a has value, so
    /// a vault holding it could never total — see <c>SettlementUnitExtensions.CanBeValuedInHas</c>.</para>
    ///
    /// <para><b>A validation failure, raised where the currency was chosen.</b> The condition is
    /// knowable from the request alone, so it is answered where a field error can point at the box that
    /// caused it, rather than discovered later on a Kasa screen whose total quietly leaves the money
    /// out.</para>
    /// </remarks>
    public static readonly Error CurrencyNotPriceable = Error.Validation(
        "Vault.CurrencyNotPriceable",
        "There is no has gram rate for this currency, so it cannot enter a vault."
    );

    /// <summary>
    /// Something that is not money, or is money in another currency, was sent to a bank account.
    /// </summary>
    /// <remarks>
    /// <para>No branch will take three çeyrek, and lira credited to a dollar account is a balance the
    /// statement will never agree with. A conflict rather than a validation failure: the request is
    /// well formed and the same movement is perfectly good against a drawer, so what has to change is
    /// where it was addressed.</para>
    ///
    /// <para>Raised before the movement is written. Discovered afterwards it would be a balance nobody
    /// can reconcile, and <c>VaultBalance</c> keeps a row for every valuable it has ever held — so the
    /// mistake would outlive its own correction in the asset picker.</para>
    /// </remarks>
    public static readonly Error BankHoldsOnlyItsOwnMoney = Error.Conflict(
        "Vault.BankHoldsOnlyItsOwnMoney",
        "A bank account holds only its own money."
    );

    /// <summary>
    /// A bank account was named where the work needs somewhere a person stands.
    /// </summary>
    /// <remarks>
    /// A fiş happens at a counter: it hands over metal, takes banknotes, and is rung up by a seller
    /// assigned to the drawer they are standing at. A bank account has none of that, and the card
    /// tender on that same fiş names it separately. Counting one is a different matter and is
    /// allowed — a statement is what a bank account is counted against.
    /// </remarks>
    public static readonly Error NotADrawer = Error.Conflict(
        "Vault.NotADrawer",
        "This is a bank account, and this operation needs a drawer."
    );

    /// <summary>
    /// A store's own kasa was asked to move to another store.
    /// </summary>
    /// <remarks>
    /// It is that store's, and each store has exactly one: moving it would leave its own store with
    /// none for the counter to start on and give the other two. A drawer that should stand elsewhere is
    /// opened there — the other store already has its own kasa.
    /// </remarks>
    public static readonly Error StoreDefaultStaysInItsStore = Error.Conflict(
        "Vault.StoreDefaultStaysInItsStore",
        "A store's own kasa stays in the store it was opened with."
    );

    /// <summary>
    /// A store's own kasa was asked to be deleted.
    /// </summary>
    /// <remarks>
    /// Whatever is in it, or not: every store has exactly one, and the counter starts on it. A store
    /// whose kasa is gone has nowhere for the first lira to land — the kasa goes with its store
    /// (<c>DeleteStoreCommand</c>) and in no other way. It can be closed, which is what a tenant that
    /// wants nothing posted to it does.
    /// </remarks>
    public static readonly Error StoreKasaCannotBeDeleted = Error.Conflict(
        "Vault.Delete.StoreKasa",
        "A store's own kasa cannot be deleted. It goes with its store, or it can be closed."
    );

    /// <summary>
    /// A drawer something refers to was asked to be deleted.
    /// </summary>
    /// <remarks>
    /// A movement, a transfer, a count, a fiş or a customer's entry names the drawer where the money
    /// went, and a deleted drawer is one nobody can open to answer "nereye gitti". Closing keeps all of
    /// that: it takes no new movements and its history stays.
    /// </remarks>
    public static readonly Error HasHistory = Error.Conflict(
        "Vault.Delete.HasHistory",
        "This vault has a history and cannot be deleted. Close it instead."
    );

    /// <summary>
    /// Raised when DbUpdateConcurrencyException is caught — two sellers moved the same drawer at once
    /// and the second lost the race. Retry, do not merge: the quantity the caller read is stale.
    /// </summary>
    public static readonly Error BalanceChanged = Error.Conflict(
        "Vault.Conflict.BalanceChanged",
        "The vault balance was changed by another operation. Please reload and try again."
    );

    public static Error TransactionNotFound(int transactionId) =>
        Error.NotFound("Vault.Transaction.NotFound", "Transaction {0} was not found on this vault.", transactionId);

    /// <summary>
    /// Only a hand-typed entry is taken back from the drawer's history.
    /// </summary>
    /// <remarks>
    /// Everything else has a document behind it, and undoing the movements alone would leave that
    /// document standing: a fiş still marked sold, a transfer still delivered, a customer's statement
    /// still showing the collection. Each is undone where it was made, which undoes both.
    /// </remarks>
    public static readonly Error NotHandTyped = Error.Conflict(
        "Vault.Transaction.NotHandTyped",
        "Only a hand-typed entry can be cancelled here. A fiş or a transfer is cancelled on its own screen, and a collection is corrected on the customer's statement."
    );

    public static readonly Error TransactionAlreadyCancelled = Error.Conflict(
        "Vault.Transaction.AlreadyCancelled",
        "This entry has already been cancelled."
    );

    /// <summary>
    /// Only an opening balance, a deposit, a withdrawal or an expense is typed in by hand. A tender
    /// comes from a document, a transfer from a transfer, a reversal from a cancellation.
    /// </summary>
    public static Error MovementTypeNotRecordable(VaultMovementType movementType) =>
        Error.Validation(
            "Vault.MovementTypeNotRecordable",
            "A {0} movement comes from a document and cannot be recorded by hand.",
            movementType
        );
}
