using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Transfers;

public class TransferRequestItem : BaseEntity<int>, ITenantEntity
{
    /// <summary>The tenant of the transfer it belongs to, held to it by the database.</summary>
    public int TenantId { get; set; }

    public int TransferRequestId { get; set; }
    public int ProductId { get; set; }
    public string ProductCode { get; set; } = string.Empty;

    // Weights are snapshotted at creation time (like ProductCode) so the transfer keeps a faithful
    // historical record: the totals stay correct even if the product is later edited or soft-deleted.
    // Null when the product is FixedCost-priced (no weight). Grams.
    public decimal? GrossWeight { get; set; }
    public decimal? NetWeight { get; set; }

    public virtual TransferRequest TransferRequest { get; set; } = null!;

    // Navigation property used for projection queries — no extra column, FK ProductId is the join key.
    public virtual Product? Product { get; set; }
}
