using System.Text.Json.Serialization;
using KuyumSmart.Application.Common.UserNames;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Lightweight product DTO returned by <c>GET /api/products</c> (paginated list).
/// Accessible to authenticated tenant owners and SuperAdmin only.
/// <para>
/// Contains the enriched <see cref="ProductBaseDto.Price"/>, a thumbnail image, and all
/// metadata required for list and grid rendering. Full image gallery, metal spot rate, and
/// detail-only fields are intentionally excluded; use <see cref="ProductDto"/> for
/// single-product detail views.
/// </para>
/// </summary>
public class ProductSummaryDto : ProductBaseDto, IAuditUserNames
{
    /// <summary>
    /// Profit margin percentage (e.g. 15.00 for 15% markup).
    /// Non-nullable because the list endpoint is only reachable by authenticated
    /// owners and admins, so the margin is never hidden in this context.
    /// </summary>
    public decimal ProfitMargin { get; set; }

    /// <summary>
    /// S3 object key for the main product image (lowest <c>DisplayOrder</c>).
    /// Populated by Mapster from the product's images collection.
    /// Not serialized — used exclusively by <c>GetProductsQueryHandler</c> to call
    /// <c>ICloudFrontSigningService.GetSignedImageUrls()</c> and populate <see cref="MainImage"/>.
    /// </summary>
    [JsonIgnore]
    public string? MainImageKey { get; set; }

    /// <summary>
    /// Pre-signed S3 URL variants for the main image thumbnail.
    /// <c>SmallUrl</c> for table rows; <c>MediumUrl</c> for grid cards
    /// (pixel caps per <c>ProductImageVariant</c>, set in <c>ProductImageService</c>).
    /// <c>null</c> if the product has no images.
    /// Populated in <c>GetProductsQueryHandler</c> after the DB query.
    /// </summary>
    public ProductImageDto? MainImage { get; set; }

    public DateTimeOffset Created { get; set; }
    public int? CreatedBy { get; set; }
    public string? CreatedByFullName { get; set; }
    public bool CreatedByIsDeleted { get; set; }
    public DateTimeOffset? LastModified { get; set; }
    public int? LastModifiedBy { get; set; }
    public string? LastModifiedByFullName { get; set; }
    public bool LastModifiedByIsDeleted { get; set; }
}
