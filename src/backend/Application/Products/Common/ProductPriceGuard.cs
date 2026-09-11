using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// The shop's price rules for a barcoded piece, in the one place both ways of selling one reach.
/// </summary>
/// <remarks>
/// <para><b>Why this exists.</b> A piece leaves the shelf by two doors — the till
/// (<c>CompleteSaleDocumentCommand</c>) and the quick sale on the product screen
/// (<c>MarkAsSoldCommand</c>) — and only the first one asked what the shop was prepared to take for
/// it. The second wrote <see cref="Product.MarkSold"/> straight from the price in the box, behind
/// <c>AnyTenantRolePolicy</c>: a seller refused a lira under their floor at the counter could sell the
/// same bracelet for a lira from the product screen, and nobody was asked anything. A control that one
/// screen enforces and another does not is not a control, so the rule moved here and both doors ask
/// it.</para>
///
/// <para><b>Split in two on purpose.</b> <see cref="LinesFor"/> is arithmetic over figures the caller
/// already holds — the till has a sealed has rate for the whole fiş and one rate context for the whole
/// basket, and must not fetch either per line. <see cref="JudgeAsync"/> is for the caller selling one
/// piece with no fiş around it, and fetches what that piece needs. The judgement itself is
/// <see cref="SalePolicy"/> in both, which is the part that must never be written twice.</para>
///
/// <para><b>The errors are <c>SaleErrors</c>, from a product handler, deliberately.</b> They are codes
/// about selling — <c>Sale.Price.*</c> — not about sale documents, and they are already localized under
/// those keys in all three catalogues. A parallel set for the other door would be the same three
/// sentences under different codes, which is the drift this whole file is here to end.</para>
/// </remarks>
internal static class ProductPriceGuard
{
    /// <summary>
    /// The two lines this piece's price is judged against: its label, and what it cost the shop.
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
    /// <para>A gram-based gold piece is costed at the caller's own sealed has rate — the rate it is
    /// priced off <i>is</i> the has rate (<c>GetMetalGramRateAsync</c> routes through the same call
    /// product pricing uses), so asking the board again would only price one line off a second instant.
    /// Everything else — silver, a fixed-cost piece — needs the board.</para>
    /// </remarks>
    public static PriceLines LinesFor(Product product, decimal? pureGoldRate, PriceCalculationContext? costCtx) =>
        PriceLines.ForProduct(MoneyCostOf(product, pureGoldRate, costCtx), product.ProfitMargin);

    /// <summary>
    /// What one piece may be sold for, asked of the shop's own figures — for a caller with no fiş.
    /// </summary>
    /// <param name="agreed">What the seller typed, in <paramref name="currency"/>.</param>
    /// <remarks>
    /// <para>Fetches the rate this one piece needs and nothing more: a gram-based gold piece costs
    /// itself from its own milyem against the has rate, and only silver and fixed-cost pieces send this
    /// to the board. <see cref="PriceRuling.Allowed"/> whenever nothing can price the piece at all —
    /// an uncosted piece has no line to be under, and inventing one would close the counter over a feed
    /// outage. That is <see cref="SalePolicy"/>'s own rule, reached by handing it a <c>null</c>.</para>
    /// </remarks>
    public static async Task<PriceRuling> JudgeAsync(
        IApplicationDbContext context,
        ICurrentUser currentUser,
        IExchangeRateService exchangeRates,
        Product product,
        decimal agreed,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        var lines = LinesFor(
            product,
            await HasRateAsync(exchangeRates, product, currency, cancellationToken),
            await CostRatesAsync(exchangeRates, product, currency, cancellationToken)
        );

        return SalePolicy.ForSale(
            agreed,
            lines.Label,
            lines.Red,
            await SellerLatitudeAsync(context, currentUser, cancellationToken),
            currentUser.IsAnyAdmin
        );
    }

    /// <summary>The shop's latitude for staff, or zero when it has never set one.</summary>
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
            : await context.TenantSettings.Select(s => (decimal?)s.SellerLatitudePercent).FirstOrDefaultAsync(
                cancellationToken
            ) ?? 0m;

    /// <summary>What the piece cost the shop, in <paramref name="costCtx"/>'s money.</summary>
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

    /// <summary>The has gram rate, for the pieces that cost themselves from their own milyem.</summary>
    private static async Task<decimal?> HasRateAsync(
        IExchangeRateService exchangeRates,
        Product product,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    ) =>
        product is { PricingMode: PricingMode.GramBased, MetalType: MetalType.Gold }
            ? (await exchangeRates.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, currency, cancellationToken))
                ?.Price
            : null;

    /// <summary>The rate board, and only for a piece that cannot answer its own cost without it.</summary>
    private static async Task<PriceCalculationContext?> CostRatesAsync(
        IExchangeRateService exchangeRates,
        Product product,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        if (ProductCost.PureGoldOf(product) is not null)
            return null;

        var metals = await exchangeRates.GetMetalRatesAsync(currency, cancellationToken);
        var conversions = await exchangeRates.GetConversionRatesAsync(currency, cancellationToken);

        return new PriceCalculationContext(metals, currency, conversions);
    }
}
