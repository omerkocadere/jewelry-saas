using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// What drawers physically hold — fine gold, fine silver, and cash kept apart by currency — for the
/// shop-wide stock screen (Varlıklarım).
/// </summary>
/// <param name="PureGoldGrams">
/// Every gold row expressed as grams of fine metal and summed. The one total that means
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
    /// <summary>Reduces a set of holdings to their physical totals.</summary>
    /// <param name="coins">
    /// The coin catalog, by id. A coin that is not in it contributes nothing rather than being valued
    /// at a guessed weight — a wrong number under the headline figure is worse than a missing one.
    /// </param>
    /// <remarks>
    /// <para>Recomputed on every read rather than stored. A corrected coin weight then fixes every
    /// figure at once, instead of only the rows written after the correction.</para>
    ///
    /// <para>The metal arithmetic is <see cref="PureMetal.GoldOf"/> and <see cref="PureMetal.SilverOf"/>
    /// rather than a switch of its own, so the physical stock of a drawer and of a transfer envelope
    /// are measured by one rule.</para>
    ///
    /// <para><b>Cash contributes exactly nothing to either metal total, by construction.</b> That is
    /// what makes this fold the only drawer figure a shelf total may be added to: a has total that
    /// values cash at today's gold rate — the Kasa card's — is right for "what is all of this worth"
    /// and wrong under a heading reading "how much gold do I have".</para>
    /// </remarks>
    public static VaultHoldings Of(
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
