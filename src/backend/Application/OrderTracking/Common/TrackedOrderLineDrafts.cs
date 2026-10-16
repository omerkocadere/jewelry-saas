using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// The form's pieces as order lines — each a product of the catalogue, its name and picture copied, every chosen value
/// one the product is sold in.
/// </summary>
/// <remarks>
/// <para><b>"Hata yapamasın"</b>: a value the web shop offers for the product — a chain length, a figure — must be one of
/// its values, so a 45 cm chain cannot be typed for a piece sold in 40, 50, 60 and 70. A column the product has no
/// variant for (the plating, when the shop types it by hand) takes free text.</para>
/// <para>A product retired from the web shop can stay on a line that already had it; a new line cannot pick it.</para>
/// <para>Checked here rather than in the validator because it reads the shop's catalogue; the answer is the same shape —
/// one message per field, keyed <c>Lines[i].Size</c> — so the form marks the box.</para>
/// </remarks>
internal static class TrackedOrderLineDrafts
{
    public static async Task<Result<List<OrderLineDraft>>> BuildAsync(
        IApplicationDbContext context,
        IReadOnlyList<TrackedOrderLineRequest> lines,
        IReadOnlyCollection<TrackedOrderLine> existing,
        ILocalizer localizer,
        CancellationToken cancellationToken
    )
    {
        var productIds = lines.Select(l => l.CatalogProductId).Distinct().ToList();
        var products = await context
            .OrderCatalogProducts.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        var fields = await context
            .VariantFieldMappings.AsNoTracking()
            .ToDictionaryAsync(m => m.VariantTypeName, m => m.Field, StringComparer.Ordinal, cancellationToken);
        var kept = existing
            .Where(l => l.CatalogProductId is not null)
            .ToDictionary(l => l.Id, l => l.CatalogProductId!.Value);

        var errors = new Dictionary<string, string[]>();
        var drafts = new List<OrderLineDraft>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var keepsProduct = line.Id is { } id && kept.TryGetValue(id, out var had) && had == line.CatalogProductId;
            if (!products.TryGetValue(line.CatalogProductId, out var product) || (!product.IsActive && !keepsProduct))
            {
                errors[$"Lines[{i}].CatalogProductId"] = [localizer["Validation.OrderTracking.Product.NotInCatalog"]];
                continue;
            }

            var attributes = new LineAttributes(
                line.Personalization,
                line.Figure,
                line.ChainType,
                line.Size,
                line.Plating,
                line.StoneStyle,
                line.DesignTemplate
            );
            foreach (var (field, value) in Values(attributes))
            {
                // A blank box is no choice made, not a value to check.
                var offered = Offered(product, fields, field);
                if (value.TrimToNull() is { } chosen && offered.Count > 0 && !offered.Contains(chosen))
                    errors[$"Lines[{i}].{field}"] =
                    [
                        localizer.Format("Validation.OrderTracking.Value.NotOffered", string.Join(", ", offered)),
                    ];
            }

            drafts.Add(
                new OrderLineDraft(
                    product.Id,
                    product.ExternalProductId,
                    product.Name,
                    product.ImageId,
                    line.Quantity,
                    line.UnitPrice,
                    attributes,
                    line.FontByImage
                )
            );
        }

        return errors.Count > 0 ? Result.Failure<List<OrderLineDraft>>(Error.FieldValidation(errors)) : drafts;
    }

    /// <summary>The values the product is sold in for one column: every variant type of it the shop files there.</summary>
    public static IReadOnlyList<string> Offered(
        OrderCatalogProduct product,
        IReadOnlyDictionary<string, LineField> fields,
        LineField field
    ) =>
        [
            .. product
                .Variants.Where(v => fields.GetValueOrDefault(v.Name, LineField.Ignored) == field)
                .SelectMany(v => v.Values)
                .Distinct(StringComparer.Ordinal),
        ];

    /// <summary>The columns a value is checked in. Not the personalization: what to write is the customer's, free text.</summary>
    private static IEnumerable<(LineField Field, string? Value)> Values(LineAttributes a) =>
        [
            (LineField.Figure, a.Figure),
            (LineField.ChainType, a.ChainType),
            (LineField.Size, a.Size),
            (LineField.Plating, a.Plating),
            (LineField.StoneStyle, a.StoneStyle),
            (LineField.DesignTemplate, a.DesignTemplate),
        ];
}
