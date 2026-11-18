using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Confidentiality;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Application.Products.ScanProduct;

/// <summary>
/// Unified barcode/QR scan endpoint, resolving a ShortCode, a CustomBarcode or a product Code alike.
/// </summary>
/// <remarks>
/// <para>Two lookups, and <see cref="ScanCodeType"/> decides only how far the first may reach: a Sqids
/// round-trip identifies a ShortCode and is answered by a PK seek, and everything else is a
/// tenant-scoped match on CustomBarcode or Code, in that order of priority.</para>
///
/// <para><b>The ShortCode seek is the one that can leave the tenant</b>, which is what serves a
/// public label opened on a stranger's phone — and exactly why it is taken only when the caller asked
/// for that reach with <see cref="ScanCodeType.AnyTenant"/>. See <see cref="ScanCodeType"/>.</para>
///
/// <para><b>The code names its tenant, and the piece is read in that tenant's scope</b>
/// (<see cref="IDataScopeRunner.InTenantAsync{T}"/>), whoever scans it: an anonymous phone has no scope of its
/// own, and another tenant's is not the piece's. The caller's own scope still serves what only an owner is
/// shown.</para>
///
/// <para><b>Priced live, or on a basket's rate lock.</b> The counter scans a piece into a basket and
/// sends the basket's lock, so every line of it comes off one rate copy. Without one — the product
/// list, a label opened on a stranger's phone — the price is the live one. Never cacheable.</para>
/// </remarks>
public sealed record ScanProductQuery(
    string Code,
    ScanCodeType CodeType = ScanCodeType.OwnTenant,
    Guid? RateLockId = null
) : IQuery<ProductDto>, IRateLocked;

internal sealed class ScanProductQueryHandler(
    IApplicationDbContext context,
    IShortCodeService shortCodeService,
    IExchangeRateService exchangeRateService,
    ICloudFrontSigningService cfSigningService,
    ICurrentUser currentUser,
    ILocalizer localizer,
    IDataScopeRunner scopes
) : IQueryHandler<ScanProductQuery, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(ScanProductQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
            return Result.Failure<ProductDto>(ProductErrors.ScanProductNotFound);

        var code = request.Code.Trim();

        // Sqids round-trip: a value that decodes cleanly is definitively a ShortCode, not a
        // CustomBarcode that happens to share the alphabet, so it is answered by a PK seek rather
        // than a string scan.
        //
        // It leaves the tenant only when the caller asked for that reach. `OwnTenant` still takes
        // the seek for a code that decodes to its own catalogue — which is what keeps a tenant's own QR
        // label resolving however it arrived, typed or swept into a focused box — and otherwise falls
        // through to the string match, where a stranger's ShortCode simply is not found.
        //
        // A SuperAdmin is the exception, because "own catalogue" is not a thing they have: their
        // TenantId is null, so scoping them to it refuses every ShortCode in the system rather than
        // narrowing anything. LookupByShortCodeAsync already treats them as trusted — they are
        // exempt from the public-visibility gate and keep the confidential fields — so leaving them
        // here would have made that branch unreachable by the caller it was written for.
        var mayLeaveOwnTenant = request.CodeType == ScanCodeType.AnyTenant || currentUser.IsSuperAdmin;

        if (
            shortCodeService.TryDecode(code, out int tenantId, out int productId)
            && (mayLeaveOwnTenant || currentUser.TenantId == tenantId)
        )
        {
            return await LookupByShortCodeAsync(tenantId, productId, cancellationToken);
        }

        return await LookupTenantScopedAsync(code, cancellationToken);
    }

    /// <summary>
    /// Point lookup on the IDs decoded from the ShortCode, in the scope of the tenant it names.
    /// One PK seek — no string matching, no ORDER BY.
    /// Applies public-visibility access rules for non-owner callers.
    /// </summary>
    private async Task<Result<ProductDto>> LookupByShortCodeAsync(
        int tenantId,
        int productId,
        CancellationToken cancellationToken
    )
    {
        var dto = await scopes.InTenantAsync(
            tenantId,
            services =>
                services
                    .GetRequiredService<IApplicationDbContext>()
                    .Products.OnlyScannable()
                    .Where(p => p.Id == productId)
                    .ProjectToType<ProductDto>()
                    .FirstOrDefaultAsync(cancellationToken)
        );

        if (dto is null)
            return Result.Failure<ProductDto>(ProductErrors.ScanProductNotFound);

        var isOwner = currentUser.IsAuthenticated && currentUser.TenantId == dto.TenantId;
        var isSuperAdmin = currentUser.IsSuperAdmin;

        if (
            !isSuperAdmin
            && !isOwner
            && dto
                is not {
                    State: ProductState.Active or ProductState.Sold,
                    IsPublic: true,
                    TenantAllowPublicProducts: true
                }
        )
        {
            return Result.Failure<ProductDto>(ProductErrors.ScanProductNotFound);
        }

        await EnrichDtoAsync(dto, (isOwner || isSuperAdmin) && currentUser.CanSeeProductCost, cancellationToken);

        dto.IsOwner = isOwner;

        if (isOwner)
            dto.AccessWarnings = GetOwnerWarnings(dto);

        // Fetched rather than fetched-and-stripped, unlike the enrichment above: this one costs a
        // query, and an anonymous scan of a sold piece is the common case on this endpoint. Ownership
        // decides whether it is answered at all — which fiş holds the piece is none of a stranger's
        // business, and it is every seller's, who needs it to hand the piece back.
        if (isOwner)
            await context.FillSaleAsync(dto, cancellationToken);

        // Two gates, because there are two questions. Ownership decides what a stranger sees — the
        // barcode, the sale block, the name of whoever rang it up.
        if (!isOwner && !isSuperAdmin)
            NullConfidentialFields(dto);

        return dto;
    }

    /// <summary>
    /// Tenant-scoped lookup on CustomBarcode then product Code. Tenant isolation is enforced by the
    /// EF Core global query filter.
    /// </summary>
    private async Task<Result<ProductDto>> LookupTenantScopedAsync(string code, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
            return Result.Failure<ProductDto>(ProductErrors.ScanRequiresAuthentication);

        if (currentUser.TenantId is null)
            return Result.Failure<ProductDto>(ProductErrors.ScanRequiresTenantContext);

        var query = context
            .Products.OnlyScannable()
            .Where(p => p.CustomBarcode == code || p.Code == code)
            .OrderBy(p => p.CustomBarcode == code ? 0 : 1); // CustomBarcode takes priority

        var dto = await query.ProjectToType<ProductDto>().FirstOrDefaultAsync(cancellationToken);

        if (dto is null)
            return Result.Failure<ProductDto>(ProductErrors.ScanProductNotFound);

        // Ownership is guaranteed by the global tenant filter, so the role is the whole question.
        await EnrichDtoAsync(dto, currentUser.CanSeeProductCost, cancellationToken);

        dto.IsOwner = true;
        dto.AccessWarnings = GetOwnerWarnings(dto);

        return dto;
    }

    /// <param name="showsCost">
    /// Whether this caller may see what the piece cost. Required rather than derived here: it is
    /// <c>isOwner &amp;&amp; IsAnyAdmin</c>, and ownership is a fact each lookup establishes its own
    /// way. A rival tenant's admin scanning a public QR is an admin and is not an owner.
    /// </param>
    private async Task EnrichDtoAsync(ProductDto dto, bool showsCost, CancellationToken cancellationToken)
    {
        var tenantCurrency = dto.TenantPreferredCurrency;
        var metalRatesTask = exchangeRateService.GetMetalRatesAsync(tenantCurrency, cancellationToken);
        var conversionRatesTask = exchangeRateService.GetConversionRatesAsync(tenantCurrency, cancellationToken);
        await Task.WhenAll(metalRatesTask, conversionRatesTask);

        var priceCtx = new PriceCalculationContext(metalRatesTask.Result, tenantCurrency, conversionRatesTask.Result);

        (dto.Price, dto.CurrencyCode) = ProductEnrichment.CalculatePrice(dto, dto.ProfitMargin ?? 0, priceCtx);
        // Filled unconditionally, then stripped by ProductConfidentiality once both callers have set
        // the flags it reads. Gating here would read as the tighter rule and be the looser one: this
        // method runs before either caller knows who is asking.
        ProductEnrichment.EnrichFineCost(dto, dto.ProfitMargin ?? 0);
        ProductEnrichment.EnrichMetalRateDisplay(dto, priceCtx);
        ProductEnrichment.EnrichCategoryName(dto, localizer);
        ProductEnrichment.EnrichDetailImages(dto, cfSigningService);

        // Last, and here rather than in the callers: both lookups pass through this method, and the
        // tenant-scoped one did not redact at all — which is how a barcode scanned at the counter
        // handed a seller the cost.
        ProductConfidentiality.Redact(dto, showsCost);
    }

    /// <summary>
    /// What a <b>stranger</b> may not see: someone outside this tenant, scanning a public QR.
    /// </summary>
    /// <remarks>
    /// Ownership is the right test for exactly these. The money a piece cost is a different question
    /// with a different answer — a seller is no stranger and still may not see it — and lives in
    /// <see cref="ProductConfidentiality"/>, which runs for every caller including this one.
    /// </remarks>
    private static void NullConfidentialFields(ProductDto dto)
    {
        dto.MetalRateProvider = null;
        dto.CustomBarcode = null;

        // A Sold product may still be publicly scannable (OnlyScannable admits Active + Sold),
        // so a stranger scanning the QR of a sold piece would otherwise see the realized sale
        // price and — worse — the salesperson's name (employee PII). Strip the whole sale block
        // for non-owners; the State itself may remain, but the who/how-much must not leak.
        dto.SoldPrice = null;
        dto.SoldCurrencyCode = null;
        dto.SoldAt = null;
        dto.SoldByUserId = null;
        dto.SoldByUserFullName = null;

        // Belt and braces: the caller above never fills the first for a non-owner, and the cost gate
        // has already taken the second — a stranger shows no cost, and the has a sale sealed is one.
        // Both are repeated here because this method is the one place a reader checks to learn what a
        // stranger may see, and a field absent from it reads as a field that was considered and cleared.
        dto.SoldOnDocument = null;
        dto.SoldFineValue = null;
    }

    private List<string> GetOwnerWarnings(ProductDto dto)
    {
        List<string> warnings = [];

        if (dto.State == ProductState.Draft)
            warnings.Add(
                localizer["Product.AccessWarning.Draft", "Product is in Draft status and not accessible to the public."]
            );

        if (!dto.IsPublic)
            warnings.Add(localizer["Product.AccessWarning.NotPublic", "Product is not marked as public."]);

        if (!dto.TenantAllowPublicProducts)
            warnings.Add(
                localizer["Product.AccessWarning.TenantDisabled", "The store does not allow public products."]
            );

        return warnings;
    }
}
