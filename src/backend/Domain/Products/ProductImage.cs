namespace KuyumSmart.Domain.Products;

public class ProductImage : BaseAuditableEntity<int>
{
    public int ProductId { get; set; }
    public string ImageKey { get; set; } = string.Empty;
    public int DisplayOrder { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;

    // Parent (Product) may be null if soft-deleted.
    public Product? Product { get; set; } // <--- changed from null! to ?
}
