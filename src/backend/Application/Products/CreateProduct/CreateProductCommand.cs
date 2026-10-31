using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Application.Products.CreateProduct;

public sealed record CreateProductCommand : ICommand<int>, ITenantScoped, ICacheInvalidating, IProductFormCommand
{
    /// <summary>
    /// Optional. If blank, a sequential code is auto-generated as <c>{CategoryCode}{seq:D5}</c>.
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
    /// The drawer whose unbarcoded goods this piece is being labelled out of — goods taken in by weight
    /// on a stock purchase. The piece's net weight leaves that drawer, at the piece's hallmark, in the
    /// same transaction that creates it. Null for a piece that did not come out of one.
    /// </summary>
    public int? SourceVaultId { get; init; }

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
    VaultPosting vaultPosting,
    TimeProvider timeProvider,
    ILogger<CreateProductCommandHandler> logger
) : ICommandHandler<CreateProductCommand, int>
{
    /// <summary>How often <see cref="RemoveAgainAsync"/> is tried before a drawer conflict is let out.</summary>
    private const int RemoveAgainAttempts = 3;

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

        // A piece labelled out of a drawer: the drawer has to be one this user works, and one that
        // stands in the store the piece is going to. Asked before any work, like the lookups above.
        if (request.SourceVaultId is { } sourceVaultId)
        {
            var source = await VaultAccess.FindWritableAsync(context, currentUser, sourceVaultId, cancellationToken);
            if (source.IsFailure)
                return Result.Failure<int>(source.Error);

            if (source.Value.StoreId != effectiveStoreId)
                return Result.Failure<int>(ProductErrors.UnbarcodedSourceInAnotherStore);
        }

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
            // Auto-generate "{CategoryCode}{seq:D5}" (excludeProductId 0 — no self on create).
            var generated = await ProductHandlerHelpers.GenerateSequentialCodeAsync(
                context,
                tenantId,
                request.CategoryId,
                category.Code,
                excludeProductId: 0,
                cancellationToken
            );

            if (generated.IsFailure)
                return Result.Failure<int>(generated.Error);

            code = generated.Value;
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
        // strategy as a single retriable unit (via ExecuteInTransactionAsync) — building the entity INSIDE
        // the delegate guarantees each retry attempt starts from clean state.
        var createResult = await context.ExecuteInTransactionAsync<int>(
            async ct =>
            {
                // Mapster copies scalar fields. Pricing and sale fields are set explicitly below to guarantee
                // mode-correct nulling and prevent implicit Mapster behaviour changes. TenantId is the data scope's,
                // stamped when the row is added (ApplicationDbContext).
                var product = request.Adapt<Product>();
                product.Code = code;
                product.StoreId = effectiveStoreId; // ensure StockOfficer override is applied
                product.CustomBarcode = normalizedBarcode;
                product.MeasurementValue = measurementResult.Value;
                product.ProductName = request.ProductName.TrimToNull();
                product.Description = request.Description.TrimToNull();
                ProductHandlerHelpers.ApplyPricingMode(product, request);

                context.Products.Add(product);
                await context.SaveChangesAsync(ct); // assigns product.Id

                // ShortCode encodes (TenantId, ProductId) — requires the DB-assigned product.Id.
                product.ShortCode = shortCodeService.Encode(tenantId, product.Id);
                await context.SaveChangesAsync(ct);

                // In the same transaction as the piece: a label printed while its weight is still
                // counted in the drawer is the same grams on the books twice. A drawer that is short
                // fails the whole create, and the piece rolls back with it.
                if (request.SourceVaultId is { } vaultId)
                {
                    var labelled = await UnbarcodedGoods.LabelOutAsync(
                        context,
                        vaultPosting,
                        currentUser,
                        product,
                        vaultId,
                        timeProvider.GetUtcNow(),
                        ct
                    );

                    if (labelled.IsFailure)
                        return Result.Failure<int>(labelled.Error);
                }

                return Result.Success(product.Id);
            },
            cancellationToken
        );

        if (createResult.IsFailure)
            return createResult;
        var productId = createResult.Value;

        // ── 7. Phase 2 — upload images and attach them to the now-committed product ──
        // If this fails the product is removed again, so a create is all-or-nothing from the caller's side.
        // Leaving it in place used to mean the user was told the save failed while the product was in their
        // list, and creating it again was the obvious next move. No orphaned objects either: a failed upload
        // or row-write deletes whatever made it to S3.
        if (request.Images?.Count > 0)
        {
            var attachResult = await UploadAndAttachImagesAsync(productId, request.Images, cancellationToken);
            if (attachResult.IsFailure)
            {
                await RemoveAgainAsync(productId);
                LogProductRolledBack(LogCodes.ProductCreateRolledBack, tenantId, productId, attachResult.Error.Code);
                return Result.Failure<int>(attachResult.Error);
            }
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
    /// Removes a piece whose creation could not be finished, and puts back the weight it was labelled
    /// out of a drawer with — together, or not at all.
    /// </summary>
    /// <remarks>
    /// <para><b>One transaction for both.</b> A piece removed with its weight still out of the drawer
    /// is grams the tenant holds and nothing accounts for; a weight put back under a piece that stays
    /// is the same grams counted twice. Either half alone is worse than neither.</para>
    ///
    /// <para><b>Retried on a concurrency conflict</b>, because the other writer is whoever happened to
    /// move the same drawer in that instant, and there is nobody to hand a "try again" to: the caller
    /// is being told its create failed. Each attempt starts clean —
    /// <c>ExecuteInTransactionAsync</c> clears the change tracker — and <c>PutBackAsync</c> does
    /// nothing a second time.</para>
    ///
    /// <para><c>ExecuteDeleteAsync</c>, not <c>Remove</c>: <c>SoftDeleteInterceptor</c> would turn a
    /// tracked delete into <c>IsDeleted = true</c> and leave the product sitting in the tenant's trash.
    /// <c>CancellationToken.None</c> throughout: the upload may have failed because of a cancellation,
    /// and the cleanup must still run.</para>
    /// </remarks>
    private async Task RemoveAgainAsync(int productId)
    {
        // The last attempt's conflict is not caught below, so it leaves as the exception it is.
        for (var attempt = 1; attempt <= RemoveAgainAttempts; attempt++)
        {
            try
            {
                await context.ExecuteInTransactionAsync(
                    async ct =>
                    {
                        await UnbarcodedGoods.PutBackAsync(
                            context,
                            vaultPosting,
                            currentUser,
                            productId,
                            timeProvider.GetUtcNow(),
                            ct
                        );

                        await context.Products.Where(p => p.Id == productId).ExecuteDeleteAsync(ct);

                        return Result.Success();
                    },
                    CancellationToken.None
                );

                return;
            }
            catch (DbUpdateConcurrencyException) when (attempt < RemoveAgainAttempts)
            {
                // Rolled back whole. Read the drawer again and repeat.
            }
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
        catch (Exception ex)
        {
            // Delete the uploaded objects so they don't orphan, then report a failure rather than throwing:
            // the caller rolls the product back on a failed Result, and an exception would skip that and
            // leave the product behind with no images.
            // CancellationToken.None: the write may have failed because of a cancellation, and the cleanup
            // must still run rather than abort on the same token.
            await ProductImageService.DeleteProductImagesAsync(keys, CancellationToken.None);
            LogImageRowsFailed(ex, productId);
            return Result.Failure(ProductErrors.ImagesNotStored);
        }

        return Result.Success();
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Product created [{LogCode}] — TenantId: {TenantId}, ProductId: {ProductId}, Code: {Code}, Images: {ImageCount}",
        SkipEnabledCheck = true
    )]
    private partial void LogProductCreated(string logCode, int tenantId, int productId, string code, int imageCount);

    /// <summary>The images failed, so the product was deleted again. The only record that it ever existed.</summary>
    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Product rolled back, images could not be stored [{LogCode}] — TenantId: {TenantId}, ProductId: {ProductId}, Reason: {ErrorCode}"
    )]
    private partial void LogProductRolledBack(string logCode, int tenantId, int productId, string errorCode);

    /// <summary>Carries the exception: unlike a storage outage, a failed row write is not self-explanatory.</summary>
    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to write image rows for product {ProductId}")]
    private partial void LogImageRowsFailed(Exception exception, int productId);
}
