using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.Common;

/// <summary>
/// The single writer for "may this user decide this transfer, or take it back?".
/// </summary>
/// <remarks>
/// <para><b>Asked twice of every transfer, and answered once.</b> The two commands refuse by these rules, and
/// every read of a transfer says their answers ahead of the tap (<see cref="VaultTransferDto.CanReview"/>,
/// <see cref="VaultTransferDto.CanCancel"/>) — so the screen offers exactly the buttons the endpoints will
/// honour, without composing the answer again from a status, a user id and a list of drawers. One copy for the
/// reason <see cref="VaultAccess"/> is one: the second would be the one that forgot the admin.</para>
///
/// <para><b>Facts in, not a transfer.</b> The commands read a header before they open their transaction, and
/// the reads project rows — neither holds the entity — so the rule takes the three things it decides on.
/// Whether the user works the target drawer is <see cref="VaultAccess.Accessible"/>'s answer, asked by the
/// caller inside its own query: it is a join, and this is not the place that reaches a database.</para>
///
/// <para>The order is the order the refusals are worth hearing in: a transfer already decided is that
/// whoever asks, and "not yours to receive" comes before "you sent it yourself".</para>
/// </remarks>
internal static class VaultTransferAccess
{
    /// <summary>Why this user may not accept or refuse the transfer — or <c>null</c> when they may.</summary>
    /// <param name="worksTarget">
    /// The user works the receiving drawer, or is an admin, who reaches every drawer — <c>VaultAccess</c>'s rule.
    /// </param>
    /// <remarks>
    /// Whoever started a transfer may not be the one who accepts it: that is what asking the receiving side is
    /// for. Admins are exempt — they are who the rule protects, and a shop with one person in it has to be
    /// able to accept its own.
    /// </remarks>
    public static Error? ReviewRefusal(
        VaultTransferStatus status,
        int? initiatedByUserId,
        bool worksTarget,
        ICurrentUser user
    )
    {
        if (status != VaultTransferStatus.Pending)
            return VaultTransferErrors.NotPending;

        if (!worksTarget)
            return VaultErrors.NotAssigned;

        return initiatedByUserId == user.UserId && !user.IsAnyAdmin ? VaultTransferErrors.SelfReview : null;
    }

    /// <summary>Why this user may not take the transfer back — or <c>null</c> when they may.</summary>
    /// <remarks>
    /// Only the person who started it, or an admin. Which drawers they work is not asked: a seller moved off
    /// the source drawer since may still take back what they sent from it.
    /// </remarks>
    public static Error? CancelRefusal(VaultTransferStatus status, int? initiatedByUserId, ICurrentUser user)
    {
        if (status != VaultTransferStatus.Pending)
            return VaultTransferErrors.NotPending;

        return initiatedByUserId != user.UserId && !user.IsAnyAdmin ? VaultTransferErrors.NotInitiator : null;
    }
}
