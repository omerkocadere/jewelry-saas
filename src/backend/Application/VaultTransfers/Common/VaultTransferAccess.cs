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
    /// <summary>Narrows a vault query to the ones this user may name as either end of a transfer.</summary>
    /// <param name="workable">The vaults this user works — <see cref="VaultAccess.Accessible"/>, captured by the caller.</param>
    /// <remarks>
    /// <para>An admin names any vault. Anyone else names their own store's drawers, every store's kasa —
    /// where a transfer to another branch is received — and any drawer they work. Not another store's
    /// other drawers, nor the tenant's accounts: naming those would tell a counter seller the name of every
    /// drawer in the company, one id at a time. A non-admin with no store, a stale cookie, names kasas and
    /// their own drawers only.</para>
    ///
    /// <para><b>One rule for the picker and the command.</b> <c>GetTransferVaultsQuery</c> lists exactly
    /// these, and <c>CreateVaultTransferCommand</c> answers a target outside them as not found — the same
    /// answer as an id that names nothing, so the refusal says nothing about which ids exist.</para>
    /// </remarks>
    public static IQueryable<Vault> NameableBy(
        this IQueryable<Vault> vaults,
        IQueryable<Vault> workable,
        ICurrentUser user
    )
    {
        if (user.IsAnyAdmin)
            return vaults;

        var storeId = user.StoreId;

        return vaults.Where(v =>
            (storeId != null && v.StoreId == storeId) || v.IsStoreDefault || workable.Any(w => w.Id == v.Id)
        );
    }

    /// <summary>Why this user may not accept or refuse the transfer — or <c>null</c> when they may.</summary>
    /// <param name="worksTarget">
    /// The user works the receiving drawer, or is an admin, who reaches every drawer — <c>VaultAccess</c>'s rule.
    /// </param>
    /// <remarks>
    /// Whoever started a transfer may not be the one who accepts it: that is what asking the receiving side is
    /// for. Admins are exempt — they are who the rule protects, and a tenant with one person in it has to be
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
