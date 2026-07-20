namespace KuyumSmart.Application.Reports.Common;

/// <summary>
/// Tenant report dashboard data containing product statistics and distributions.
/// </summary>
public record TenantReportDto
{
    /// <summary>Total number of active products (all pricing modes).</summary>
    public int TotalProducts { get; init; }

    /// <summary>
    /// Total pure gold in grams — sum over all gold GramBased products.
    /// Example: 14K 10gr product = 10 × 0.585 = 5.85gr pure gold.
    /// </summary>
    public decimal TotalPureGoldGrams { get; init; }

    /// <summary>
    /// Total pure silver in grams — sum over all silver GramBased products.
    /// Example: 925 ayar 20gr product = 20 × 0.925 = 18.50gr pure silver.
    /// </summary>
    public decimal TotalPureSilverGrams { get; init; }

    /// <summary>
    /// Total gross (scale) weight in grams for gold — sum over all gold GramBased products.
    /// This is the physical weight a jeweler reads on the scale, before purity is applied.
    /// </summary>
    public decimal TotalGrossGoldGrams { get; init; }

    /// <summary>
    /// Total gross (scale) weight in grams for silver — sum over all silver GramBased products.
    /// </summary>
    public decimal TotalGrossSilverGrams { get; init; }

    /// <summary>
    /// Number of active products that contribute nothing to the weight totals — FixedCost
    /// products, or GramBased products missing purity, metal type, or gross weight.
    /// Surfaced as a note so the gap between product count and weight totals is never silent.
    /// </summary>
    public int TotalWeightlessProducts { get; init; }

    /// <summary>Number of active FixedCost products (no metal weight/purity).</summary>
    public int TotalFixedCostProducts { get; init; }

    /// <summary>Gold product distribution by karat level.</summary>
    public List<PurityDistributionDto> GoldPurityDistribution { get; init; } = [];

    /// <summary>Silver product distribution by ayar level.</summary>
    public List<PurityDistributionDto> SilverPurityDistribution { get; init; } = [];

    /// <summary>Product distribution by category (all pricing modes).</summary>
    public List<CategoryDistributionDto> CategoryDistribution { get; init; } = [];

    /// <summary>
    /// Product distribution by store (all pricing modes).
    /// Only populated when querying all stores (StoreId filter = null).
    /// </summary>
    public List<StoreDistributionDto> StoreDistribution { get; init; } = [];
}

/// <summary>
/// Product distribution statistics for a specific purity level (gold karat or silver ayar).
/// Used for both <see cref="TenantReportDto.GoldPurityDistribution"/> and <see cref="TenantReportDto.SilverPurityDistribution"/>.
/// </summary>
public record PurityDistributionDto
{
    /// <summary>Purity integer value (8/10/14/18/22/24 for gold; 800/835/925/999 for silver).</summary>
    public int Purity { get; init; }

    /// <summary>Number of products with this purity level.</summary>
    public int ProductCount { get; init; }

    /// <summary>Total pure metal in grams for this purity level (NetWeight × fineness).</summary>
    public decimal PureMetalGrams { get; init; }

    /// <summary>Total gross (scale) weight in grams for this purity level.</summary>
    public decimal GrossWeightGrams { get; init; }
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

    /// <summary>Number of products in this category (all pricing modes).</summary>
    public int ProductCount { get; init; }

    /// <summary>Total pure gold in grams for this category.</summary>
    public decimal PureGoldGrams { get; init; }

    /// <summary>Total pure silver in grams for this category.</summary>
    public decimal PureSilverGrams { get; init; }

    /// <summary>Total gross (scale) gold weight in grams for this category.</summary>
    public decimal GrossGoldGrams { get; init; }

    /// <summary>Total gross (scale) silver weight in grams for this category.</summary>
    public decimal GrossSilverGrams { get; init; }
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

    /// <summary>Number of products in this store (all pricing modes).</summary>
    public int ProductCount { get; init; }

    /// <summary>Total pure gold in grams for this store.</summary>
    public decimal PureGoldGrams { get; init; }

    /// <summary>Total pure silver in grams for this store.</summary>
    public decimal PureSilverGrams { get; init; }

    /// <summary>Total gross (scale) gold weight in grams for this store.</summary>
    public decimal GrossGoldGrams { get; init; }

    /// <summary>Total gross (scale) silver weight in grams for this store.</summary>
    public decimal GrossSilverGrams { get; init; }
}
