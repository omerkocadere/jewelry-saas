using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// The tenant's price rules for a barcoded piece: the lines its agreed price is judged against, and the
/// latitude staff are allowed under the label.
/// </summary>
/// <remarks>
/// <para><b>Sold on a fiş.</b> The till and the product screen's quick sale both send
/// <c>CompleteSaleDocumentCommand</c>, which is the one caller. A new way of selling a piece goes
/// through that command rather than calling this from beside it; a price control only one path
/// enforces is not a control.</para>
///
/// <para><b>Arithmetic only.</b> <see cref="LinesFor"/> works over figures the caller already holds —
/// the fiş has one sealed has rate and one rate board for the whole basket, and must not fetch either
/// per line. The judgement itself is <see cref="SalePolicy"/>.</para>
///
/// <para><b>The errors are <c>SaleErrors</c>, deliberately.</b> They are codes about selling —
/// <c>Sale.Price.*</c> — and are localized under those keys in all three catalogues.</para>
/// </remarks>
internal static class ProductPriceGuard
{
    /// <summary>
    /// The two lines this piece's price is judged against: its label, and what it cost the tenant.
    /// </summary>
    /// <param name="pureGoldRate">
    /// The has gram rate the caller is sealed at, in <paramref name="costCtx"/>'s currency.
    /// </param>
    /// <param name="costCtx">
    /// The rate board, for the pieces has cannot describe. <c>null</c> when the caller established
    /// that its basket holds none — see <c>CompleteSaleDocumentCommand.ProductCostRatesAsync</c>.
    /// </param>
    /// <remarks>
    /// <para><b>Money, worked out from the product's own fields, and not from the has columns beside
    /// it.</b> Those are rounded to three decimals before they are stored, and a label rebuilt by
    /// multiplying them back by the rate lands a few lira above the one the product screen printed from
    /// the same milyem and weight. At the default latitude of zero the floor <i>is</i> the label, so
    /// that difference refused a seller who typed exactly what the screen said.</para>
    ///
    /// <para>A gram-based gold piece is costed at the caller's own sealed has rate. A fiş is sealed at
    /// the market's has alış and never at the tenant's own has fiyatı, so that rate is the reading the
    /// label itself was priced from (<c>GetMetalGramRateAsync</c> routes through the same call product
    /// pricing uses): the label and the floor under it cannot disagree, and asking the board again would
    /// only price one line off a second instant. Everything else — silver, a fixed-cost piece — needs
    /// the board.</para>
    /// </remarks>
    public static PriceLines LinesFor(Product product, decimal? pureGoldRate, PriceCalculationContext? costCtx) =>
        PriceLines.ForProduct(MoneyCostOf(product, pureGoldRate, costCtx), product.ProfitMargin);

    /// <summary>The tenant's latitude for staff, or zero when it has never set one.</summary>
    /// <remarks>
    /// Never read for an owner — <see cref="SalePolicy"/> binds them to the red line alone — so the
    /// question is asked here rather than at the call site, and an owner's sale costs no query at all.
    /// </remarks>
    public static async Task<decimal> SellerLatitudeAsync(
        IApplicationDbContext context,
        ICurrentUser currentUser,
        CancellationToken cancellationToken
    ) =>
        currentUser.IsAnyAdmin
            ? 0m
            : await context
                .TenantSettings.Select(s => (decimal?)s.SellerLatitudePercent)
                .FirstOrDefaultAsync(cancellationToken)
                ?? 0m;

    /// <summary>What the piece cost the tenant, in <paramref name="costCtx"/>'s money.</summary>
    private static decimal? MoneyCostOf(Product product, decimal? pureGoldRate, PriceCalculationContext? costCtx)
    {
        if (product is { PricingMode: PricingMode.GramBased, MetalType: MetalType.Gold })
        {
            return ProductCost.MoneyOf(
                product.PricingMode,
                product.Purity,
                product.NetWeight,
                product.Workmanship,
                product.FixedCost,
                pureGoldRate
            );
        }

        return costCtx is null ? null : ProductEnrichment.CostOf(product, costCtx);
    }
}
