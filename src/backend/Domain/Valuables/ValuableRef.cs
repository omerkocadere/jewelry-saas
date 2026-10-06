using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// Identifies *which* valuable a quantity refers to: the kind plus the one discriminator that kind
/// needs.
/// </summary>
/// <remarks>
/// <para>Shared by vault balances, vault movements and sale tenders so the same 22K scrap is spelled
/// the same way everywhere and a tender line can find its matching drawer balance by equality.</para>
///
/// <para><b>Exactly one discriminator is set.</b> Cash carries a currency, scrap and bullion a
/// karat, a minted coin a catalog id. Without that invariant a row can claim to be 22K US dollars,
/// and nothing downstream — pricing, has conversion, the drawer count — has an answer for it.
/// <see cref="IsValid"/> is the check; entities persist the parts as plain columns and expose this
/// as an EF-ignored convenience, the way <c>Product.FixedCostInfo</c> does.</para>
/// </remarks>
public sealed record ValuableRef
{
    public required ValuableKind Kind { get; init; }

    /// <summary>Set for <see cref="ValuableKind.Cash"/> only, and only to a currency unit.</summary>
    public SettlementUnit? Currency { get; init; }

    /// <summary>Set for scrap, bullion and unbarcoded jewellery only — a gold karat, or 999 for a silver bar.</summary>
    public Karat? Purity { get; init; }

    /// <summary>Set for <see cref="ValuableKind.GoldCoin"/> only — a <see cref="GoldCoin"/> id.</summary>
    public int? GoldCoinId { get; init; }

    public static ValuableRef Cash(SettlementUnit currency) => new() { Kind = ValuableKind.Cash, Currency = currency };

    public static ValuableRef ScrapGold(Karat purity) => new() { Kind = ValuableKind.ScrapGold, Purity = purity };

    public static ValuableRef GoldBar(Karat purity) => new() { Kind = ValuableKind.GoldBar, Purity = purity };

    public static ValuableRef SilverBar(Karat purity) => new() { Kind = ValuableKind.SilverBar, Purity = purity };

    public static ValuableRef GoldJewelry(Karat purity) => new() { Kind = ValuableKind.GoldJewelry, Purity = purity };

    public static ValuableRef Coin(int goldCoinId) => new() { Kind = ValuableKind.GoldCoin, GoldCoinId = goldCoinId };

    /// <summary>Rebuilds a reference from the plain columns an entity persists it as.</summary>
    /// <remarks>
    /// The one place the four columns are reassembled. Entities that hold a valuable — a drawer
    /// balance, a drawer movement, a sale tender — each store the same four and would otherwise each
    /// spell the reconstruction out, which is three chances to forget one of them.
    /// </remarks>
    public static ValuableRef From(ValuableKind kind, SettlementUnit? currency, Karat? purity, int? goldCoinId) =>
        new()
        {
            Kind = kind,
            Currency = currency,
            Purity = purity,
            GoldCoinId = goldCoinId,
        };

    /// <summary>
    /// A compact, stable key for this valuable — <c>CASH:TRY</c>, <c>SCRAP:22</c>, <c>BAR:24</c>,
    /// <c>SBAR:999</c>, <c>JEWEL:18</c>, <c>COIN:7</c>.
    /// </summary>
    /// <remarks>
    /// Groups a drawer's rows and addresses them in API payloads. Computed rather than stored: the
    /// database constraint is the composite unique index over the columns themselves, so a persisted
    /// copy would be one more thing to keep in sync. Two different valuables never collapse onto one
    /// string — 22K scrap and a 22K bar least of all.
    /// </remarks>
    public string AssetKey =>
        Kind switch
        {
            ValuableKind.Cash => $"CASH:{Currency}",
            ValuableKind.GoldCoin => $"COIN:{GoldCoinId}",
            ValuableKind.ScrapGold => $"SCRAP:{(int?)Purity}",
            ValuableKind.GoldBar => $"BAR:{(int?)Purity}",
            ValuableKind.SilverBar => $"SBAR:{(int?)Purity}",
            ValuableKind.GoldJewelry => $"JEWEL:{(int?)Purity}",
            _ => $"?:{Kind}",
        };

    /// <summary>True when exactly the discriminator this kind needs is set, and it is of the right family.</summary>
    public bool IsValid() =>
        Kind switch
        {
            ValuableKind.Cash => Only(currency: true) && Currency!.Value.IsCurrency(),
            ValuableKind.GoldCoin => Only(coin: true) && GoldCoinId > 0,
            ValuableKind.ScrapGold => Only(purity: true) && KaratFineness.GoldKarats.Contains(Purity!.Value),
            // A bar only exists at the hallmarks the market quotes directly — see GoldBarKarats.
            ValuableKind.GoldBar => Only(purity: true) && KaratFineness.GoldBarKarats.Contains(Purity!.Value),
            // 999 and nothing else — the market quotes one silver instrument. See SilverBarKarats.
            ValuableKind.SilverBar => Only(purity: true) && KaratFineness.SilverBarKarats.Contains(Purity!.Value),
            // Any gold hallmark, like scrap: new goods are made at all of them.
            ValuableKind.GoldJewelry => Only(purity: true) && KaratFineness.GoldKarats.Contains(Purity!.Value),
            _ => false,
        };

    /// <summary>
    /// The coin this reference names, or nothing when it names no coin.
    /// </summary>
    /// <remarks>
    /// Written as a sequence so callers can say "check the coins on this fiş" without each of them
    /// re-deciding which kinds carry one. <see cref="IsValid"/> guarantees the id is set exactly when
    /// <see cref="ValuableKind.GoldCoin"/> is, and this is the read side of that same rule.
    /// </remarks>
    public IEnumerable<int> CoinIds() => GoldCoinId is { } id ? [id] : [];

    /// <summary>True when the named discriminators are set and the others are not.</summary>
    private bool Only(bool currency = false, bool purity = false, bool coin = false) =>
        Currency.HasValue == currency && Purity.HasValue == purity && GoldCoinId.HasValue == coin;
}
