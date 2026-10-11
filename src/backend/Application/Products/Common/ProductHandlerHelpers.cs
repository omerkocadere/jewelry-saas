using KuyumSmart.Domain.Products;
using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Pure, stateless helpers shared by <see cref="CreateProduct.CreateProductCommandHandler"/> and
/// <see cref="UpdateProduct.UpdateProductCommandHandler"/> — two parallel handlers that run the
/// same product validations and field assignments. Centralising the shared logic keeps both paths
/// identical and avoids duplication.
/// </summary>
internal static class ProductHandlerHelpers
{
    /// <summary>
    /// Validates the measurement value against the category's configuration: <c>None</c> returns
    /// <c>null</c> (not applicable); otherwise the value is required and must fall within
    /// [MeasurementMin, MeasurementMax].
    /// </summary>
    internal static Result<decimal?> ValidateMeasurement(Category category, decimal? value)
    {
        if (category.MeasurementType == CategoryMeasurementType.None)
            return Result.Success<decimal?>(null);

        if (value is not { } v)
            return Result.Failure<decimal?>(ProductErrors.MeasurementValueRequired);

        // Nullable comparisons short-circuit to false when the bound is null, so an unset
        // Min/Max simply skips that side of the range check.
        if (v < category.MeasurementMin || v > category.MeasurementMax)
        {
            return Result.Failure<decimal?>(
                ProductErrors.MeasurementValueOutOfRange(
                    category.MeasurementMin ?? 0m,
                    category.MeasurementMax ?? decimal.MaxValue
                )
            );
        }

        return Result.Success<decimal?>(v);
    }

    /// <summary>
    /// Applies pricing-mode-specific fields to a product entity and nulls out opposing-mode fields.
    /// Always call this after <c>Adapt&lt;Product&gt;()</c> so Mapster's implicit copies are overridden
    /// with guaranteed-correct values.
    /// </summary>
    internal static void ApplyPricingMode(Product product, IProductFormCommand request)
    {
        product.PricingMode = request.PricingMode;
        product.ProfitMargin = request.ProfitMargin;
        product.MetalType = RegisterOf(request);

        if (request.PricingMode == PricingMode.FixedCost)
        {
            product.FixedCostInfo = new FixedCostInfo(request.FixedCost!.Value, request.FixedCostCurrency!.Value);
            // GramBased fields are meaningless for fixed-cost products — always null them out.
            product.Purity = null;
            product.GrossWeight = null;
            product.NetWeight = null;
            product.Workmanship = null;
        }
        else // GramBased
        {
            product.Purity = request.Purity;
            product.GrossWeight = request.GrossWeight!.Value;
            product.NetWeight = request.NetWeight!.Value;
            product.Workmanship = request.Workmanship!.Value;
            // FixedCost fields are meaningless for gram-based products — always null them out.
            product.FixedCostInfo = null;
        }
    }

    /// <summary>
    /// The register (<see cref="Product.MetalType"/>) this form would leave on the card — <c>null</c>
    /// for a fixed-cost piece, which is made of no register at all.
    /// </summary>
    /// <remarks>
    /// Named rather than spelled out inside <see cref="ApplyPricingMode"/> because
    /// <c>SoldPieceValuationLock</c> has to compare what a save <i>would</i> write against what the
    /// sale sealed, and the form happily carries a stale <c>MetalType</c> under
    /// <see cref="PricingMode.FixedCost"/> — the mode picker leaves the metal dropdown's value behind.
    /// Read off the request there and the lock would refuse a fixed-cost piece for a change
    /// <see cref="ApplyPricingMode"/> was about to discard.
    /// </remarks>
    internal static MetalType? RegisterOf(IProductFormCommand request) =>
        request.PricingMode == PricingMode.FixedCost ? null : request.MetalType;

    /// <summary>
    /// Atomically increments (or creates) the sequence counter for a tenant + category pair and
    /// returns the next sequence number to use in a product code.
    ///
    /// Uses SQL <c>MERGE … WITH (HOLDLOCK)</c> — upgrades to a serializable range lock so that two
    /// concurrent callers cannot both read "not matched" and race to insert the first row.
    /// </summary>
    private static async Task<int> NextSequenceAsync(
        IApplicationDbContext context,
        int tenantId,
        int categoryId,
        CancellationToken ct
    )
    {
        // EF Core cannot compose over MERGE+OUTPUT (non-composable raw SQL).
        // ToListAsync executes the statement as-is; .Single() picks the one returned row.
        var rows = await context
            .Database.SqlQuery<int>(
                $"""
                MERGE ProductCodeCounters WITH (HOLDLOCK) AS t
                USING (VALUES ({tenantId}, {categoryId})) AS s (TenantId, CategoryId)
                ON    t.TenantId = s.TenantId AND t.CategoryId = s.CategoryId
                WHEN MATCHED     THEN UPDATE SET LastSequence = LastSequence + 1
                WHEN NOT MATCHED THEN INSERT (TenantId, CategoryId, LastSequence) VALUES ({tenantId}, {categoryId}, 1)
                OUTPUT INSERTED.LastSequence;
                """
            )
            .ToListAsync(ct);

        return rows.Single();
    }

    /// <summary>
    /// Generates the next available sequential product code <c>{categoryCode}-{seq:D5}</c> for the
    /// tenant + category, retrying until it lands on one no product (including soft-deleted rows) already
    /// uses. The loop normally runs exactly once — it only re-iterates when a manually-entered code has
    /// already consumed the next sequence number. Pass <paramref name="excludeProductId"/> to skip the row
    /// being updated in the collision check; pass <c>0</c> on create where there is no self to exclude.
    /// <para>
    /// Dashed (<c>YZK-00001</c>) again — the separator-free <c>YZK00001</c> format this replaced is
    /// still on rows created while it was in effect. The sequence counter is shared across both, so an
    /// old row and a new one never land on the same number, and the collision loop below catches it if
    /// a manual code did.
    /// </para>
    /// </summary>
    internal static async Task<Result<string>> GenerateSequentialCodeAsync(
        IApplicationDbContext context,
        int tenantId,
        int categoryId,
        string categoryCode,
        int excludeProductId,
        CancellationToken ct
    )
    {
        string code;
        do
        {
            var seq = await NextSequenceAsync(context, tenantId, categoryId, ct);
            code = $"{categoryCode}-{seq:D5}";

            // Neither half is bounded to fit: `Category.Code` is a 10-char column (only the seeder's
            // own discipline keeps it at three letters) and the counter widens past `D5` at 100 000
            // products in one tenant+category. Both used to have slack against a 20-char column;
            // narrowing it to nine removed all of it. Without this the overflow surfaces from
            // `SaveChangesAsync` as SqlException 8152 — after the sequence number is already burned.
            if (code.Length > ProductCodeRules.MaxLength)
                return Result.Failure<string>(ProductErrors.GeneratedCodeTooLong(code));
        } while (await context.Products.WithDeleted().AnyAsync(p => p.Code == code && p.Id != excludeProductId, ct));

        return code;
    }

    /// <summary>
    /// Uploads product images to object storage in parallel and returns their storage keys in input order
    /// (so callers can pair each key with its source file by index). Pure side effect — no DB writes — so it
    /// can run outside a retriable transaction. On a partial failure the objects that did upload are deleted
    /// (best-effort) before returning, so nothing orphans.
    /// </summary>
    internal static async Task<Result<List<string>>> UploadImagesAsync(
        IProductImageService imageService,
        int tenantId,
        int productId,
        IReadOnlyList<IFormFile> images,
        CancellationToken ct
    )
    {
        var uploadTasks = images.Select(async file =>
        {
            await using var stream = file.OpenReadStream();
            // Strip path components from the client-supplied filename (path traversal defense).
            return await imageService.UploadProductImageAsync(
                tenantId,
                productId,
                stream,
                Path.GetFileName(file.FileName),
                ct
            );
        });

        // Task.WhenAll preserves the input order, so results[i] corresponds to images[i].
        var results = await Task.WhenAll(uploadTasks);
        var failure = results.FirstOrDefault(r => r.IsFailure);

        if (failure is not null)
        {
            // Some uploads may have succeeded before another failed — delete those so they don't orphan.
            // CancellationToken.None: the failure may itself be a cancellation, and this compensation must
            // still run rather than abort on the same cancelled token (which would leave the objects orphaned).
            var orphanKeys = results.Where(r => r.IsSuccess).Select(r => r.Value).ToList();
            if (orphanKeys.Count > 0)
                await imageService.DeleteProductImagesAsync(orphanKeys, CancellationToken.None);

            return Result.Failure<List<string>>(failure.Error);
        }

        return Result.Success(results.Select(r => r.Value).ToList());
    }

    /// <summary>
    /// Permanently purges the given products and their images — shared by the bulk permanent-delete and
    /// empty-trash handlers, which run the identical destroy sequence and differ only in how they scope
    /// products and invalidate caches (left to each caller). Order matters: the DB transaction commits
    /// first, so a failure leaves object storage untouched; S3 deletion runs only after a clean commit.
    /// Callers must <c>Include(p =&gt; p.Images)</c> so the images are loaded for removal.
    /// </summary>
    /// <returns>
    /// <see cref="ProductErrors.StateChanged"/> when a piece left the trash under the purge — nothing was
    /// purged then, and no image was touched.
    /// </returns>
    internal static async Task<Result> PurgeProductsAsync(
        IApplicationDbContext context,
        IProductImageService imageService,
        IReadOnlyList<Product> products,
        CancellationToken ct
    )
    {
        // Collect ALL image keys before removing the images so the storage keys survive the removal.
        var allImages = products.SelectMany(p => p.Images).ToList();
        var allImageKeys = allImages.Select(i => i.ImageKey).ToList();

        // Explicitly remove images so EF marks them EntityState.Deleted (hard delete).
        // Calling product.Images.Clear() would sever the navigation and cause EF to attempt
        // ClientSetNull on the non-nullable ProductId FK, throwing InvalidOperationException.
        context.ProductImages.RemoveRange(allImages);

        // SoftDeleteInterceptor converts this RemoveRange to a soft delete: IsDeleted=true (row stays in DB).
        context.Products.RemoveRange(products);

        // Commit DB transaction FIRST — if this fails, object storage remains untouched.
        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A piece was restored from the trash at once (Product.State is a concurrency token) and the
            // purge lost the race. Retry, do not merge.
            return Result.Failure(ProductErrors.StateChanged);
        }

        // Delete images from object storage AFTER the successful DB transaction. CancellationToken.None: the
        // commit already succeeded, so a cancellation now must not skip cleanup and orphan the just-purged keys.
        await imageService.DeleteProductImagesAsync(allImageKeys, CancellationToken.None);

        return Result.Success();
    }
}
