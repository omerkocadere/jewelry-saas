using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Application.Products.CreateProduct;

public sealed record CreateProductCommand : ICommand<int>, ITenantScoped, ICacheInvalidating, IProductFormCommand
{
    /// <summary>
    /// Optional. If blank, a sequential code is auto-generated as <c>{CategoryCode}-{seq:D5}</c>.
    /// </summary>
    public string? Code { get; init; }

    /// <summary>Required when <see cref="PricingMode"/> is <c>GramBased</c>. Null for FixedCost products.</summary>
    public Karat? Purity { get; init; }

    /// <summary>
    /// Physical scale weight in grams (tartı ağırlığı). Shown on labels. Informational only.
    /// Required when <see cref="PricingMode"/> is <c>GramBased</c>. Null for FixedCost products.
    /// </summary>
    public decimal? GrossWeight { get; init; }

    /// <summary>
    /// Net weight used for all calculations (price, pure-gold grams). Defaults to GrossWeight.
    /// Required when <see cref="PricingMode"/> is <c>GramBased</c>. Null for FixedCost products.
    /// </summary>
    public decimal? NetWeight { get; init; }

    /// <summary>
    /// Workmanship (işçilik) as a decimal fraction (0–0.999).
    /// Frontend stores milyem (0–999) and divides by 1000 before sending.
    /// Required when <see cref="PricingMode"/> is <c>GramBased</c>. Null for FixedCost products.
    /// </summary>
    public decimal? Workmanship { get; init; }

    /// <summary>Pricing mode: weight-based (GramBased) or a fixed cost basis (FixedCost).</summary>
    public PricingMode PricingMode { get; init; } = PricingMode.GramBased;

    /// <summary>Precious metal type. Determines which gram rate is used for price calculation. Required for GramBased products; null for FixedCost.</summary>
    public MetalType? MetalType { get; init; }

    /// <summary>
    /// Fixed cost basis (maliyet fiyatı). Selling price = FixedCost × (1 + ProfitMargin%).
    /// Required when <see cref="PricingMode"/> is <c>FixedCost</c>. Null for GramBased products.
    /// </summary>
    public decimal? FixedCost { get; init; }

    /// <summary>
    /// Currency of the fixed cost. Required when <see cref="PricingMode"/> is <c>FixedCost</c>.
    /// The user selects this explicitly — not derived from the tenant's preferred currency.
    /// </summary>
    public DisplayCurrency? FixedCostCurrency { get; init; }

    /// <summary>Profit margin percentage (must be ≥ 0). Example: 15.00 means 15% markup.</summary>
    public decimal ProfitMargin { get; init; }

    /// <summary>Optional product name (ürün adı), e.g. "Figaro Bileklik".</summary>
    public string? ProductName { get; init; }
    public string? Description { get; init; }
    public int CategoryId { get; init; }
    public int StoreId { get; init; }
    public ProductState State { get; init; } = ProductState.Draft;

    /// <summary>Sale price. Required when <see cref="State"/> is <c>Sold</c>.</summary>
    public decimal? SoldPrice { get; init; }

    /// <summary>Currency of the sale price. Required when <see cref="State"/> is <c>Sold</c>.</summary>
    public DisplayCurrency? SoldCurrencyCode { get; init; }

    public bool IsPublic { get; init; }

    /// <summary>
    /// Optional legacy/external barcode. Must be unique within the tenant if provided.
    /// </summary>
    public string? CustomBarcode { get; init; }

    /// <summary>
    /// Optional physical measurement (e.g. ring size, necklace length in cm).
    /// Required when the selected category has a <c>MeasurementType</c> other than <c>None</c>.
    /// Ignored (set to null) when the category's <c>MeasurementType == None</c>.
    /// </summary>
    public decimal? MeasurementValue { get; init; }

    /// <summary>
    /// Images to upload. Array order determines <c>DisplayOrder</c> (index 0 = main image with DisplayOrder 1).
    /// </summary>
    public IReadOnlyList<IFormFile>? Images { get; init; }

    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed partial class CreateProductCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IProductImageService ProductImageService,
    IShortCodeService shortCodeService,
    ISubscriptionLimitService limitService,
    ILogger<CreateProductCommandHandler> logger
) : ICommandHandler<CreateProductCommand, int>
{
    public async Task<Result<int>> Handle(CreateProductCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;

        // ── 1. Subscription limit ──────────────────────────────────────────────
        var limitCheck = await limitService.CanAddProductAsync(tenantId);
        if (!limitCheck.IsAllowed)
            return Result.Failure<int>(
                SubscriptionErrors.ProductLimitReached(limitCheck.CurrentCount, limitCheck.Limit ?? 0)
            );

        // ── 2. Load lookups (fail fast before any expensive work) ──────────────
        var category = await context.Categories.FirstOrDefaultAsync(c => c.Id == request.CategoryId, cancellationToken);
        if (category is null)
            return Result.Failure<int>(ProductErrors.CategoryNotFound);

        // StockOfficer can only create products in their own store; ignore any client-provided StoreId.
        // Guard against stale cookies where the StockOfficer role claim is present but store_id is missing.
        if (currentUser.IsStockOfficer && !currentUser.StoreId.HasValue)
            return Result.Failure<int>(ProductErrors.StoreForbidden);

        var effectiveStoreId = currentUser.IsStockOfficer ? currentUser.StoreId!.Value : request.StoreId;

        var storeExists = await context.Stores.AnyAsync(s => s.Id == effectiveStoreId, cancellationToken);
        if (!storeExists)
            return Result.Failure<int>(ProductErrors.CreateStoreNotFound);

        // ── 3. Resolve product code ────────────────────────────────────────────
        string code;
        if (!string.IsNullOrWhiteSpace(request.Code))
        {
            code = request.Code.Trim();
            // WithDeleted() ensures soft-deleted products also block code re-use.
            if (await context.Products.WithDeleted().AnyAsync(p => p.Code == code, cancellationToken))
                return Result.Failure<int>(ProductErrors.CodeAlreadyExists(code));
        }
        else
        {
            // Auto-generate "{CategoryCode}-{seq:D5}" (excludeProductId 0 — no self on create).
            code = await ProductHandlerHelpers.GenerateSequentialCodeAsync(
                context,
                tenantId,
                request.CategoryId,
                category.Code,
                excludeProductId: 0,
                cancellationToken
            );
        }

        // ── 4. Validate barcode uniqueness ─────────────────────────────────────
        var normalizedBarcode = request.CustomBarcode.TrimToNull();

        if (
            normalizedBarcode is not null
            && await context.Products.AnyAsync(p => p.CustomBarcode == normalizedBarcode, cancellationToken)
        )
        {
            return Result.Failure<int>(ProductErrors.CustomBarcodeAlreadyExists(normalizedBarcode));
        }

        // ── 5. Validate measurement ────────────────────────────────────────────
        var measurementResult = ProductHandlerHelpers.ValidateMeasurement(category, request.MeasurementValue);
        if (measurementResult.IsFailure)
            return Result.Failure<int>(measurementResult.Error);

        // ── 6. Phase 1 — create the product row (+ ShortCode) ──────────────────
        // The S3 key embeds productId, which is IDENTITY-generated, so the upload cannot precede the insert.
        // We therefore split the work: first commit the product (DB-only, retriable), then attach images
        // (phase 2). This keeps the non-idempotent S3 upload out of the retriable transaction.
        //
        // Two SaveChanges are required (the Id is needed for ShortCode), so this runs through the execution
        // strategy as a single retriable unit. ChangeTracker.Clear() + building the entity INSIDE the delegate
        // guarantee each retry attempt starts from clean state (no double-insert on a transient-failure replay).
        var strategy = context.Database.CreateExecutionStrategy();
        var createResult = await strategy.ExecuteAsync(async () =>
        {
            context.ChangeTracker.Clear();

            using var transaction = await context.BeginTransactionAsync(cancellationToken);

            // Mapster copies scalar fields. Pricing and sale fields are set explicitly below to guarantee
            // mode-correct nulling and prevent implicit Mapster behaviour changes. TenantId is stamped by
            // TenantEntityInterceptor.
            var product = request.Adapt<Product>();
            product.Code = code;
            product.StoreId = effectiveStoreId; // ensure StockOfficer override is applied
            product.CustomBarcode = normalizedBarcode;
            product.MeasurementValue = measurementResult.Value;
            product.ProductName = request.ProductName.TrimToNull();
            product.Description = request.Description.TrimToNull();
            ProductHandlerHelpers.ApplyPricingMode(product, request);
            ApplySaleMetadata(product, request);

            context.Products.Add(product);
            await context.SaveChangesAsync(cancellationToken); // assigns product.Id

            // ShortCode encodes (TenantId, ProductId) — requires the DB-assigned product.Id.
            product.ShortCode = shortCodeService.Encode(tenantId, product.Id);
            await context.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return Result.Success(product.Id);
        });

        if (createResult.IsFailure)
            return createResult;
        var productId = createResult.Value;

        // ── 7. Phase 2 — upload images and attach them to the now-committed product ──
        // Trade-off: if S3 is unreachable the product exists without images (a valid state — images are
        // optional) and the caller gets a clear error to retry the image add. No orphaned objects: a failed
        // upload or row-write deletes whatever made it to S3.
        if (request.Images?.Count > 0)
        {
            var attachResult = await UploadAndAttachImagesAsync(productId, request.Images, cancellationToken);
            if (attachResult.IsFailure)
                return Result.Failure<int>(attachResult.Error);
        }

        // ── 8. Telemetry ───────────────────────────────────────────────────────
        KuyumSmartTelemetry.Metrics.ProductsCreated.Add(
            1,
            new KeyValuePair<string, object?>(KuyumSmartTelemetry.Tags.TenantId, tenantId)
        );
        LogProductCreated(LogCodes.ProductCreated, tenantId, productId, code, request.Images?.Count ?? 0);

        return Result.Success(productId);
    }

    /// <summary>
    /// Sets sale metadata on a brand-new product.
    /// For update transitions (correcting an existing sale, clearing a sale) see
    /// <c>UpdateProductCommandHandler.ApplySaleTransition</c>.
    /// </summary>
    private void ApplySaleMetadata(Product product, CreateProductCommand request)
    {
        if (request.State == ProductState.Sold)
        {
            product.SoldPrice = request.SoldPrice!.Value;
            product.SoldCurrencyCode = request.SoldCurrencyCode!.Value;
            product.SoldAt = DateTimeOffset.UtcNow;
            product.SoldByUserId = currentUser.UserId;
            product.SoldByUserFullName = $"{currentUser.FirstName} {currentUser.LastName}".Trim();
        }
        else
        {
            product.SoldPrice = null;
            product.SoldCurrencyCode = null;
            product.SoldAt = null;
            product.SoldByUserId = null;
            product.SoldByUserFullName = null;
        }
    }

    /// <summary>
    /// Phase 2 of creation: uploads images to S3 (productId is known and stable now) and persists their
    /// <see cref="ProductImage"/> rows in one <c>SaveChanges</c> — a single retriable operation, so no manual
    /// transaction/execution-strategy is needed. The upload runs once (outside any retried block). On any
    /// failure the uploaded objects are deleted so nothing orphans (there is no bucket-scanning reconciliation).
    /// </summary>
    private async Task<Result> UploadAndAttachImagesAsync(
        int productId,
        IReadOnlyList<IFormFile> images,
        CancellationToken cancellationToken
    )
    {
        var uploadResult = await ProductHandlerHelpers.UploadImagesAsync(
            ProductImageService,
            currentUser.TenantId!.Value,
            productId,
            images,
            cancellationToken
        );
        if (uploadResult.IsFailure)
            return Result.Failure(uploadResult.Error);

        // Keys come back in input order → index 0 = main image (DisplayOrder 1).
        var keys = uploadResult.Value;
        context.ProductImages.AddRange(
            keys.Select(
                (key, index) =>
                    new ProductImage
                    {
                        ProductId = productId,
                        ImageKey = key,
                        DisplayOrder = index + 1,
                        OriginalFileName = Path.GetFileName(images[index].FileName),
                    }
            )
        );

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // The product is already committed but the image rows didn't persist — delete the uploaded
            // objects so they don't orphan, then surface the failure.
            await ProductImageService.DeleteProductImagesAsync(keys, cancellationToken);
            throw;
        }

        return Result.Success();
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Product created [{LogCode}] — TenantId: {TenantId}, ProductId: {ProductId}, Code: {Code}, Images: {ImageCount}",
        SkipEnabledCheck = true
    )]
    private partial void LogProductCreated(string logCode, int tenantId, int productId, string code, int imageCount);
}
