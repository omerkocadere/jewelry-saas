namespace KuyumSmart.Domain.Products;

public class ProductImage : BaseAuditableEntity<int>, ITenantEntity
{
    /// <summary>The tenant of the piece it belongs to, held to it by the database.</summary>
    public int TenantId { get; set; }

    public int ProductId { get; set; }
    public string ImageKey { get; set; } = string.Empty;
    public int DisplayOrder { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;

    // The FK column is required (NOT NULL) at the database level via the non-nullable ProductId.
    // The navigation itself is declared nullable so (a) callers can detect whether it has been
    // loaded without sprinkling null-forgiving operators, and (b) the relationship is configured
    // as IsRequired(false) at the EF model level: Product carries the soft-delete filter, and an
    // optional relationship keeps an Include from the photo a LEFT JOIN, so a binned piece's photo
    // is not dropped. See ProductImageConfiguration.
    // Reference: https://learn.microsoft.com/ef/core/miscellaneous/nullable-reference-types#required-navigation-properties
    public Product? Product { get; set; }
}
