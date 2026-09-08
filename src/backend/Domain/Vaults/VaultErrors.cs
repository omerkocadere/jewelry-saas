namespace KuyumSmart.Domain.Vaults;

public static class VaultErrors
{
    public static Error NotFound(int vaultId) => Error.NotFound("Vault.Get.NotFound", "Vault {0} was not found.", vaultId);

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
    /// <b>Refusing is the lenient option.</b> Letting it through costs that valuable every profit
    /// figure the shop will ever quote on it - <c>CarryingUnitCost</c> answers nothing while one
    /// uncosted arrival stands, and nothing rewrites a sealed movement afterwards. The commonest cause
    /// is a rate the feed could not supply inside <c>MaxRateAgeMinutes</c>; the cure is that window,
    /// not a figure invented here.
    /// </remarks>
    public static readonly Error ArrivalNotCosted = Error.Conflict(
        "Vault.ArrivalNotCosted",
        "What this valuable cost cannot be established, so it cannot enter the vault."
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
