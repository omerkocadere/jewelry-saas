namespace KuyumSmart.Application.Reports.Common;

/// <summary>
/// Tenant report dashboard data containing product statistics and distributions.
/// </summary>
/// <remarks>
/// <b>Every has figure here is the valuation has</b> — net weight × (milyem + işçilik), the figure a fiş
/// counts a piece at, <see cref="DailyAdded"/> included. The rule lives in <c>StockValuation</c> and every
/// figure on this record is an aggregate over it. This response is TenantAdmin/SuperAdmin only, which is
/// what allows it to carry a figure with işçilik inside it — see
/// <see cref="GetTenantReport.GetTenantReportQuery"/>.
/// </remarks>
public record TenantReportDto
{
    /// <summary>Total number of active products (all pricing modes).</summary>
    public int TotalProducts { get; init; }

    /// <summary>
    /// Has altın the tenant's gold stock counts for, in grams — the sum of every valued gold GramBased
    /// product's own has.
    /// </summary>
    /// <remarks>
    /// <para><b>İşçilik is in it, and that is the tenant's decision:</b> <i>"stoğumuzdaki ürünler için
    /// işçilik, ürünün fiziksel hasıyla birlikte hareket eden yapıdadır — stoğumuzda ne kadar Has var
    /// diye bakarken bu işçiliği de dahil edip görmek isteriz."</i> A 14K ring of 2,00 g carrying 272
    /// milyem of labour counts for <c>(0,272 + 0,585) × 2,00 = 1,714</c> g, which is what a fiş will
    /// count it at the day it leaves. Its 1,170 g of physical metal is a different question, and
    /// <b>no screen asks it</b> — Varlıklarım counts the shelves in this same valuation has
    /// (<c>AssetsDto.FineGoldGrams</c>) so that its drawer half, which carries no işçilik, may be added
    /// to them under one heading. The two figures are deliberately never printed side by side: the
    /// difference is the tenant's own labour, and beside each other it reads as a standing loss on every
    /// piece.</para>
    ///
    /// <para><b>Short by whatever could not be valued.</b> A card missing a purity, a weight or an
    /// işçilik contributes nothing rather than nought — see <see cref="TotalIncompleteProducts"/>, which
    /// is the honest remainder and never an addend.</para>
    /// </remarks>
    public decimal TotalFineCostGoldGrams { get; init; }

    /// <summary>
    /// Has gümüş the tenant's silver stock counts for, in grams — the silver twin of
    /// <see cref="TotalFineCostGoldGrams"/>, and never converted into it.
    /// </summary>
    /// <remarks>
    /// A 925 bracelet of 40 g with 120 milyem of labour counts for <c>(0,120 + 0,925) × 40 = 41,800</c> g
    /// of has gümüş. No rate turns that into gold, and nothing on this response tries: a silver fiş
    /// settles in has gümüş exactly as a gold one settles in has altın.
    /// </remarks>
    public decimal TotalFineCostSilverGrams { get; init; }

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
    /// purity, metal, weight or işçilik that would put them in a total.
    /// </summary>
    /// <remarks>
    /// <para><b>A fault, and only a fault.</b> This used to count FixedCost products too, which put a
    /// watch and a half-filled product record behind one apologetic sentence: the note read the same
    /// whether the tenant owned something that legitimately has no gold in it or had forgotten an ayar,
    /// and only one of those is worth walking to the shelf for. A watch is stock and says so through
    /// <see cref="TotalFixedCostProducts"/> and its own card; what is left here is a record somebody
    /// has to finish.</para>
    ///
    /// <para><b>İşçilik joined the list when the has figures started spending it.</b> A gram-priced piece
    /// with no milyem of labour on file has no valuation has at all — <c>ProductCost.PureGoldOf</c>
    /// returns null for it — and counting it at its bare hallmark would report one row under a different
    /// rule from every other row on the page. The validator requires an işçilik on every write, so this
    /// only ever catches a row that predates it or arrived through an import.</para>
    ///
    /// <para><b>Never an addend.</b> These pieces hold real metal and contribute none of it; the count is
    /// the remainder the totals are short by, exactly as <c>ShelfAssetsDto.IncompleteProductCount</c> is
    /// on the Varlıklarım screen.</para>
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
    /// below thirty, so a tenant open a week is not measured over a week.
    /// </summary>
    /// <remarks>
    /// On the wire because the client divides that count into a per-month selling rate, and a rate
    /// needs both halves. Held as a constant on each side instead, the two drift silently: nothing
    /// fails, every months-of-cover figure is simply wrong, and so is the alert strip that counts
    /// criticals from them.
    /// <para>
    /// Which is exactly what happened while this was pinned at 90 on the server too. A tenant
    /// trading for 73 days had its rates divided by three months, so every category read about a
    /// quarter more cover than it had — the tenant's most critical line showed 1.4 months against a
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
    /// <para><b>The valuation has, like everything else here, because of what it is drawn against.</b> The
    /// client plots it opposite <see cref="SalesDayDto"/> in one "what came in against what went out"
    /// chart, and that series carries what each fiş sealed its pieces at. Two bars in one pair have to be
    /// the same substance: nominal on the intake side only, a tenant that took in exactly what it sold would
    /// read as emptying out by its own labour bill every week. Pinned by <c>StockFlowPairingTests</c>.</para>
    ///
    /// <para><b>Why this lives on the inventory report and not the sales one.</b> Taking stock in is an
    /// inventory event: <c>CreateProductCommand</c> drops <see cref="CacheTags.TenantReport"/> and
    /// deliberately not <see cref="CacheTags.SalesReport"/>. Putting the intake series on the sales
    /// response would have made every product a jeweler enters invalidate the sales report too —
    /// exactly the cold-cache problem splitting those two tags exists to prevent.</para>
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

    /// <inheritdoc cref="TenantReportDto.TotalFineCostGoldGrams"/>
    public decimal FineCostGoldGrams { get; init; }

    /// <inheritdoc cref="TenantReportDto.TotalFineCostSilverGrams"/>
    public decimal FineCostSilverGrams { get; init; }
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

    /// <summary>
    /// Has this purity level's stock counts for, in the metal of the list it came off —
    /// <c>NetWeight × (fineness + işçilik)</c>, summed over the level's valued pieces.
    /// </summary>
    /// <remarks>
    /// Named for the figure rather than for the metal, because the list already says which metal it is:
    /// a row on <see cref="TenantReportDto.GoldPurityDistribution"/> is has altın and a row on
    /// <see cref="TenantReportDto.SilverPurityDistribution"/> is has gümüş. See
    /// <see cref="TenantReportDto.TotalFineCostGoldGrams"/> for what is in the figure and what is not.
    /// </remarks>
    public decimal FineCostGrams { get; init; }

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

    /// <inheritdoc cref="TenantReportDto.TotalFineCostGoldGrams"/>
    public decimal FineCostGoldGrams { get; init; }

    /// <inheritdoc cref="TenantReportDto.TotalFineCostSilverGrams"/>
    public decimal FineCostSilverGrams { get; init; }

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

    /// <inheritdoc cref="TenantReportDto.TotalFineCostGoldGrams"/>
    public decimal FineCostGoldGrams { get; init; }

    /// <inheritdoc cref="TenantReportDto.TotalFineCostSilverGrams"/>
    public decimal FineCostSilverGrams { get; init; }

    /// <summary>Total gross (scale) gold weight in grams for this store.</summary>
    public decimal GrossGoldGrams { get; init; }

    /// <summary>Total gross (scale) silver weight in grams for this store.</summary>
    public decimal GrossSilverGrams { get; init; }
}
