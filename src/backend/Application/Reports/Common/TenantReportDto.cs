namespace KuyumSmart.Application.Reports.Common;

/// <summary>
/// Tenant report dashboard data containing product statistics and distributions.
/// </summary>
public record TenantReportDto
{
    /// <summary>Total number of active products.</summary>
    public int TotalProducts { get; init; }

    /// <summary>
    /// Total pure gold in grams (NetWeight × KaratPurity.GetFineness(Purity)).
    /// Example: 14K 10gr product = 10 × 0.585 = 5.85gr pure gold.
    /// </summary>
    public decimal TotalPureGoldGrams { get; init; }

    /// <summary>Total number of active stores.</summary>
    public int TotalStores { get; init; }

    /// <summary>Product distribution by purity (karat) level.</summary>
    public List<PurityDistributionDto> PurityDistribution { get; init; } = [];

    /// <summary>Product distribution by category.</summary>
    public List<CategoryDistributionDto> CategoryDistribution { get; init; } = [];

    /// <summary>
    /// Product distribution by store.
    /// Only populated when querying all stores (StoreId filter = null).
    /// </summary>
    public List<StoreDistributionDto> StoreDistribution { get; init; } = [];
}

/// <summary>
/// Product distribution statistics for a specific purity (karat) level.
/// </summary>
public record PurityDistributionDto
{
    /// <summary>Purity level (8, 10, 14, 18, 22, 24).</summary>
    public int Purity { get; init; }

    /// <summary>Display label for purity (e.g., "14 Ayar").</summary>
    public string PurityLabel { get; init; } = string.Empty;

    /// <summary>Number of products with this purity level.</summary>
    public int ProductCount { get; init; }

    /// <summary>Total pure gold in grams for this purity level.</summary>
    public decimal PureGoldGrams { get; init; }
}

/// <summary>
/// Product distribution statistics for a specific category.
/// </summary>
public record CategoryDistributionDto
{
    /// <summary>Category ID.</summary>
    public int CategoryId { get; init; }

    /// <summary>Category name.</summary>
    public string CategoryName { get; init; } = string.Empty;

    /// <summary>Number of products in this category.</summary>
    public int ProductCount { get; init; }

    /// <summary>Total pure gold in grams for this category.</summary>
    public decimal PureGoldGrams { get; init; }
}

/// <summary>
/// Product distribution statistics for a specific store.
/// </summary>
public record StoreDistributionDto
{
    /// <summary>Store ID.</summary>
    public int StoreId { get; init; }

    /// <summary>Store name.</summary>
    public string StoreName { get; init; } = string.Empty;

    /// <summary>Number of products in this store.</summary>
    public int ProductCount { get; init; }

    /// <summary>Total pure gold in grams for this store.</summary>
    public decimal PureGoldGrams { get; init; }
}
