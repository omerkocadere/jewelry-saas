namespace KuyumSmart.Domain.Products;

public class ProductImage : BaseAuditableEntity<int>
{
    public int ProductId { get; set; }
    public string ImageKey { get; set; } = string.Empty;
    public int DisplayOrder { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public Product Product { get; set; } = null!;
}
