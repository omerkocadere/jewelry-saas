using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// What drawers hold — has altın, has gümüş, and cash kept apart by currency — for the tenant-wide stock
/// screen (Varlıklarım).
/// </summary>
/// <param name="FineGoldGrams">
/// Every gold row at what the tenant counts it at, summed. The one total that means anything across rows —
/// çeyrek, hurda and külçe are only comparable once each is has.
/// </param>
/// <param name="IsFineGoldComplete">
/// Whether every gold row could be valued. A coin the catalog no longer carries has no has figure; it
/// adds nothing to <paramref name="FineGoldGrams"/>, and this is what says the total is short by it —
/// the Kasa card's rule, per register, so a drawer's silver is not marked short over a gold coin.
/// </param>
/// <param name="IsFineSilverComplete"><inheritdoc cref="IsFineGoldComplete"/></param>
/// <param name="Cash">
/// Never folded into the metal totals and never summed across currencies. Lira and grams share no
/// scale, and neither do lira and dollars; a total over either pair is a number in no unit at all, and
/// one that looks entirely plausible on a phone.
/// </param>
public readonly record struct VaultHoldings(
    decimal FineGoldGrams,
    decimal FineSilverGrams,
    bool IsFineGoldComplete,
    bool IsFineSilverComplete,
    IReadOnlyDictionary<SettlementUnit, decimal> Cash
)
{
    /// <summary>Reduces a set of holdings to their has totals.</summary>
    /// <param name="board">
    /// The request's <see cref="ValuationBoard"/> — this tenant's has çarpanı per coin and has milyemi per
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
    /// back unvalued and contributes nothing, rather than being counted at a guessed weight — and its
    /// register is marked incomplete, so the screen says the total is short instead of printing a smaller
    /// one as though it were whole.</para>
    ///
    /// <para><b>Cash contributes exactly nothing to either metal total, by construction</b> —
    /// <see cref="ValuableKindExtensions.ToFineMetal"/> answers <c>null</c> for it, so neither register is asked. That is
    /// what makes this fold the only drawer figure a shelf total may be added to: a has total that values
    /// cash at today's gold rate — the Kasa card's — is right for "what is all of this worth" and wrong
    /// under a heading reading "how much gold do I have".</para>
    /// </remarks>
    public static VaultHoldings Of(IEnumerable<(ValuableRef Asset, decimal Quantity)> holdings, ValuationBoard board)
    {
        decimal gold = 0;
        decimal silver = 0;
        var goldComplete = true;
        var silverComplete = true;
        var cash = new Dictionary<SettlementUnit, decimal>();

        foreach (var (asset, quantity) in holdings)
        {
            if (asset is { Kind: ValuableKind.Cash, Currency: { } currency })
            {
                cash[currency] = cash.GetValueOrDefault(currency) + quantity;
                continue;
            }

            if (asset.Kind.ToFineMetal() is not { } metal)
                continue;

            var fine = FineValuation.Of(asset, quantity, metal, board);

            if (metal == FineMetal.Gold)
            {
                gold += fine ?? 0m;
                goldComplete &= fine is not null;
            }
            else
            {
                silver += fine ?? 0m;
                silverComplete &= fine is not null;
            }
        }

        return new VaultHoldings(gold, silver, goldComplete, silverComplete, cash);
    }
}
