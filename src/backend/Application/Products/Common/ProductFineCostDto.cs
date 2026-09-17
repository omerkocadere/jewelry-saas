using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// What a gram-based piece cost the shop and what its label is set to fetch, in its own metal's has.
/// </summary>
/// <param name="Unit">
/// <see cref="SettlementUnit.PureGoldGram"/> for a gold piece, <see cref="SettlementUnit.PureSilverGram"/>
/// for a silver one — the unit its fiş counts it in, so the card and the fiş print the same figure.
/// </param>
/// <param name="Cost"><c>(İşçilik + Milyem) × NetGram</c>, rate-free.</param>
/// <param name="Target"><paramref name="Cost"/> plus the product's margin.</param>
public sealed record ProductFineCostDto(SettlementUnit Unit, decimal Cost, decimal Target);
