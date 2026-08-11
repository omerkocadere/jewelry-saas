using System.ComponentModel.DataAnnotations;
using KuyumSmart.Domain.Stores;

namespace KuyumSmart.Domain.Transfers;

public class TransferRequest : FullAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }
    public int SourceStoreId { get; set; }
    public int TargetStoreId { get; set; }

    public virtual Store? SourceStore { get; set; }
    public virtual Store? TargetStore { get; set; }

    // Navigation property to the requester. There is no dedicated RequestedByUserId column:
    // the audit interceptor sets CreatedBy (from BaseAuditableEntity) to the authenticated
    // user's ID on save, which is always the requester, so CreatedBy is the requester FK.
    //
    // Both user navigations are configured but no longer projected: they carry the soft-delete query
    // filter, so a deleted requester or reviewer blanked the name. The queries resolve names from the
    // IDs instead (UserNameExtensions.ResolveAsync). Keep them — TransferRequestConfiguration hangs
    // the FK definitions off them.
    public virtual IUser? CreatedByUser { get; set; }
    public TransferRequestStatus Status { get; set; } = TransferRequestStatus.Pending;
    public string? Description { get; set; }
    public int? ReviewedByUserId { get; set; }
    public string? ReviewNote { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }

    // Navigation property to the reviewer; null until the request is reviewed.
    public virtual IUser? ReviewedByUser { get; set; }

    public virtual ICollection<TransferRequestItem> Items { get; set; } = [];

    /// <summary>
    /// Optimistic concurrency token — EF Core adds WHERE RowVersion = @original to every UPDATE.
    /// If a concurrent transaction (e.g. Cancel + Approve) races, the second writer gets
    /// DbUpdateConcurrencyException, which we surface as a 409 StatusChanged error.
    /// </summary>
    [Timestamp]
    public byte[] RowVersion { get; set; } = [];

    /// <summary>
    /// True when <paramref name="userId"/> is the user who created (requested) this transfer.
    /// Centralizes the requester check so reviewers (Approve/Reject) can forbid self-review and
    /// Cancel can allow the requester — all from the same predicate.
    /// </summary>
    public bool IsRequestedBy(int? userId) => CreatedBy == userId;
}
