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
    /// Recomputed on every read rather than stored. A corrected coin weight then fixes every drawer at
    /// once, instead of only the rows written after the correction.
    /// </remarks>
    public static VaultHoldings Of(IEnumerable<VaultBalance> balances, IReadOnlyDictionary<int, GoldCoin> coins)
    {
        decimal gold = 0;
        decimal silver = 0;
        var cash = new Dictionary<SettlementUnit, decimal>();

        foreach (var balance in balances)
        {
            switch (balance.Kind)
            {
                case ValuableKind.Cash when balance.Currency is { } currency:
                    cash[currency] = cash.GetValueOrDefault(currency) + balance.Quantity;
                    break;

                case ValuableKind.GoldCoin when balance.GoldCoinId is { } id && coins.TryGetValue(id, out var coin):
                    gold += PureMetal.Grams(coin.GramWeight, coin.Fineness, balance.Quantity);
                    break;

                case ValuableKind.ScrapGold or ValuableKind.GoldBar when balance.Purity is { } purity:
                    gold += PureMetal.Grams(purity, balance.Quantity);
                    break;

                case ValuableKind.ScrapSilver when balance.Purity is { } purity:
                    silver += PureMetal.Grams(purity, balance.Quantity);
                    break;
            }
        }

        return new VaultHoldings(gold, silver, cash);
    }
}
