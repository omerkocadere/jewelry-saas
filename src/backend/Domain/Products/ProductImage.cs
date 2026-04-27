namespace KuyumSmart.Domain.Products;

public class ProductImage : BaseAuditableEntity<int>
{
    public int ProductId { get; set; }
    public string ImageKey { get; set; } = string.Empty;
    public int DisplayOrder { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;

    // Required navigation (FK ProductId is non-nullable). Declared nullable so application code
    // can detect whether the navigation has been loaded without forcing every access to use the
    // null-forgiving operator. The relationship remains required at the database level.
    // Reference: https://learn.microsoft.com/ef/core/miscellaneous/nullable-reference-types#required-navigation-properties
    public Product? Product { get; set; }
}
