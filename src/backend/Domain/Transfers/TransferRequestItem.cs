using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Transfers;

public class TransferRequestItem : BaseEntity<int>
{
    public int TransferRequestId { get; set; }
    public int ProductId { get; set; }
    public string ProductCode { get; set; } = string.Empty;

    public virtual TransferRequest TransferRequest { get; set; } = null!;

    // Navigation property used for projection queries — no extra column, FK ProductId is the join key.
    public virtual Product? Product { get; set; }
}
