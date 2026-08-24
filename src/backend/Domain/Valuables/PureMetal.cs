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

    /// <summary>
    /// Fine gold grams in <paramref name="weightInGrams"/> of a stamped bar (gram altın) at
    /// <paramref name="purity"/> — <see cref="KaratExtensions.GetBarFineness"/>, not
    /// <see cref="KaratExtensions.GetFineness"/>. The one place both the quote
    /// (<c>ValuationService.ValueBullionAsync</c> / <c>ValuationMath.Bullion</c>) and the drawer/vault
    /// balance (<see cref="GoldOf"/> below) compute a bar's fine gold, so the two can never disagree.
    /// </summary>
    public static decimal BarGrams(Karat purity, decimal weightInGrams) =>
        weightInGrams * purity.GetBarFineness();

    /// <summary>
    /// Fine <b>gold</b> grams in <paramref name="quantity"/> of <paramref name="asset"/>.
    /// </summary>
    /// <param name="coins">
    /// The minted-coin catalog. A coin's weight is catalog data, not a <see cref="Karat"/> — eski and
    /// yeni are both 916‰ and priced apart — so it cannot be answered without this.
    /// </param>
    /// <remarks>
    /// <para>The single answer to "how much gold is on this line", asked by every drawer balance,
    /// every fiş line and every has conversion. Answered in two places it would eventually be
    /// answered two ways, and a drawer whose has total disagrees with the documents that filled it is
    /// a morning nobody can close.</para>
    ///
    /// <para><b>Silver and cash carry none.</b> Not an oversight — a line that counted 925 scrap
    /// toward the has total would overstate the shop's gold position by the whole silver drawer.</para>
    ///
    /// <para>A coin missing from <paramref name="coins"/> carries zero rather than throwing: the
    /// write path has already refused an unknown coin, and a throw on a read would turn a stale
    /// catalog into a 500 on a screen the seller can do nothing about.</para>
    /// </remarks>
    public static decimal GoldOf(ValuableRef asset, decimal quantity, IReadOnlyDictionary<int, GoldCoin> coins) =>
        asset.Kind switch
        {
            ValuableKind.GoldCoin when asset.GoldCoinId is { } id && coins.TryGetValue(id, out var coin) => Grams(
                coin.GramWeight,
                coin.Fineness,
                quantity
            ),
            ValuableKind.ScrapGold when asset.Purity is { } purity => Grams(purity, quantity),
            ValuableKind.GoldBar when asset.Purity is { } purity => BarGrams(purity, quantity),
            _ => 0m,
        };

    /// <summary>Fine <b>silver</b> grams in <paramref name="quantity"/> of <paramref name="asset"/>.</summary>
    /// <remarks>
    /// <para>The counterpart of <see cref="GoldOf"/>; gold and cash carry none.</para>
    ///
    /// <para><b>A silver bar uses <see cref="Grams"/>, not <see cref="BarGrams"/>.</b> The 995 figure
    /// that makes a gold ingot differ from its hallmark
    /// (<see cref="KaratFineness.GoldBar24KaratFineness"/>) is a fact about the Turkish gold-ingot
    /// market; a 999 silver bar is 999, and routing it through the gold rule would quietly shave
    /// four milyem off every silver ingot the drawer holds.</para>
    /// </remarks>
    public static decimal SilverOf(ValuableRef asset, decimal quantity) =>
        asset switch
        {
            { Kind: ValuableKind.ScrapSilver, Purity: { } purity } => Grams(purity, quantity),
            { Kind: ValuableKind.SilverBar, Purity: { } purity } => Grams(purity, quantity),
            _ => 0m,
        };
}
