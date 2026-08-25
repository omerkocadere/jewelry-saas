namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// How much ceremony a shop wants around moving value from one of its drawers to another.
/// </summary>
/// <remarks>
/// <para>A tenant setting rather than a per-transfer choice: it is a statement about how much the
/// shop's staff are trusted, and letting the person initiating a transfer pick their own level of
/// scrutiny would make the strictest mode mean nothing.</para>
///
/// <para>Two of the three land immediately and differ only in <i>who may start one</i>. Only
/// <see cref="RequireApproval"/> changes the shape of the thing — it is the mode that leaves value in
/// transit, and therefore the only one whose transfers can be rejected.</para>
/// </remarks>
public enum VaultTransferApprovalMode
{
    /// <summary>
    /// Any seller assigned to the source drawer may move value out of it, and it arrives at once.
    /// </summary>
    Open = 1,

    /// <summary>
    /// Only a manager may start a transfer, but it still arrives at once. The default: a small shop's
    /// two drawers are both behind the same counter, and a second person's approval is a step nobody
    /// takes seriously by the third day.
    /// </summary>
    RequirePermission = 2,

    /// <summary>
    /// The receiving side has to accept before the value lands — the bank-teller handover. Until then
    /// it is in neither drawer.
    /// </summary>
    RequireApproval = 3,
}

public static class VaultTransferApprovalModeExtensions
{
    /// <summary>Whether the receiving side must accept before the value lands in the target drawer.</summary>
    public static bool NeedsApproval(this VaultTransferApprovalMode mode) =>
        mode == VaultTransferApprovalMode.RequireApproval;

    /// <summary>Whether a plain seller may start a transfer, or only a manager.</summary>
    public static bool AnySellerMayInitiate(this VaultTransferApprovalMode mode) =>
        mode == VaultTransferApprovalMode.Open;
}
