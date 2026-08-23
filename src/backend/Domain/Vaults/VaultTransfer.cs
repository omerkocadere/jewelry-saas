using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// Value moving from one of the shop's drawers to another — the bank-teller handover.
/// </summary>
/// <remarks>
/// <para><b>The value leaves the source when the transfer is created, not when it is accepted.</b> A
/// jeweler who has taken two çeyrek out of the safe and walked them to the front counter no longer has
/// them in the safe, and a source drawer still claiming them would be short at the next count with
/// nothing on screen to explain it. So <see cref="VaultTransferStatus.Pending"/> means the value is in
/// transit — in neither drawer — and that is the whole reason this entity exists rather than a single
/// movement pair.</para>
///
/// <para><b>Not soft-deletable, on purpose</b> — the same rule as a fiş. It wrote drawer movements, and
/// a deleted transfer leaves those movements pointing at nothing. A transfer that should not have
/// happened is cancelled or rejected, which reverses it and keeps both halves readable.</para>
///
/// <para>Barcoded stock never travels this way. A ring is a <c>Product</c> and moves between stores on
/// a <c>TransferRequest</c>; this moves the unbarcoded valuables a drawer holds. The two are separate
/// because a drawer is not a location a product can be in.</para>
/// </remarks>
public sealed class VaultTransfer : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int SourceVaultId { get; private set; }

    public int TargetVaultId { get; private set; }

    public Vault? SourceVault { get; set; }

    public Vault? TargetVault { get; set; }

    public VaultTransferStatus Status { get; private set; } = VaultTransferStatus.Pending;

    public string? Description { get; private set; }

    /// <summary>When the value physically changed hands — not when the row was written.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>
    /// Who accepted or refused it. Null on a transfer nobody reviewed — including an
    /// <see cref="VaultTransferStatus.Approved"/> one, which under a mode that needs no approval is the
    /// shop's own decision rather than a missing record.
    /// </summary>
    public int? ReviewedByUserId { get; private set; }

    public DateTimeOffset? ReviewedAt { get; private set; }

    public string? ReviewNote { get; private set; }

    public ICollection<VaultTransferItem> Items { get; private set; } = [];

    /// <summary>
    /// Optimistic concurrency token. Two people acting on the same pending transfer — one accepting
    /// while the other takes it back — would otherwise both write their movements and the value would
    /// land in the target drawer <i>and</i> return to the source.
    /// </summary>
    [Timestamp]
    public byte[] RowVersion { get; private set; } = [];

    private VaultTransfer() { }

    /// <param name="needsApproval">
    /// From the tenant's <see cref="VaultTransferApprovalMode"/>. False starts the transfer already
    /// approved — the caller still has to write both movements, because a transfer that lands at once
    /// is two movements in one transaction, not one.
    /// </param>
    /// <exception cref="ArgumentException">
    /// Either both ends are the same drawer, or there are no lines. Both are refused by the validator
    /// long before this; the guard is here because a transfer that moves nothing, or moves it to where
    /// it already is, would write movements that cancel out and leave a row nobody can read.
    /// </exception>
    public static VaultTransfer Start(
        int sourceVaultId,
        int targetVaultId,
        DateTimeOffset occurredAt,
        string? description,
        IReadOnlyList<VaultTransferItem> items,
        bool needsApproval
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sourceVaultId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetVaultId);

        if (sourceVaultId == targetVaultId)
            throw new ArgumentException("A transfer needs two different drawers.", nameof(targetVaultId));

        if (items.Count == 0)
            throw new ArgumentException("A transfer with no lines moves nothing.", nameof(items));

        return new VaultTransfer
        {
            SourceVaultId = sourceVaultId,
            TargetVaultId = targetVaultId,
            OccurredAt = occurredAt,
            Description = description,
            Items = [.. items],
            Status = needsApproval ? VaultTransferStatus.Pending : VaultTransferStatus.Approved,
        };
    }

    /// <summary>The receiving side accepts: the value lands in the target drawer.</summary>
    /// <returns>
    /// <c>false</c> when the transfer is no longer pending — someone accepted, refused or took it back
    /// first. The caller turns that into a 409, not an exception: it is an ordinary race between two
    /// people looking at the same list, and neither of them did anything wrong.
    /// </returns>
    public bool Approve(int reviewerUserId, DateTimeOffset reviewedAt, string? note) =>
        TryReview(VaultTransferStatus.Approved, reviewerUserId, reviewedAt, note);

    /// <summary>The receiving side refuses: the value goes back to the source drawer.</summary>
    /// <inheritdoc cref="Approve"/>
    public bool Reject(int reviewerUserId, DateTimeOffset reviewedAt, string? note) =>
        TryReview(VaultTransferStatus.Rejected, reviewerUserId, reviewedAt, note);

    /// <summary>The sending side takes it back before anyone accepted it.</summary>
    /// <inheritdoc cref="Approve"/>
    public bool Cancel(int actorUserId, DateTimeOffset cancelledAt, string? note) =>
        TryReview(VaultTransferStatus.Cancelled, actorUserId, cancelledAt, note);

    /// <summary>Whether this transfer's value went back to the source rather than on to the target.</summary>
    public bool WasReturnedToSource =>
        Status is VaultTransferStatus.Rejected or VaultTransferStatus.Cancelled;

    private bool TryReview(VaultTransferStatus outcome, int userId, DateTimeOffset at, string? note)
    {
        if (Status != VaultTransferStatus.Pending)
            return false;

        Status = outcome;
        ReviewedByUserId = userId;
        ReviewedAt = at;
        ReviewNote = note;
        return true;
    }
}
