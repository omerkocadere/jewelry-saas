using System.Text.Json.Serialization;
using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.Common;

public record InventoryProductDto
{
    public int ProductId { get; init; }
    public string Code { get; init; } = string.Empty;
    public string? ShortCode { get; init; }
    public string CategoryName { get; init; } = string.Empty;
    public MetalType MetalType { get; init; }
    public Karat Purity { get; init; }
    public decimal? GrossWeight { get; init; }
    public decimal? NetWeight { get; init; }

    /// <summary>
    /// Store the snapshot row was tied to. For Stock rows this is the scanned store;
    /// for Surplus rows this is the product's <em>current</em> store.
    /// </summary>
    public int StoreId { get; init; }

    /// <summary>Display name matching <see cref="StoreId"/>.</summary>
    public string StoreName { get; init; } = string.Empty;

    /// <summary>
    /// Product state captured at snapshot-write time. Always Active for Stock rows;
    /// for Surplus rows reflects the live state (Sold, Archived, Active).
    /// </summary>
    public ProductState State { get; init; }

    /// <summary>Signed CloudFront small-thumbnail URL. Null when the product has no image.</summary>
    public string? MainImageUrl { get; set; }

    /// <summary>Timestamp of the first scan for this product in the session. Null for Missing rows (no scan record exists).</summary>
    public DateTimeOffset? ScannedAt { get; set; }

    /// <summary>The user who first scanned this product. Null for Missing rows (no scan record exists).</summary>
    public int? ScannedByUserId { get; init; }

    /// <summary>
    /// Name and deleted-flag of the user who first scanned this product. Null for Missing rows.
    /// Resolved after the query, so a departed scanner keeps their name.
    /// </summary>
    public UserDisplay? ScannedBy { get; set; }

    /// <summary>Server-only: S3/CloudFront key used to generate <see cref="MainImageUrl"/>. Not serialized.</summary>
    [JsonIgnore]
    public string? ImageKey { get; set; }
}
