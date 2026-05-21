using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Pure, stateless helpers shared between <see cref="CreateProduct.CreateProductCommandHandler"/>
/// and <see cref="UpdateProduct.UpdateProductCommandHandler"/>.
///
/// These two handlers are parallel — they perform the same validations and field assignments
/// on a product. Centralising the shared logic here eliminates duplication and makes it easy
/// to verify that both paths behave identically for the covered concerns.
/// </summary>
internal static class ProductHandlerHelpers
{
    /// <summary>
    /// Validates the measurement value against the category's measurement configuration.
    /// <list type="bullet">
    ///   <item><c>None</c> → returns <c>null</c> (measurement not applicable for this category).</item>
    ///   <item>Any other type → value is required and must fall within [MeasurementMin, MeasurementMax].</item>
    /// </list>
    /// </summary>
    internal static Result<decimal?> ValidateMeasurement(Category category, decimal? value)
    {
        if (category.MeasurementType == CategoryMeasurementType.None)
            return Result.Success<decimal?>(null);

        if (!value.HasValue)
            return Result.Failure<decimal?>(ProductErrors.MeasurementValueRequired);

        var v = value.Value;
        if (
            (category.MeasurementMin.HasValue && v < category.MeasurementMin.Value)
            || (category.MeasurementMax.HasValue && v > category.MeasurementMax.Value)
        )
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

        if (request.PricingMode == PricingMode.FixedCost)
        {
            product.FixedCostInfo = new FixedCostInfo(request.FixedCost!.Value, request.FixedCostCurrency!.Value);
            // GramBased fields are meaningless for fixed-cost products — always null them out.
            product.MetalType = null;
            product.Purity = null;
            product.GrossWeight = null;
            product.NetWeight = null;
            product.Workmanship = null;
        }
        else // GramBased
        {
            product.MetalType = request.MetalType;
            product.Purity = request.Purity;
            product.GrossWeight = request.GrossWeight!.Value;
            product.NetWeight = request.NetWeight!.Value;
            product.Workmanship = request.Workmanship!.Value;
            // FixedCost fields are meaningless for gram-based products — always null them out.
            product.FixedCostInfo = null;
        }
    }

    /// <summary>
    /// Atomically increments (or creates) the sequence counter for a tenant + category pair and
    /// returns the next sequence number to use in a product code.
    ///
    /// Uses SQL <c>MERGE … WITH (HOLDLOCK)</c> — upgrades to a serializable range lock so that two
    /// concurrent callers cannot both read "not matched" and race to insert the first row.
    /// </summary>
    internal static async Task<int> NextSequenceAsync(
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
}
