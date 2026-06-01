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
    IS3ImageService s3ImageService,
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
            // Auto-generate "{CategoryCode}-{seq:D5}". Loops only when a manually-entered code
            // has already consumed the next sequence number — in practice always one iteration.
            do
            {
                var seq = await ProductHandlerHelpers.NextSequenceAsync(
                    context,
                    tenantId,
                    request.CategoryId,
                    cancellationToken
                );
                code = $"{category.Code}-{seq:D5}";
            } while (await context.Products.WithDeleted().AnyAsync(p => p.Code == code, cancellationToken));
        }

        // ── 4. Validate barcode uniqueness ─────────────────────────────────────
        var normalizedBarcode = string.IsNullOrWhiteSpace(request.CustomBarcode) ? null : request.CustomBarcode.Trim();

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

        // ── 6. Build product entity ────────────────────────────────────────────
        // Mapster copies scalar fields. Pricing and sale fields are set explicitly below
        // to guarantee mode-correct nulling and prevent implicit Mapster behaviour changes.
        var product = request.Adapt<Product>();
        product.Code = code;
        product.StoreId = effectiveStoreId; // ensure StockOfficer override is applied
        product.CustomBarcode = normalizedBarcode;
        product.MeasurementValue = measurementResult.Value;
        product.ProductName = string.IsNullOrWhiteSpace(request.ProductName) ? null : request.ProductName.Trim();
        product.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();

        // Explicit pricing assignment — overrides Mapster, guarantees opposing-mode fields are null.
        ProductHandlerHelpers.ApplyPricingMode(product, request);

        // Sale metadata — always set explicitly to override any Mapster-mapped values.
        ApplySaleMetadata(product, request);

        // ── 7. Persist inside a transaction ────────────────────────────────────
        // TenantId is stamped automatically by TenantEntityInterceptor.
        using var transaction = await context.BeginTransactionAsync(cancellationToken);

        context.Products.Add(product);
        await context.SaveChangesAsync(cancellationToken); // assigns product.Id

        if (request.Images?.Count > 0)
        {
            var imageResult = await UploadAndSaveImagesAsync(product.Id, request.Images, cancellationToken);
            if (imageResult.IsFailure)
                return Result.Failure<int>(imageResult.Error); // transaction rolls back on dispose
        }

        // ShortCode encodes (TenantId, ProductId) — requires the DB-assigned product.Id.
        product.ShortCode = shortCodeService.Encode(tenantId, product.Id);
        await context.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        // ── 8. Telemetry ───────────────────────────────────────────────────────
        KuyumSmartTelemetry.Metrics.ProductsCreated.Add(
            1,
            new KeyValuePair<string, object?>(KuyumSmartTelemetry.Tags.TenantId, tenantId)
        );
        LogProductCreated(LogCodes.ProductCreated, tenantId, product.Id, product.Code, request.Images?.Count ?? 0);

        return Result.Success(product.Id);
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
    /// Uploads images in parallel and persists the resulting <see cref="ProductImage"/> rows in one batch.
    /// Returns on the first upload failure — the caller's transaction rolls back automatically on dispose.
    /// </summary>
    private async Task<Result> UploadAndSaveImagesAsync(
        int productId,
        IReadOnlyList<IFormFile> images,
        CancellationToken cancellationToken
    )
    {
        var uploadTasks = images.Select(
            async (file, index) =>
            {
                await using var stream = file.OpenReadStream();
                var result = await s3ImageService.UploadProductImageAsync(
                    currentUser.TenantId!.Value,
                    productId,
                    stream,
                    file.FileName
                );
                return new { Result = result, Index = index };
            }
        );

        var results = await Task.WhenAll(uploadTasks);
        var failure = results.FirstOrDefault(r => r.Result.IsFailure);

        if (failure is not null)
            return Result.Failure(failure.Result.Error);

        // Index → DisplayOrder (1-based). Index 0 = main image (DisplayOrder 1).
        context.ProductImages.AddRange(
            results
                .OrderBy(r => r.Index)
                .Select(r => new ProductImage
                {
                    ProductId = productId,
                    ImageKey = r.Result.Value,
                    DisplayOrder = r.Index + 1,
                    OriginalFileName = images[r.Index].FileName,
                })
        );
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Product created [{LogCode}] — TenantId: {TenantId}, ProductId: {ProductId}, Code: {Code}, Images: {ImageCount}",
        SkipEnabledCheck = true
    )]
    private partial void LogProductCreated(string logCode, int tenantId, int productId, string code, int imageCount);
}
