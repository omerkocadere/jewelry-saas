namespace KuyumSmart.Domain.Vaults;

/// <summary>Where a transfer between two drawers has got to.</summary>
/// <remarks>
/// <para>There is no <c>InTransit</c> — <see cref="Pending"/> <i>is</i> in transit. The value left the
/// source drawer the moment the transfer was created, so a pending transfer is an envelope somebody is
/// carrying: in neither drawer's contents, and countable in neither drawer's morning count.</para>
///
/// <para>Every terminal state is terminal. A rejected transfer is not re-submitted, it is created
/// again — otherwise a row's history would have to say which of two rejections it recovered from.</para>
/// </remarks>
public enum VaultTransferStatus
{
    /// <summary>Left the source, not yet accepted. The value is in transit and in no drawer.</summary>
    Pending = 1,

    /// <summary>Accepted. The value is in the target drawer.</summary>
    Approved = 2,

    /// <summary>The receiving side refused it. The value went back to the source.</summary>
    Rejected = 3,

    /// <summary>The sending side took it back before anyone accepted it.</summary>
    Cancelled = 4,
}
