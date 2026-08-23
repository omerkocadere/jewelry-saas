using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// What a drawer holds, reduced to the figures a jeweler actually reads: fine gold, fine silver, and
/// cash kept apart by currency.
/// </summary>
/// <param name="PureGoldGrams">
/// Every gold row in the drawer expressed as grams of fine metal and summed. The one total that means
/// anything across rows — çeyrek, hurda and külçe are only comparable once each is has.
/// </param>
/// <param name="Cash">
/// Never folded into the metal totals and never summed across currencies. Lira and grams share no
/// scale, and neither do lira and dollars; a total over either pair is a number in no unit at all, and
/// one that looks entirely plausible on a phone.
/// </param>
public readonly record struct VaultHoldings(
    decimal PureGoldGrams,
    decimal PureSilverGrams,
    IReadOnlyDictionary<SettlementUnit, decimal> Cash
)
{
    /// <summary>Reduces a drawer's balance rows to its totals.</summary>
    /// <param name="coins">
    /// The coin catalog, by id. A coin that is not in it contributes nothing rather than being valued
    /// at a guessed weight — a wrong number under the headline figure is worse than a missing one.
    /// </param>
    /// <remarks>
    /// <para>Recomputed on every read rather than stored. A corrected coin weight then fixes every
    /// drawer at once, instead of only the rows written after the correction.</para>
    ///
    /// <para>The metal arithmetic is <see cref="PureMetal.GoldOf"/> and <see cref="PureMetal.SilverOf"/>
    /// rather than a switch of its own: a fiş line and a drawer row ask the same question, and two
    /// copies of the answer is how a drawer's has total comes to disagree with the documents that
    /// filled it.</para>
    /// </remarks>
    public static VaultHoldings Of(IEnumerable<VaultBalance> balances, IReadOnlyDictionary<int, GoldCoin> coins)
    {
        decimal gold = 0;
        decimal silver = 0;
        var cash = new Dictionary<SettlementUnit, decimal>();

        foreach (var balance in balances)
        {
            var asset = balance.Asset;

            if (asset is { Kind: ValuableKind.Cash, Currency: { } currency })
                cash[currency] = cash.GetValueOrDefault(currency) + balance.Quantity;

            gold += PureMetal.GoldOf(asset, balance.Quantity, coins);
            silver += PureMetal.SilverOf(asset, balance.Quantity);
        }

        return new VaultHoldings(gold, silver, cash);
    }
}
