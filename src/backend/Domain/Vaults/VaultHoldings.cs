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
    public static VaultHoldings Of(IEnumerable<VaultBalance> balances, IReadOnlyDictionary<int, GoldCoin> coins) =>
        OfAssets(balances.Select(b => (b.Asset, b.Quantity)), coins);

    /// <summary>The same fold, for a caller holding references and quantities rather than rows.</summary>
    /// <remarks>
    /// <para>One body, so a drawer card and the shop's own total cannot answer differently. The
    /// position screen folds every drawer's balances — and the items still in transit between two of
    /// them — before it ever sees a <see cref="VaultBalance"/>, so it arrives with pairs.</para>
    ///
    /// <para><b>Cash contributes exactly nothing to either metal total, by construction.</b> That is
    /// what makes this fold the only drawer figure a shelf total may be added to: the position's own
    /// market total values cash at today's gold price, which is right for "what is all of this worth"
    /// and wrong under a heading reading "how much gold do I have".</para>
    /// </remarks>
    /// <remarks>
    /// <para><b>Its own name rather than an overload of <see cref="Of(IEnumerable{VaultBalance},
    /// IReadOnlyDictionary{int, GoldCoin})"/>.</b> Two overloads separated only by the element type of
    /// an <c>IEnumerable</c> are ambiguous for an empty collection expression, so
    /// <c>VaultHoldings.Of([], coins)</c> — the empty-drawer case, which every caller eventually
    /// writes — stops compiling. A name is cheaper than making every call site say which shape it holds.</para>
    /// </remarks>
    public static VaultHoldings OfAssets(
        IEnumerable<(ValuableRef Asset, decimal Quantity)> holdings,
        IReadOnlyDictionary<int, GoldCoin> coins
    )
    {
        decimal gold = 0;
        decimal silver = 0;
        var cash = new Dictionary<SettlementUnit, decimal>();

        foreach (var (asset, quantity) in holdings)
        {
            if (asset is { Kind: ValuableKind.Cash, Currency: { } currency })
                cash[currency] = cash.GetValueOrDefault(currency) + quantity;

            gold += PureMetal.GoldOf(asset, quantity, coins);
            silver += PureMetal.SilverOf(asset, quantity);
        }

        return new VaultHoldings(gold, silver, cash);
    }
}
