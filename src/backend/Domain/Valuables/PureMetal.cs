using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// Converts a physical quantity of precious metal to its fine-metal ("has") weight in grams.
/// </summary>
/// <remarks>
/// <para>Has grams are the unit a jeweler's books balance in. Five çeyrek, 28.25 g of 22K scrap and
/// a 24K bar are only comparable once each is expressed as grams of fine metal, so sale documents,
/// vault balances and current-account balances all reduce to this.</para>
///
/// <para><b>Nominal fineness only.</b> 28.25 g of 22K <i>is</i> 25.877 g of fine gold whatever the
/// shop pays for it. The margin taken by buying scrap under its hallmark is a pricing decision and
/// belongs to the valuation service — folding it in here would put the stock ledger at odds with
/// physics.</para>
///
/// <para><b>No rounding.</b> Callers round at the display or storage edge. Rounding every
/// intermediate conversion and then summing is how a day's ledger ends up short by a tenth of a
/// gram.</para>
///
/// <para>Runtime only — <see cref="KaratExtensions.GetFineness"/> is a dictionary lookup EF cannot
/// translate. Query sites mirror the fineness table as a ternary chain instead; those mirrors are
/// pinned by their own tests.</para>
/// </remarks>
public static class PureMetal
{
    /// <summary>Fine-metal grams in <paramref name="weightInGrams"/> of metal at <paramref name="purity"/>.</summary>
    public static decimal Grams(Karat purity, decimal weightInGrams) =>
        weightInGrams * purity.GetFineness();

    /// <summary>
    /// Fine-metal grams in <paramref name="count"/> pieces that each weigh
    /// <paramref name="gramWeight"/> at <paramref name="fineness"/>.
    /// </summary>
    /// <remarks>
    /// Minted coins (sarrafiye) carry their weight and fineness as catalog data rather than as a
    /// <see cref="Karat"/>: a çeyrek ziynet and a çeyrek cumhuriyet are both 916‰ but weigh
    /// differently, so the pair has to travel together.
    /// </remarks>
    public static decimal Grams(decimal gramWeight, decimal fineness, decimal count = 1m) =>
        gramWeight * fineness * count;
}
