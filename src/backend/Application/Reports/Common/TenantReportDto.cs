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
    /// Number of active products whose own record is incomplete — priced by gram, and missing the
    /// purity, metal or weight that would put them in a total.
    /// </summary>
    /// <remarks>
    /// <b>A fault, and only a fault.</b> This used to count FixedCost products too, which put a watch
    /// and a half-filled product record behind one apologetic sentence: the note read the same
    /// whether the shop owned something that legitimately has no gold in it or had forgotten an ayar,
    /// and only one of those is worth walking to the shelf for. A watch is stock and says so through
    /// <see cref="TotalFixedCostProducts"/> and its own card; what is left here is a record somebody
    /// has to finish.
    /// </remarks>
    public int TotalIncompleteProducts { get; init; }

    /// <summary>Number of active FixedCost products (no metal weight/purity).</summary>
    public int TotalFixedCostProducts { get; init; }

    /// <summary>Gold product distribution by karat level.</summary>
    public List<PurityDistributionDto> GoldPurityDistribution { get; init; } = [];

    /// <summary>Silver product distribution by ayar level.</summary>
    public List<PurityDistributionDto> SilverPurityDistribution { get; init; } = [];

    /// <summary>
    /// Product distribution by category (all pricing modes). Carries a row for every category that
    /// holds active stock <b>or</b> sold within the <see cref="RecentSalesDays"/> window, so a
    /// category that has sold out arrives with <c>ProductCount = 0</c> rather than vanishing. Rows
    /// therefore need filtering before they are used as a stock breakdown.
    /// </summary>
    public List<CategoryDistributionDto> CategoryDistribution { get; init; } = [];

    /// <summary>
    /// The window <see cref="CategoryDistributionDto.RecentSaleCount"/> was counted over, in days.
    /// Ninety for an established tenant, and the tenant's own age where that is shorter — but never
    /// below thirty, so a shop open a week is not measured over a week.
    /// </summary>
    /// <remarks>
    /// On the wire because the client divides that count into a per-month selling rate, and a rate
    /// needs both halves. Held as a constant on each side instead, the two drift silently: nothing
    /// fails, every months-of-cover figure is simply wrong, and so is the alert strip that counts
    /// criticals from them.
    /// <para>
    /// Which is exactly what happened while this was pinned at 90 on the server too. A tenant
    /// trading for 73 days had its rates divided by three months, so every category read about a
    /// quarter more cover than it had — the shop's most critical line showed 1.4 months against a
    /// true 1.16.
    /// </para>
    /// </remarks>
    public int RecentSalesDays { get; init; }

    /// <summary>
    /// Product distribution by store (all pricing modes).
    /// Only populated when querying all stores (StoreId filter = null).
    /// </summary>
    public List<StoreDistributionDto> StoreDistribution { get; init; } = [];

    /// <summary>
    /// Active stock split by how long it has been on the shelf. Always four buckets, oldest last,
    /// zero-filled — the client never has to reason about a missing band. Counts sum to
    /// <see cref="TotalProducts"/>.
    /// </summary>
    public List<StockAgeBucketDto> StockAgeBuckets { get; init; } = [];

    /// <summary>
    /// The twenty longest-standing active products, oldest first — two pages of the ten the client
    /// shows at a time. This is the dashboard's only actionable list — a jeweler can discount or melt
    /// these — rather than another chart.
    /// </summary>
    public List<StaleProductDto> OldestProducts { get; init; } = [];

    /// <summary>
    /// Stock taken in per day over the recent past, oldest first, <b>sparse</b> — only days
    /// something was added.
    /// </summary>
    /// <remarks>
    /// <b>Why this lives on the inventory report and not the sales one.</b> Taking stock in is an
    /// inventory event: <c>CreateProductCommand</c> drops <see cref="CacheTags.TenantReport"/> and
    /// deliberately not <see cref="CacheTags.SalesReport"/>. Putting the intake series on the sales
    /// response would have made every product a jeweler enters invalidate the sales report too —
    /// exactly the cold-cache problem splitting those two tags exists to prevent.
    ///
    /// <para>Counted on <c>Created</c> over all states, not just active stock: a piece added in
    /// March and sold in April was still taken in during March, and a series that erased it the day
    /// it sold could never be read against the sales series beside it.</para>
    /// </remarks>
    public List<InventoryDayDto> DailyAdded { get; init; } = [];
}

/// <summary>
/// One shelf-age band. Bounds travel as numbers, never as a formatted label: the response is cached
/// per tenant rather than per language.
/// </summary>
public record StockAgeBucketDto
{
    /// <summary>Inclusive lower bound, in days since the product was created.</summary>
    public int FromDays { get; init; }

    /// <summary>Inclusive upper bound. Null on the open-ended oldest band.</summary>
    public int? ToDays { get; init; }

    public int ProductCount { get; init; }
    public decimal PureGoldGrams { get; init; }
    public decimal PureSilverGrams { get; init; }
}

/// <summary>
/// A product that has been in stock the longest. Carries <see cref="Created"/> rather than an age in
/// days: the response is cached for half an hour, and a number of days baked in at cache-write time
/// would be the only stale field on the page. The client subtracts from its own clock.
/// </summary>
public record StaleProductDto
{
    public int Id { get; init; }

    public string Code { get; init; } = string.Empty;

    public string? ProductName { get; init; }

    public int CategoryId { get; init; }

    /// <summary>Category <b>code</b>, not name — the client localizes it from its own catalog.</summary>
    public string CategoryCode { get; init; } = string.Empty;

    public string StoreName { get; init; } = string.Empty;

    public DateTimeOffset Created { get; init; }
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

    /// <summary>
    /// Number of active products in this category (all pricing modes). Zero on a category that sold
    /// out inside the sales window — see <see cref="TenantReportDto.CategoryDistribution"/>.
    /// </summary>
    public int ProductCount { get; init; }

    /// <summary>
    /// Units of this category sold over <see cref="TenantReportDto.RecentSalesDays"/> — ninety days
    /// for an established tenant, fewer for a young one. Paired with <see cref="ProductCount"/> it
    /// answers the only stock question that matters — how long the shelf lasts at the current rate.
    /// </summary>
    /// <remarks>
    /// Deliberately here rather than derived from the sales report: that response folds categories
    /// past the top six into one "other" row, so the slow movers — exactly the ones a coverage
    /// figure exists to surface — would be unattributable. Unlike every other number on this record
    /// it counts sold products, not active ones.
    /// </remarks>
    public int RecentSaleCount { get; init; }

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
