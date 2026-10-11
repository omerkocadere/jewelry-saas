namespace KuyumSmart.Domain.Vaults;

public static class VaultTransferErrors
{
    public static Error NotFound(int transferId) =>
        Error.NotFound("VaultTransfer.Get.NotFound", "Transfer {0} was not found.", transferId);

    /// <summary>
    /// Both ends name the same drawer. Refused rather than treated as a no-op: two movements that
    /// cancel out leave a row in the history that reads as value having moved when none did.
    /// </summary>
    public static readonly Error SameVault = Error.Validation(
        "VaultTransfer.SameVault",
        "A transfer needs two different vaults."
    );

    /// <summary>
    /// Already accepted, refused or taken back. A state conflict rather than a not-found: the row is
    /// right there, it just is not pending any more.
    /// </summary>
    public static readonly Error NotPending = Error.Conflict(
        "VaultTransfer.NotPending",
        "This transfer has already been reviewed."
    );

    /// <summary>
    /// Whoever started a transfer cannot be the one who accepts it — that is the entire point of asking
    /// the receiving side. Admins are exempt: they are who the rule is enforced on behalf of.
    /// </summary>
    public static readonly Error SelfReview = Error.Forbidden(
        "VaultTransfer.SelfReview",
        "You cannot review a transfer you started."
    );

    /// <summary>Only the person who started a pending transfer, or an admin, may take it back.</summary>
    public static readonly Error NotInitiator = Error.Forbidden(
        "VaultTransfer.NotInitiator",
        "Only the person who started this transfer may cancel it."
    );

    /// <summary>
    /// The same valuable appears on two lines.
    /// </summary>
    /// <remarks>
    /// Refused rather than summed: two lines of "3 çeyrek" and "2 çeyrek" is far more often a
    /// double-tap than a deliberate five, and silently agreeing with the wrong reading of it moves
    /// metal nobody meant to move.
    /// </remarks>
    public static readonly Error DuplicateAsset = Error.Validation(
        "VaultTransfer.DuplicateAsset",
        "The same valuable appears more than once on this transfer."
    );
}
