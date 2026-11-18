using KuyumSmart.Application.Common.Models;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Products.Common;

/// <summary>Static helpers for product price calculation and DTO enrichment, shared across query handlers.</summary>
public static class ProductEnrichment
{
    /// <summary>
    /// Calculates the display price based on pricing mode.
    /// Metal rates and conversion factors in <paramref name="ctx"/> are already denominated in the
    /// tenant's display currency — no intermediate TRY conversion is needed.
    /// </summary>
    /// <returns>
    /// The label, or <c>null</c> for a piece nothing prices right now — the rate its mode needs is unavailable, or the
    /// row is missing a field (<see cref="CostOf(ProductBaseDto, PriceCalculationContext)"/>). Never zero in its place:
    /// zero is a price, and a till handed one had to guess that it was not.
    /// </returns>
    /// <param name="profitMargin">Passed separately: nullable in <see cref="ProductDto"/> (nulled for non-owners), non-nullable in <see cref="ProductSummaryDto"/>.</param>
    /// <remarks>
    /// <b>Price is cost plus the margin, and cost is the whole formula.</b> The two pricing modes used
    /// to be spelled out here in full, each ending in its own <c>× profitMultiplier</c> — two copies of
    /// one rule, and the place a change lands in one mode and not the other. What differs between the
    /// modes is only which rate applies, so that is all <see cref="RateFor"/> decides;
    /// <see cref="ProductCost.MoneyOf"/> owns the arithmetic and <see cref="CostOf"/> is the same
    /// number the has-cost figures below are built from.
    ///
    /// <para>The label itself is <see cref="ProductCost.LabelOf"/> — the figure the fiş measures a seller's
    /// floor from (<c>PriceLines.ForProduct</c>), stated once for both. It rounds by the module's one rule:
    /// rounded half to even, the label printed a kuruş the counter never charged — and the label is the
    /// figure the till asks a zero-margin piece to be sold at, which the sale policy then compares with the
    /// cost.</para>
    /// </remarks>
    public static (decimal? Price, DisplayCurrency Currency) CalculatePrice(
        ProductBaseDto product,
        decimal profitMargin,
        PriceCalculationContext ctx
    ) => (CostOf(product, ctx) is { } cost ? ProductCost.LabelOf(cost, profitMargin) : null, ctx.DisplayCurrency);

    /// <summary>
    /// What the piece cost, in the display currency — the price before any margin.
    /// </summary>
    /// <returns><c>null</c> when the rate its mode needs is unavailable, or the row is missing a field.</returns>
    public static decimal? CostOf(ProductBaseDto product, PriceCalculationContext ctx) =>
        ProductCost.MoneyOf(
            product.PricingMode,
            product.Purity,
            product.NetWeight,
            product.Workmanship,
            product.FixedCostInfo?.Cost,
            RateFor(product, ctx)
        );

    /// <summary>
    /// What the piece cost, in the display currency — the <see cref="Product"/> twin of
    /// <see cref="CostOf(ProductBaseDto, PriceCalculationContext)"/>.
    /// </summary>
    /// <remarks>
    /// The write path holds entities, the read path holds projections, and both have to agree about
    /// what a piece cost — a fiş that costed a ring differently from the card it was sold off would be
    /// a discrepancy nobody could explain from either screen.
    /// </remarks>
    public static decimal? CostOf(Product product, PriceCalculationContext ctx) =>
        ProductCost.MoneyOf(
            product.PricingMode,
            product.Purity,
            product.NetWeight,
            product.Workmanship,
            product.FixedCost,
            RateFor(product.PricingMode, product.MetalType, product.FixedCostCurrency, ctx)
        );

    /// <summary>
    /// Fills <see cref="ProductBaseDto.FineCost"/>: a gram-based piece's cost and target in the has of its
    /// own metal.
    /// </summary>
    /// <remarks>
    /// <para><b>One route, rate-free, the fiş's own.</b> A gold piece is costed straight from its milyem —
    /// <c>(0.100 + 0.585) × 2.00 = 1.370</c> has — and a silver one the same way in has gümüş. A
    /// fixed-cost piece gets nothing: it has no has, and dividing its money cost (or a silver piece's) by
    /// the gold rate printed gold the tenant never owned, a has no fiş would ever count.</para>
    ///
    /// <para>Fills unconditionally. Who may read the result is <see cref="ProductConfidentiality"/>'s
    /// question and is asked once, after every enrichment: the price calculation needs the margin
    /// whether or not the caller may see it, and a gate here would be the third place the same rule
    /// was written — which is how the scan path came to answer it differently from the other two.</para>
    /// </remarks>
    public static void EnrichFineCost(ProductBaseDto dto, decimal profitMargin) =>
        dto.FineCost =
            ProductCost.FineOf(dto.PricingMode, dto.MetalType, dto.Purity, dto.NetWeight, dto.Workmanship)
                is (var metal, var cost)
            && ProductCost.MetalShareOf(dto.Purity, dto.NetWeight) is { } inMetal
                ? new ProductFineCostDto(
                    metal.ToSettlementUnit(),
                    cost,
                    ProductCost.TargetFineOf(cost, profitMargin),
                    inMetal,
                    cost - inMetal
                )
                : null;

    /// <summary>The rate this product's pricing mode is denominated against.</summary>
    private static decimal? RateFor(ProductBaseDto product, PriceCalculationContext ctx) =>
        RateFor(product.PricingMode, product.MetalType, product.FixedCostInfo?.Currency, ctx);

    /// <inheritdoc cref="RateFor(ProductBaseDto, PriceCalculationContext)"/>
    private static decimal? RateFor(
        PricingMode mode,
        MetalType? metal,
        DisplayCurrency? fixedCostCurrency,
        PriceCalculationContext ctx
    ) =>
        (mode, fixedCostCurrency) switch
        {
            (PricingMode.GramBased, _) => GetMetalRate(metal, ctx),
            (PricingMode.FixedCost, { } currency) => ctx.ConversionRates.GetValueOrDefault(currency),
            _ => null,
        };

    /// <summary>
    /// Localizes <see cref="ProductBaseDto.CategoryName"/> using <see cref="ProductBaseDto.CategoryCode"/>.
    /// </summary>
    public static void EnrichCategoryName(ProductBaseDto dto, ILocalizer localizer)
    {
        dto.CategoryName = localizer[$"Category.{dto.CategoryCode}.Name", dto.CategoryName];
    }

    /// <summary>
    /// Sets <see cref="ProductDto.MetalRateDisplay"/> and <see cref="ProductDto.MetalRateProvider"/>
    /// from context rates. No-op for FixedCost products (fields remain null).
    /// The metal rate in the context is already in the tenant's display currency —
    /// no conversion needed.
    /// </summary>
    public static void EnrichMetalRateDisplay(ProductDto dto, PriceCalculationContext ctx)
    {
        if (dto.PricingMode != PricingMode.GramBased)
            return;

        // Validator enforces MetalType is required for GramBased on writes.
        // Degrade gracefully for any stale data rather than failing the read.
        if (!dto.MetalType.HasValue)
            return;

        var rateInfo = dto.MetalType == MetalType.Gold ? ctx.Gold : ctx.Silver;
        if (rateInfo is null)
            return;

        dto.MetalRateDisplay = Math.Round(rateInfo.Price, 3);

        // The feed's name, not a display label. Abbreviating it here ("AK") put a vendor's initials in
        // an API field and left the client no way to render it in its own language.
        dto.MetalRateProvider = rateInfo.Source.ToString();
    }

    /// <summary>Enriches <see cref="ProductDto"/> with CloudFront signed image URLs for detail views.</summary>
    /// <remarks>
    /// Small and Large are always populated. Medium is left null (detail/edit views use Small + Large only).
    /// Images arrive pre-sorted by <c>DisplayOrder</c> (ascending) from Mapster projection.
    /// URLs are signed with a daily-snap expiry.
    /// </remarks>
    public static void EnrichDetailImages(ProductDto dto, ICloudFrontSigningService cfSigningService) =>
        SignDetailImages(dto.Images, cfSigningService);

    /// <summary>
    /// Signs Small + Large CloudFront URLs on a bare image list — the shared step behind
    /// <see cref="EnrichDetailImages"/> and write handlers that return a product's gallery directly
    /// (e.g. AI Studio's link/replace) without re-querying the whole product just to sign its images.
    /// </summary>
    public static void SignDetailImages(IEnumerable<ProductImageDto> images, ICloudFrontSigningService cfSigningService)
    {
        foreach (var img in images)
        {
            var urls = cfSigningService.GetSignedImageUrls(img.ImageKey);
            img.SmallUrl = urls.Small;
            img.LargeUrl = urls.Large;
        }
    }

    /// <summary>
    /// Returns the metal gram rate in the display currency from the context.
    /// Returns null if the rate is unavailable.
    /// </summary>
    private static decimal? GetMetalRate(MetalType? metalType, PriceCalculationContext ctx) =>
        metalType switch
        {
            MetalType.Gold => ctx.Gold?.Price,
            MetalType.Silver => ctx.Silver?.Price,
            _ => null,
        };
}
