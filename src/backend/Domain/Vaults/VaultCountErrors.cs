namespace KuyumSmart.Domain.Vaults;

public static class VaultCountErrors
{
    public static Error NotFound(int countId) =>
        Error.NotFound("VaultCount.Get.NotFound", "Count {0} was not found.", countId);

    /// <summary>
    /// This drawer already has a sheet open.
    /// </summary>
    /// <remarks>
    /// A conflict rather than silently joining the existing sheet: the caller asked to start counting
    /// and would otherwise be handed someone else's half-finished figures without being told. The
    /// client's move is to open the sheet that exists.
    /// </remarks>
    public static Error AlreadyOpen(int vaultId) =>
        Error.Conflict("VaultCount.AlreadyOpen", "Vault {0} already has a count in progress.", vaultId);

    /// <summary>
    /// Somebody else closed or cancelled this sheet while this request was working on it.
    /// </summary>
    /// <remarks>
    /// Raised when the sheet's own row version no longer matches — two sellers sharing a drawer both
    /// tapped "kapat", or one closed while the other cancelled. It is the sheet that moved, not the
    /// drawer, so the answer is to reload the sheet and read what the other person recorded.
    /// </remarks>
    public static readonly Error Changed = Error.Conflict(
        "VaultCount.Conflict.Changed",
        "This count was closed or cancelled by another operation. Please reload the page."
    );

    /// <summary>Already closed or abandoned. The row is right there; it just takes no more figures.</summary>
    public static readonly Error NotOpen = Error.Conflict(
        "VaultCount.NotOpen",
        "This count is no longer open."
    );

    public static Error LineNotFound(int lineId) =>
        Error.NotFound("VaultCount.Line.NotFound", "Count line {0} was not found.", lineId);

    /// <summary>The sheet already has a line for this valuable.</summary>
    public static readonly Error DuplicateAsset = Error.Conflict(
        "VaultCount.DuplicateAsset",
        "This count already has a line for that valuable."
    );

    /// <summary>
    /// Closing a sheet on which nothing was counted.
    /// </summary>
    /// <remarks>
    /// Refused because it would record that the drawer was counted when nobody looked at it — an
    /// uncounted line is deliberately not read as zero, so such a close finds nothing at all while
    /// leaving a closed sheet behind as evidence that somebody looked.
    /// </remarks>
    public static readonly Error NothingCounted = Error.Validation(
        "VaultCount.NothingCounted",
        "Count at least one line before closing."
    );
}
