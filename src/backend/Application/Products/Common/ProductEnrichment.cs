using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>Static helpers for product price calculation and DTO enrichment, shared across query handlers.</summary>
public static class ProductEnrichment
{
    /// <summary>
    /// Calculates the display price based on pricing mode.
    /// Metal rates and conversion factors in <paramref name="ctx"/> are already denominated in the
    /// tenant's display currency — no intermediate TRY conversion is needed.
    /// Returns (0, ctx.DisplayCurrency) when required rates are unavailable.
    /// </summary>
    /// <param name="profitMargin">Passed separately: nullable in <see cref="ProductDto"/> (nulled for non-owners), non-nullable in <see cref="ProductSummaryDto"/>.</param>
    /// <remarks>
    /// <b>Price is cost plus the margin, and cost is the whole formula.</b> The two pricing modes used
    /// to be spelled out here in full, each ending in its own <c>× profitMultiplier</c> — two copies of
    /// one rule, and the place a change lands in one mode and not the other. What differs between the
    /// modes is only which rate applies, so that is all <see cref="RateFor"/> decides;
    /// <see cref="ProductCost.MoneyOf"/> owns the arithmetic and <see cref="CostOf"/> is the same
    /// number the has-cost figures below are built from.
    /// </remarks>
    public static (decimal Price, DisplayCurrency Currency) CalculatePrice(
        ProductBaseDto product,
        decimal profitMargin,
        PriceCalculationContext ctx
    ) =>
        CostOf(product, ctx) is { } cost
            ? (Math.Round(cost * (1 + profitMargin / 100m), 2), ctx.DisplayCurrency)
            : (0m, ctx.DisplayCurrency);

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
    /// Fills <see cref="ProductBaseDto.CostPureGoldGrams"/> and
    /// <see cref="ProductBaseDto.TargetPureGoldGrams"/>.
    /// </summary>
    /// <remarks>
    /// <para><b>Two routes, and the short one is exact.</b> A gram-based gold piece is costed straight
    /// from its own milyem — <c>(0.100 + 0.585) × 2.00 = 1.370</c> — with no rate in the expression at
    /// all. Everything else (silver, fixed cost) has a money cost and no intrinsic has weight, so it
    /// crosses at the day's has rate and comes back <c>null</c> while the feed is down.</para>
    ///
    /// <para>Routing gold through the money bridge too would have been one line shorter and wrong in a
    /// way nothing catches: the gram rate a gold piece is priced off <i>is</i> the has rate, so the
    /// bridge multiplies and divides by the same number and pays two roundings for the privilege.</para>
    /// </remarks>
    /// <param name="showsCost">
    /// False for a caller who may not see what the shop paid. The two figures are then left null, the
    /// same shape the public scan path produces — the component that renders them draws nothing rather
    /// than a zero, which would read as a piece that cost nothing.
    /// </param>
    public static void EnrichPureGoldCost(
        ProductBaseDto dto,
        decimal profitMargin,
        PriceCalculationContext ctx,
        bool showsCost
    )
    {
        if (!showsCost)
        {
            dto.CostPureGoldGrams = null;
            dto.TargetPureGoldGrams = null;
            return;
        }

        dto.CostPureGoldGrams =
            ProductCost.PureGoldOf(dto.PricingMode, dto.MetalType, dto.Purity, dto.NetWeight, dto.Workmanship)
            ?? PureGoldFromMoney(dto, ctx);

        dto.TargetPureGoldGrams = ProductCost.TargetPureGoldOf(dto.CostPureGoldGrams, profitMargin);
    }

    /// <summary>The money cost expressed in has, for the pieces that carry no fine gold of their own.</summary>
    private static decimal? PureGoldFromMoney(ProductBaseDto dto, PriceCalculationContext ctx) =>
        CostOf(dto, ctx) is { } money && ctx.Gold?.Price is > 0m and { } hasRate
            ? Math.Round(money / hasRate, 3, MidpointRounding.AwayFromZero)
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
