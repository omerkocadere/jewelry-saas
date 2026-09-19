using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Reports.GetTenantReport;

/// <summary>
/// What one piece on the shelf counts for in has — the projection every stock aggregate on the tenant
/// dashboard composes on.
/// </summary>
/// <remarks>
/// <para><b>The valuation has, not the metal inside the piece.</b> A gram-priced piece counts for
/// <c>NetGram × (Milyem + İşçilik)</c>, which is the figure <see cref="ProductCost.PureGoldOf(Product)"/>
/// returns and therefore the figure a fiş counts that piece at when it leaves the shop
/// (<c>FineValuation.OfProduct</c>). The shop's own words for why: <i>"stoğumuzdaki ürünler için işçilik,
/// ürünün fiziksel hasıyla birlikte hareket eden yapıdadır"</i> — the labour travels with the metal, so
/// the case is counted with it in.</para>
///
/// <para><b>Deliberately not <c>AssetsDto.PureGoldGrams</c>.</b> The Varlıklarım screen answers
/// "mağazada toplam kaç gram altınım var" and has to answer it in physical metal, because it adds the
/// shelves to the drawers, where hurda and sarrafiye are weighed and counted. Two screens, two
/// questions: that one is the metal, this one is the has the shop counts its stock at, and the second
/// is the larger of the two by the shop's whole labour bill. Neither may be summed into the other.</para>
///
/// <para><b>Mirrored by hand, and pinned.</b> <c>KaratExtensions.GetFineness()</c> is a dictionary
/// lookup EF cannot translate, so the fineness table is spelled as a ternary chain — the same compromise
/// <c>GetSalesReportQueryHandler.Measure</c> makes, for the same reason. What keeps the two spellings
/// honest is <c>StockValuationTests</c>: it runs this projection over one product per hallmark and
/// asserts every row against <see cref="ProductCost"/> itself, so a karat added to the enum and
/// forgotten here fails rather than silently reporting no has.</para>
///
/// <para><b>Unvalued is <c>null</c>, never zero</b>, all the way through: <c>SUM</c> skips nulls, so a
/// card nobody finished lowers no total instead of pulling one down as if the piece were free. How many
/// such cards there are is reported on its own, through <see cref="ValuedStock.Incomplete"/> — the same
/// shape the shelf half of the Varlıklarım screen uses (<c>ShelfAssetsDto.IncompleteProductCount</c>):
/// sum what is valued, and say plainly what could not be.</para>
///
/// <para><b>Silver is has gümüş and never crosses into gold.</b> Two independent columns, chosen by the
/// row's own metal, because no rate converts one register into the other — the mistake
/// <c>PureMetal.GoldGrams</c> carries a warning about.</para>
/// </remarks>
internal static class StockValuation
{
    /// <summary>
    /// One product reduced to what the dashboard's stock figures are read from: its grouping keys, and
    /// what it counts for in each register.
    /// </summary>
    /// <remarks>
    /// One wide projection rather than a narrow one per aggregation, because EF prunes the members a
    /// given aggregation never reads — the shelf-age and count queries pay for neither the category nor
    /// the store join. That pruning is a query-pipeline behaviour rather than a language guarantee, so
    /// it is pinned in <c>StockValuationTests</c> rather than trusted, exactly as the sales report's own
    /// wide projection is.
    /// </remarks>
    internal sealed class ValuedStock
    {
        public int CategoryId { get; init; }

        public string CategoryName { get; init; } = string.Empty;

        public int StoreId { get; init; }

        public string StoreName { get; init; } = string.Empty;

        public PricingMode PricingMode { get; init; }

        public MetalType? MetalType { get; init; }

        public Karat? Purity { get; init; }

        public DateTimeOffset Created { get; init; }

        /// <summary>
        /// The card is priced by gram and missing a field one of this report's totals needs.
        /// </summary>
        /// <remarks>
        /// <b>A fault, and only a fault.</b> A fixed-cost piece is excluded by the mode test: a watch
        /// carries no metal by its nature and is stock, not a gap. İşçilik joins the list because the
        /// has figure now spends it — a piece with no milyem of labour on file has no has at all, and
        /// counting it at its hallmark alone would quietly report a different rule for that one row.
        /// </remarks>
        public bool Incomplete { get; init; }

        /// <summary>Scale weight, when the row carries a gold hallmark. Physics, so no labour in it.</summary>
        public decimal? GrossGold { get; init; }

        /// <inheritdoc cref="GrossGold"/>
        public decimal? GrossSilver { get; init; }

        /// <summary>
        /// Has altın the piece counts for, unrounded — <c>null</c> for anything that is not a valued
        /// gold piece.
        /// </summary>
        /// <remarks>
        /// Unrounded on purpose: the caller rounds its own sum once, with
        /// <c>ValuationMath.RoundFineGrams</c>, rather than accumulating a rounding per row. Rounded
        /// here instead, a thousand-piece case would carry a thousand roundings into one headline.
        /// </remarks>
        public decimal? FineGold { get; init; }

        /// <inheritdoc cref="FineGold"/>
        public decimal? FineSilver { get; init; }
    }

    /// <summary>Values <paramref name="stock"/> piece by piece, in SQL.</summary>
    /// <remarks>
    /// <para><b>One chain over every hallmark, and the metal picks the column.</b> Written per metal
    /// instead, the table would be spelled twice and the two copies would be the thing that drifts. This
    /// arrangement is also the one that reproduces <see cref="ProductCost"/> exactly rather than
    /// approximately: there too the fineness comes from the hallmark on the card and the metal decides
    /// which of the two methods answers, so a row whose hallmark belongs to the other metal — 925 filed
    /// as gold, which the validator refuses on every write — is valued the same way on both sides. A
    /// stricter opinion here would be a second rule, and the dashboard's job is to agree with the fiş,
    /// not to out-argue it.</para>
    ///
    /// <para><b>Two stages, so the chain appears once.</b> EF collapses consecutive projections into one
    /// <c>SELECT</c>, so the split costs nothing at the database.</para>
    ///
    /// <para>The nullable arithmetic does the rest of the work: an unknown hallmark, a missing net weight
    /// or a missing işçilik propagates to <c>null</c> on its own, with no guard to keep in step with the
    /// fields it guards.</para>
    /// </remarks>
    internal static IQueryable<ValuedStock> Measure(IQueryable<Product> stock) =>
#pragma warning disable S3358 // EF LINQ expression trees require flat ternary chains
        stock
            .Select(p => new
            {
                p.CategoryId,
                CategoryName = p.Category!.Name ?? string.Empty,
                p.StoreId,
                StoreName = p.Store!.Name ?? string.Empty,
                p.PricingMode,
                p.MetalType,
                p.Purity,
                p.Created,
                p.GrossWeight,
                Incomplete =
                    p.PricingMode == PricingMode.GramBased
                    && (
                        p.MetalType == null
                        || p.Purity == null
                        || p.GrossWeight == null
                        || p.NetWeight == null
                        || p.Workmanship == null
                    ),
                // `ProductCost.FinenessWithLabour(purity, workmanship) * netWeight`, in SQL:
                // KaratExtensions.GetFineness() is a FrozenDictionary lookup EF cannot translate, so the
                // table is mirrored as a chain and pinned against the dictionary itself by
                // StockValuationTests.
                Fine = p.PricingMode == PricingMode.GramBased
                    ? (
                        (
                            p.Purity == Karat.Karat8 ? KaratFineness.Karat8Fineness
                            : p.Purity == Karat.Karat10 ? KaratFineness.Karat10Fineness
                            : p.Purity == Karat.Karat14 ? KaratFineness.Karat14Fineness
                            : p.Purity == Karat.Karat18 ? KaratFineness.Karat18Fineness
                            : p.Purity == Karat.Karat21 ? KaratFineness.Karat21Fineness
                            : p.Purity == Karat.Karat22 ? KaratFineness.Karat22Fineness
                            : p.Purity == Karat.Karat24 ? KaratFineness.Karat24Fineness
                            : p.Purity == Karat.Silver800 ? KaratFineness.Silver800Fineness
                            : p.Purity == Karat.Silver835 ? KaratFineness.Silver835Fineness
                            : p.Purity == Karat.Silver925 ? KaratFineness.Silver925Fineness
                            : p.Purity == Karat.Silver999 ? KaratFineness.Silver999Fineness
                            : (decimal?)null
                        ) + p.Workmanship
                    ) * p.NetWeight
                    : null,
            })
            .Select(x => new ValuedStock
            {
                CategoryId = x.CategoryId,
                CategoryName = x.CategoryName,
                StoreId = x.StoreId,
                StoreName = x.StoreName,
                PricingMode = x.PricingMode,
                MetalType = x.MetalType,
                Purity = x.Purity,
                Created = x.Created,
                Incomplete = x.Incomplete,
                // Gross weight needs a hallmark rather than a valuation: it is the row's own scale
                // reading, and it belongs in whichever purity bucket the row renders in. A piece with an
                // ayar but no net weight still has a weight on the scale.
                GrossGold = x.MetalType == MetalType.Gold && x.Purity != null ? x.GrossWeight : null,
                GrossSilver = x.MetalType == MetalType.Silver && x.Purity != null ? x.GrossWeight : null,
                FineGold = x.MetalType == MetalType.Gold ? x.Fine : null,
                FineSilver = x.MetalType == MetalType.Silver ? x.Fine : null,
            });
#pragma warning restore S3358
}
