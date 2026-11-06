using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// The form's pieces as order lines — each a product of the catalogue, its name and picture copied when the piece is
/// new or changes product, every chosen value one the product is sold in.
/// </summary>
/// <remarks>
/// <para><b>"Hata yapamasın"</b>: each choice is checked against the one web-shop option it was picked under, so a 45 cm
/// chain cannot be typed for a piece sold in 40, 50, 60 and 70, and a "2. CHARM" is one of the 2. CHARM's values. A piece
/// takes one value an option. The plating of a product the web shop sells in none is picked from the tenant's own list
/// ("Hazır seçenekler"), with no option — never typed. Any other column the product has no option in takes nothing: the
/// form draws no box for it, so a value there could only be one no screen shows.</para>
/// <para>A product retired from the web shop can stay on a line that already had it, and so can a value the web shop no
/// longer sells — the customer ordered it; a new line, or a changed value, cannot pick either. A piece the catalogue
/// never knew — a web order's, copied by a resend — stays on its line too, as the product it is: it has no options, so
/// it is checked as a product sold in none — the values it holds stay or go, its plating is picked from the tenant's
/// own list, and any other new value is refused.</para>
/// <para>The options no column takes ("Hediye paketi: Kutulu") are the web shop's, never the form's: none is taken from
/// the form, and a line keeps the ones it holds.</para>
/// <para>Checked here rather than in the validator because it reads the tenant's catalogue; the answer is the same shape —
/// one message per choice, keyed by its place in the form (<c>Lines[i].Choices[j].Value</c>) — so the form marks the one
/// list that is wrong: the second charm, not both.</para>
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
        var platings = (await ListedPlatingsAsync(context, cancellationToken)).ToHashSet(StringComparer.Ordinal);

        var errors = new Dictionary<string, string[]>();
        var drafts = new List<OrderLineDraft>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var before = line.Id is { } id ? kept.GetValueOrDefault(id) : null;
            var sent = line.Choices ?? [];

            // A piece the catalogue never knew stays the product it is, one with no options: the form draws it the tenant's
            // own plating list and nothing else to pick from.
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
                        new LineAttributes(
                            line.Personalization,
                            [.. Checked(i, sent, before, [], fields, platings, localizer, errors), .. IgnoredOf(before)]
                        ),
                        line.FontByImage,
                        // The web shop's own line id: an edited web order's piece is still that line, and a sync that
                        // does not find it again would add it anew with no production stage.
                        ExternalLineId: before.ExternalLineId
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

            var taken = Checked(i, sent, had, product.Variants, fields, platings, localizer, errors);
            var (name, imageId) = Snapshot(product, had);
            drafts.Add(
                new OrderLineDraft(
                    product.Id,
                    product.ExternalProductId,
                    name,
                    imageId,
                    line.Quantity,
                    line.UnitPrice,
                    new LineAttributes(line.Personalization, [.. taken, .. IgnoredOf(had)]),
                    line.FontByImage,
                    // The line stays the web shop's line whatever the form changed on it.
                    ExternalLineId: before?.ExternalLineId
                )
            );
        }

        return errors.Count > 0 ? Result.Failure<List<OrderLineDraft>>(Error.FieldValidation(errors)) : drafts;
    }

    /// <summary>
    /// The choices the form sent for line <paramref name="i"/> that it keeps: each one the line already holds, or one the
    /// product's <paramref name="variants"/> offer. Any other is named in <paramref name="errors"/> by its place.
    /// </summary>
    private static List<LineChoice> Checked(
        int i,
        IReadOnlyList<TrackedOrderLineChoiceRequest> sent,
        TrackedOrderLine? had,
        IReadOnlyList<CatalogVariant> variants,
        IReadOnlyDictionary<string, LineField> fields,
        IReadOnlySet<string> platings,
        ILocalizer localizer,
        Dictionary<string, string[]> errors
    )
    {
        var taken = new List<LineChoice>(sent.Count);
        var picked = new HashSet<(LineField, string?)>();
        for (var j = 0; j < sent.Count; j++)
        {
            // A blank box is no choice made: nothing to check, nothing kept.
            if (Spelt(sent[j]) is not { } choice)
                continue;
            if (!picked.Add((choice.Field, choice.Option)))
            {
                errors[$"Lines[{i}].Choices[{j}].Value"] = [localizer["Validation.OrderTracking.Choice.OnePerOption"]];
                continue;
            }
            // A value the line already holds stays, sold or not: the customer ordered it.
            if (had?.HasChoice(choice) != true && ErrorOf(choice, variants, fields, platings, localizer) is { } error)
            {
                errors[$"Lines[{i}].Choices[{j}].Value"] = [error];
                continue;
            }
            taken.Add(choice);
        }
        return taken;
    }

    /// <summary>A choice the form sent, spelt as a piece stores it; none for a blank one, or one no column takes.</summary>
    private static LineChoice? Spelt(TrackedOrderLineChoiceRequest sent) =>
        sent.Field == LineField.Ignored
            ? null
            : new LineChoice(sent.Field, sent.Option, sent.Value ?? string.Empty).Spelt();

    /// <summary>
    /// What is wrong with a choice the line does not hold yet, if anything: its option must be one the product files
    /// under the choice's column, and its value one of that option's — or, for a plating the product is sold in none of,
    /// one of the tenant's own list, with no option.
    /// </summary>
    private static string? ErrorOf(
        LineChoice choice,
        IReadOnlyList<CatalogVariant> variants,
        IReadOnlyDictionary<string, LineField> fields,
        IReadOnlySet<string> platings,
        ILocalizer localizer
    )
    {
        var options = OptionsOf(variants, fields, choice.Field);
        if (options.Count == 0 && choice.Field != LineField.Plating)
            return localizer["Validation.OrderTracking.Value.NotSold"];
        if (options.Count == 0)
            return choice.Option is null && platings.Contains(choice.Value)
                ? null
                : localizer["Validation.OrderTracking.Plating.NotListed"];

        var option = options.FirstOrDefault(o => string.Equals(o.Name, choice.Option, StringComparison.Ordinal));
        if (option?.Values.Contains(choice.Value, StringComparer.Ordinal) == true)
            return null;
        // An option the product has no such name for is told every value its column offers.
        var values = option?.Values ?? Offered(variants, fields, choice.Field);
        return localizer.Format("Validation.OrderTracking.Value.NotOffered", string.Join(", ", values));
    }

    /// <summary>The options no column takes that a line holds, kept on it as they came.</summary>
    private static IEnumerable<LineChoice> IgnoredOf(TrackedOrderLine? line) =>
        line?.ChoicesInOrder().Where(c => c.Field == LineField.Ignored) ?? [];

    /// <summary>
    /// The name and picture a line carries: the ones it was taken with while it stays on its product — an order from March
    /// reads as it was taken however the web shop renames the product since — else the catalogue's today.
    /// </summary>
    private static (string Name, string? ImageId) Snapshot(OrderCatalogProduct product, TrackedOrderLine? had) =>
        had is null ? (product.Name, product.ImageId) : (had.ProductName, had.ImageId);

    /// <summary>
    /// The product's options for one column — every variant type of it the tenant files there, two for a necklace with
    /// a first and a second charm — each value in the one spelling a piece stores, as the catalogue keeps them.
    /// </summary>
    public static IReadOnlyList<CatalogVariant> OptionsOf(
        IEnumerable<CatalogVariant> variants,
        IReadOnlyDictionary<string, LineField> fields,
        LineField field
    ) => [.. variants.Where(v => fields.GetValueOrDefault(v.Name, LineField.Ignored) == field)];

    /// <summary>
    /// The tenant's own plating list ("Hazır seçenekler"), each in the one spelling a piece stores it
    /// (<see cref="OrderText.Choice"/>), in the list's order: what a product the web shop sells in no plating is picked
    /// from.
    /// </summary>
    public static async Task<IReadOnlyList<string>> ListedPlatingsAsync(
        IApplicationDbContext context,
        CancellationToken cancellationToken
    ) =>
        [
            .. (await context.OrderTrackingSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken))
                ?.PlatingChoices.Select(p => OrderText.Choice(p, TrackedOrderLine.AttributeMaxLength))
                .OfType<string>()
                ?? [],
        ];

    /// <summary>The values the product is sold in for one column, every option of it there together.</summary>
    public static IReadOnlyList<string> Offered(
        IEnumerable<CatalogVariant> variants,
        IReadOnlyDictionary<string, LineField> fields,
        LineField field
    ) => [.. OptionsOf(variants, fields, field).SelectMany(v => v.Values).Distinct(StringComparer.Ordinal)];
}
