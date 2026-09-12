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
    /// A cost was declared for a valuable the drawers do not hold.
    /// </summary>
    /// <remarks>
    /// A conflict rather than a validation failure: the request is well formed and the same figure
    /// would be accepted the moment any of the valuable is in a drawer. Cost with nothing to hold it
    /// against is a number attached to nothing — the next movement in would inherit it as though the
    /// metal had been there all along. Settling an emptied valuable at zero is always allowed.
    /// </remarks>
    public static readonly Error NothingHeldToCost = Error.Conflict(
        "Vault.CostBasis.NothingHeld",
        "The vaults hold none of this valuable, so it cannot be given a cost."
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

    /// <summary>Something reached the drawer that nothing could put a cost on.</summary>
    /// <remarks>
    /// <para><b>Refusing is the lenient option.</b> Letting it through costs that valuable every
    /// profit figure the shop will ever quote on it - <c>CarryingUnitCost</c> answers nothing while
    /// one uncosted arrival stands, and nothing rewrites a sealed movement afterwards.</para>
    ///
    /// <para><b>Two callers, two cures, and the message names both.</b> The commonest is a rate the
    /// feed could not supply inside <c>MaxRateAgeMinutes</c>, and the cure is the has gram rate field
    /// the three writing screens put on screen the moment the feed goes silent. The other is a count
    /// surplus against a position whose own average is unknown (<c>VaultPosting.ApplyAsync</c> ->
    /// <c>VaultMovement.Adjust(null)</c>) - and the count screen has no rate field, because a count
    /// needs no rate: both its halves are already in has. Its cure is <c>ResetVaultCostBasis</c>,
    /// reached from Kasa Pozisyonu. A message naming only the rate sends that jeweler looking for a
    /// box that is not there.</para>
    /// </remarks>
    public static readonly Error ArrivalNotCosted = Error.Conflict(
        "Vault.ArrivalNotCosted",
        "What this valuable cost cannot be established, so it cannot enter the vault."
    );

    /// <summary>
    /// Something is leaving priced in money, and no has rate could be found or typed to seal it.
    /// </summary>
    /// <remarks>
    /// <para><b>The other half of <see cref="ArrivalNotCosted"/>, and it was open for a year.</b> A
    /// departure relieves at an average already in has, so the drawer knows what it <i>gave up</i>
    /// without any rate — that is true, and it is silent about what the movement <i>fetched</i>.
    /// Written in the feed's silence the row keeps its cost and loses its value, so its own gain goes
    /// unanswered; and the rate it happened at is the one figure on the row nothing can recover
    /// later, which is why <c>VaultMovement.PureGoldRate</c> is stored at all.</para>
    ///
    /// <para><b>Not a new rule, a rule said where it cannot be skipped.</b> Every counter dialog
    /// already gates its own submit on the rate — cash prices itself in either direction — so nothing
    /// a jeweler does reaches this. What reaches it is a caller that went round the screen.</para>
    ///
    /// <para>A transfer and a carried seal are exempt for the same reasons they are exempt from
    /// <see cref="ArrivalNotCosted"/>: one changes no cost, and refusing the other would leave a
    /// legacy fiş that went unstamped impossible to cancel.</para>
    /// </remarks>
    public static readonly Error DepartureNotPriced = Error.Conflict(
        "Vault.DepartureNotPriced",
        "What this movement fetched cannot be established, so it cannot leave the vault."
    );

    /// <summary>
    /// Something is arriving priced in a currency the pricing engine carries no has pair for — in
    /// practice sterling.
    /// </summary>
    /// <remarks>
    /// <para><b>A validation failure, and raised before the write rather than by it.</b> The drawer
    /// already refuses this as <see cref="ArrivalNotCosted"/>, but it does so at the far end of a
    /// transaction, as a 409, over a currency the counter chose in a field that is still on screen —
    /// and with the rate field hidden, since there is no has rate to type for sterling. Nothing there
    /// tells the jeweler which control to change. The condition is knowable from the request alone, so
    /// it is answered where a field error can point at the box that caused it.</para>
    ///
    /// <para><b>Not a reason to accept it unstamped.</b> A sterling deposit used to go in with no seal
    /// and succeed; one such row makes <c>CarryingUnitCost</c> refuse for that valuable for good.</para>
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
    /// Raised when DbUpdateConcurrencyException is caught — two sellers moved the same drawer at once
    /// and the second lost the race. Retry, do not merge: the quantity the caller read is stale.
    /// </summary>
    public static readonly Error BalanceChanged = Error.Conflict(
        "Vault.Conflict.BalanceChanged",
        "The vault balance was changed by another operation. Please reload and try again."
    );

    /// <summary>
    /// Only an opening balance, a deposit, a withdrawal or an expense is typed in by hand. A tender
    /// comes from a document, a transfer from a transfer, an adjustment from a count.
    /// </summary>
    public static Error MovementTypeNotRecordable(VaultMovementType movementType) =>
        Error.Validation(
            "Vault.MovementTypeNotRecordable",
            "A {0} movement comes from a document and cannot be recorded by hand.",
            movementType
        );
}
