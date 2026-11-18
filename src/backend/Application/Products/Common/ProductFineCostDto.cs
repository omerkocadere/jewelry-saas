using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// What a gram-based piece cost the tenant and what its label is set to fetch, in its own metal's has.
/// </summary>
/// <param name="Unit">
/// <see cref="SettlementUnit.PureGoldGram"/> for a gold piece, <see cref="SettlementUnit.PureSilverGram"/>
/// for a silver one — the unit its fiş counts it in, so the card and the fiş print the same figure.
/// </param>
/// <param name="Cost"><c>(İşçilik + Milyem) × NetGram</c>, rate-free.</param>
/// <param name="Target"><paramref name="Cost"/> plus the product's margin.</param>
/// <param name="Metal">The fine metal in the piece — <c>Milyem × NetGram</c>, before any labour.</param>
/// <param name="Workmanship">
/// The labour in <paramref name="Cost"/>: <paramref name="Cost"/> less <paramref name="Metal"/>. A
/// difference rather than its own product of weight and milyem, so the two parts always add back to the
/// cost printed above them — rounded separately they could miss it by a thousandth, and a jeweler checking
/// the line by hand would be right to distrust the whole block.
/// </param>
/// <remarks>
/// Both parts are worked out here rather than on the screen, which would need its own copy of the
/// hallmark table to do it. Withheld whole, with the cost, from a reader who may not see it.
/// </remarks>
public sealed record ProductFineCostDto(
    SettlementUnit Unit,
    decimal Cost,
    decimal Target,
    decimal Metal,
    decimal Workmanship
);
