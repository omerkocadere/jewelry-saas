using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// What drawers hold — has altın, has gümüş, and cash kept apart by currency — for the shop-wide stock
/// screen (Varlıklarım).
/// </summary>
/// <param name="FineGoldGrams">
/// Every gold row at what the shop counts it at, summed. The one total that means anything across rows —
/// çeyrek, hurda and külçe are only comparable once each is has.
/// </param>
/// <param name="Cash">
/// Never folded into the metal totals and never summed across currencies. Lira and grams share no
/// scale, and neither do lira and dollars; a total over either pair is a number in no unit at all, and
/// one that looks entirely plausible on a phone.
/// </param>
public readonly record struct VaultHoldings(
    decimal FineGoldGrams,
    decimal FineSilverGrams,
    IReadOnlyDictionary<SettlementUnit, decimal> Cash
)
{
    /// <summary>Reduces a set of holdings to their has totals.</summary>
    /// <param name="board">
    /// The request's <see cref="ValuationBoard"/> — this shop's has çarpanı per coin and has milyemi per
    /// hallmark, or the catalog convention where it has set neither.
    /// </param>
    /// <remarks>
    /// <para><b>Measured the way a fiş is.</b> Every row goes through <see cref="FineValuation.Of"/> on the
    /// same board the Kasa card, a transfer and a fiş use, so a çeyrek counts here at exactly the has
    /// çarpanı it counted for on the fiş that put it in the drawer. It used to count at the catalog's own
    /// figure and the plain ayar milyem instead — a second rule, and therefore a second answer to "how much
    /// has is this" on a screen standing beside the first.</para>
    ///
    /// <para><b>Nothing is stored.</b> A corrected çarpan or milyem then fixes every figure at once,
    /// instead of only the rows written after the correction. A coin the catalog no longer carries comes
    /// back unvalued and contributes nothing, rather than being counted at a guessed weight.</para>
    ///
    /// <para><b>Cash contributes exactly nothing to either metal total, by construction</b> —
    /// <see cref="FineValuation.MetalOf"/> answers <c>null</c> for it, so neither register is asked. That is
    /// what makes this fold the only drawer figure a shelf total may be added to: a has total that values
    /// cash at today's gold rate — the Kasa card's — is right for "what is all of this worth" and wrong
    /// under a heading reading "how much gold do I have".</para>
    /// </remarks>
    public static VaultHoldings Of(IEnumerable<(ValuableRef Asset, decimal Quantity)> holdings, ValuationBoard board)
    {
        decimal gold = 0;
        decimal silver = 0;
        var cash = new Dictionary<SettlementUnit, decimal>();

        foreach (var (asset, quantity) in holdings)
        {
            if (asset is { Kind: ValuableKind.Cash, Currency: { } currency })
            {
                cash[currency] = cash.GetValueOrDefault(currency) + quantity;
                continue;
            }

            switch (FineValuation.MetalOf(asset.Kind))
            {
                case FineMetal.Gold:
                    gold += FineValuation.Of(asset, quantity, FineMetal.Gold, board).Fine ?? 0m;
                    break;
                case FineMetal.Silver:
                    silver += FineValuation.Of(asset, quantity, FineMetal.Silver, board).Fine ?? 0m;
                    break;
            }
        }

        return new VaultHoldings(gold, silver, cash);
    }
}
