using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// The form's pieces as order lines — each a product of the catalogue, its name and picture copied when the piece is
/// new or changes product, every chosen value one the product is sold in.
/// </summary>
/// <remarks>
/// <para><b>"Hata yapamasın"</b>: a value the web shop offers for the product — a chain length, a figure — must be one of
/// its values, so a 45 cm chain cannot be typed for a piece sold in 40, 50, 60 and 70. The plating of a product the web
/// shop sells in none is picked from the shop's own list ("Hazır seçenekler") — never typed. Any other column the
/// product has no variant for takes free text.</para>
/// <para>A product retired from the web shop can stay on a line that already had it, and so can a value the web shop no
/// longer sells — the customer ordered it; a new line, or a changed value, cannot pick either. A piece the catalogue
/// never knew — a web order's, copied by a resend — stays on its line too, as the product it is.</para>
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
        var productIds = lines.Select(l => l.CatalogProductId).OfType<int>().Distinct().ToList();
        var products = await context
            .OrderCatalogProducts.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        var fields = await context
            .VariantFieldMappings.AsNoTracking()
            .ToDictionaryAsync(m => m.VariantTypeName, m => m.Field, StringComparer.Ordinal, cancellationToken);
        var kept = existing.ToDictionary(l => l.Id);
        var platings =
            (await context.OrderTrackingSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken))?.PlatingChoices
            ?? [];

        var errors = new Dictionary<string, string[]>();
        var drafts = new List<OrderLineDraft>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var before = line.Id is { } id ? kept.GetValueOrDefault(id) : null;
            var attributes = new LineAttributes(
                line.Personalization,
                line.Figure,
                line.ChainType,
                line.Size,
                line.Plating,
                line.StoneStyle,
                line.DesignTemplate
            );

            // A piece the catalogue never knew stays the product it is, with no list to check its values against.
            if (line.CatalogProductId is null && before is { CatalogProductId: null })
            {
                drafts.Add(
                    new OrderLineDraft(
                        null,
                        before.ExternalProductId,
                        before.ProductName,
                        before.ImageId,
                        line.Quantity,
                        line.UnitPrice,
                        attributes,
                        line.FontByImage,
                        // The web shop's own line id: an edited web order's piece is still that line, and a sync that
                        // does not find it again would add it anew with no production stage.
                        ExternalLineId: before.ExternalLineId,
                        ExtraOptions: before.ExtraOptions
                    )
                );
                continue;
            }

            var had = before is not null && before.CatalogProductId == line.CatalogProductId ? before : null;
            if (
                line.CatalogProductId is not { } productId
                || !products.TryGetValue(productId, out var product)
                || (!product.IsActive && had is null)
            )
            {
                errors[$"Lines[{i}].CatalogProductId"] = [localizer["Validation.OrderTracking.Product.NotInCatalog"]];
                continue;
            }

            foreach (var (field, value) in Values(attributes))
            {
                // A blank box is no choice made, and a value the line already holds stays: neither is checked.
                var offered = Offered(product, fields, field);
                if (value.TrimToNull() is not { } chosen || chosen == (had is null ? null : ValueOf(had, field)))
                    continue;
                if (offered.Count > 0 && !offered.Contains(chosen))
                    errors[$"Lines[{i}].{field}"] =
                    [
                        localizer.Format("Validation.OrderTracking.Value.NotOffered", string.Join(", ", offered)),
                    ];
                else if (offered.Count == 0 && field == LineField.Plating && !platings.Contains(chosen))
                    errors[$"Lines[{i}].{field}"] = [localizer["Validation.OrderTracking.Plating.NotListed"]];
            }

            var (name, imageId) = Snapshot(product, had);
            drafts.Add(
                new OrderLineDraft(
                    product.Id,
                    product.ExternalProductId,
                    name,
                    imageId,
                    line.Quantity,
                    line.UnitPrice,
                    attributes,
                    line.FontByImage,
                    // The line stays the web shop's line whatever the form changed on it.
                    ExternalLineId: before?.ExternalLineId,
                    // The web shop's options a resent piece came with ("1. CHARM: Nazar") belong to its product.
                    ExtraOptions: had?.ExtraOptions
                )
            );
        }

        return errors.Count > 0 ? Result.Failure<List<OrderLineDraft>>(Error.FieldValidation(errors)) : drafts;
    }

    /// <summary>
    /// The name and picture a line carries: the ones it was taken with while it stays on its product — an order from March
    /// reads as it was taken however the web shop renames the product since — else the catalogue's today.
    /// </summary>
    private static (string Name, string? ImageId) Snapshot(OrderCatalogProduct product, TrackedOrderLine? had) =>
        had is null ? (product.Name, product.ImageId) : (had.ProductName, had.ImageId);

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

    /// <summary>What a line already holds in one of the columns <see cref="Values"/> checks.</summary>
    private static string? ValueOf(TrackedOrderLine line, LineField field) =>
        field switch
        {
            LineField.Figure => line.Figure,
            LineField.ChainType => line.ChainType,
            LineField.Size => line.Size,
            LineField.Plating => line.Plating,
            LineField.StoneStyle => line.StoneStyle,
            LineField.DesignTemplate => line.DesignTemplate,
            _ => null,
        };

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
