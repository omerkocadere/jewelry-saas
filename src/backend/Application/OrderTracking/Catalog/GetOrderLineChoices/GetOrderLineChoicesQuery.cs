using System.Globalization;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Catalog.GetOrderLineChoices;

/// <summary>The values the order list's chain, size, figure and plating filters choose from.</summary>
/// <param name="ChainTypes">Every chain type the web shop sells its products in.</param>
/// <param name="Sizes">Every chain length and ring size.</param>
/// <param name="Figures">Every figure, a first charm's and a second's alike.</param>
/// <param name="Platings">
/// Every plating a piece can hold: a product's own web-shop values, or the tenant's own list for a product the web shop
/// sells in none.
/// </param>
public sealed record OrderLineChoicesDto(
    IReadOnlyList<string> ChainTypes,
    IReadOnlyList<string> Sizes,
    IReadOnlyList<string> Figures,
    IReadOnlyList<string> Platings
);

/// <summary>
/// The values for the list's piece filters — the web shop's own, and for a plating the tenant's own list where a product
/// has none — the ones the order form offers, so a value picked is one a piece can hold. Retired products count too:
/// their orders stay to be found.
/// </summary>
public sealed record GetOrderLineChoicesQuery : IQuery<OrderLineChoicesDto>, ITenantScoped
{
    /// <summary>The one product the list is narrowed to, whose values alone are offered; none is the whole catalogue.</summary>
    public int? ProductId { get; init; }
}

internal sealed class GetOrderLineChoicesQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetOrderLineChoicesQuery, OrderLineChoicesDto>
{
    public async Task<Result<OrderLineChoicesDto>> Handle(
        GetOrderLineChoicesQuery request,
        CancellationToken cancellationToken
    )
    {
        // One tenant's web-shop products, tens to a few hundred: their variants alone read and the values picked here, the
        // oldest product first so the spelling listed for a value is always the same one.
        var products = await context
            .OrderCatalogProducts.AsNoTracking()
            .WhereIf(request.ProductId, p => p.Id == request.ProductId!.Value)
            .OrderBy(p => p.Id)
            .Select(p => p.Variants)
            .ToListAsync(cancellationToken);
        var fields = await context
            .VariantFieldMappings.AsNoTracking()
            .ToDictionaryAsync(m => m.VariantTypeName, m => m.Field, StringComparer.Ordinal, cancellationToken);

        var listedPlatings = await TrackedOrderLineDrafts.ListedPlatingsAsync(context, cancellationToken);

        // The way the column reads a value, so the list holds what a filter would find: "Kalp" and "KALP" are one entry.
        var turkish = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true);

        // Offered gives each value in the one spelling a piece stores (OrderText.Choice): "BÜYÜK  KALP" is "BÜYÜK KALP".
        // A product the web shop sells in no plating is picked one from the tenant's list, so its pieces hold those.
        IReadOnlyList<string> Values(LineField field) =>
            [
                .. products
                    .SelectMany(variants =>
                    {
                        var offered = TrackedOrderLineDrafts.Offered(variants, fields, field);
                        return field == LineField.Plating && offered.Count == 0 ? listedPlatings : offered;
                    })
                    .Distinct(turkish)
                    .OrderBy(LeadingNumber)
                    .ThenBy(v => v, turkish),
            ];

        return new OrderLineChoicesDto(
            Values(LineField.ChainType),
            Values(LineField.Size),
            Values(LineField.Figure),
            Values(LineField.Plating)
        );
    }

    /// <summary>A size by its number — 9, 16, 40 cm — so ring sizes and chain lengths read in order; words last.</summary>
    private static int LeadingNumber(string value)
    {
        var digits = string.Concat(value.TakeWhile(char.IsAsciiDigit));
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : int.MaxValue;
    }
}
