namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Every instrument a price provider quotes for us: currency and metal pairs, per gram or per unit.
/// </summary>
/// <remarks>
/// <para><b>No minted coins.</b> A provider quotes each coin in lira per piece, but a coin is not priced
/// from that quote: the shop counts it as a has figure (<c>TenantCoinRate</c>, falling back to the
/// catalog's) and values that figure at <see cref="HAS_ALTIN"/>, the same way it values every other
/// piece of gold. A per-piece quote nothing reads is a column of numbers that looks like a price and
/// is not one, so the coin members went, and their stored rows with them.</para>
///
/// <para>The column stores the <b>name</b> (<c>HasConversion&lt;string&gt;</c>), so the numbers are
/// free to move but the names never can — removing a member is a data migration that deletes its
/// rows, and renaming one is a migration that rewrites them. A name the writer still sends after its
/// member is gone is never read: <c>RateStore</c> selects only the names this enum has.</para>
/// </remarks>
public enum CurrencyCode
{
    // ── Has altın: one gram of fine gold ────────────────────────────────────
    // The reference the shop values *scrap* against — melt a bracelet down and this is what the metal
    // in it is worth per gram. It is not the price of anything a customer can pick up: a bar has its
    // own quote (GRAM_ALTIN below) and a çeyrek has its own (100+).

    /// <summary>Has altın — lira per gram of fine gold. The provider calls it <c>ALTIN</c>.</summary>
    HAS_ALTIN = 1,

    /// <summary>Has altın — dollars per gram. The provider calls it <c>USDPURE</c>.</summary>
    HAS_USD = 2,

    /// <summary>Has altın — euros per gram. The provider calls it <c>PAREUR</c>.</summary>
    HAS_EUR = 3,

    /// <summary>Gümüş — lira per gram.</summary>
    GUMUS_TL = 4,

    /// <summary>Gram based Silver (XAG) to US Dollar</summary>
    XAG_USD = 5,

    /// <summary>Gram based Silver (XAG) to Euro</summary>
    XAG_EUR = 6,

    /// <summary>US Dollar to Turkish Lira</summary>
    USD_TRY = 7,

    /// <summary>Euro to Turkish Lira</summary>
    EUR_TRY = 8,

    /// <summary>US Dollar to Euro</summary>
    EUR_USD = 9,

    /// <summary>
    /// Gram altın (24 ayar) — lira per gram of stamped bullion. The provider calls it <c>KULCEALTIN</c>.
    /// </summary>
    /// <remarks>
    /// <para><b>Not the same thing as <see cref="HAS_ALTIN"/>, and the difference is money.</b> Has is
    /// the raw metal; a gram bar is a manufactured product with its own market, and the provider files
    /// it under <c>SARRAFIYE</c> alongside the coins rather than under <c>MADEN</c>. Measured on the
    /// live feed: has 7126,48/7163,45 against bullion 7090,00/7176,93 — the bar's bid sits
    /// <i>below</i> has and its ask <i>above</i>, a spread twice as wide. Pricing a bar off has cost
    /// the shop roughly 27 lira a gram on each side of the trade.</para>
    /// </remarks>
    GRAM_ALTIN = 10,

    /// <summary>Gram altın (24 ayar) — dollars per gram of stamped bullion. See <see cref="GRAM_ALTIN"/>
    /// for why this is priced apart from <see cref="HAS_USD"/>. Mapping:
    /// <c>docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md</c>.</summary>
    GRAM_USD = 11,

    /// <summary>Gram altın (24 ayar) — euros per gram of stamped bullion. See <see cref="GRAM_ALTIN"/>
    /// for why this is priced apart from <see cref="HAS_EUR"/>. Mapping:
    /// <c>docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md</c>.</summary>
    GRAM_EUR = 12,

    /// <summary>Gram altın, 22 ayar — lira per gram, quoted directly by the provider. The provider
    /// calls it <c>AYAR22</c>.</summary>
    /// <remarks>
    /// A finished-jewelry price, not a scrap reference — the counter's own milyem still prices scrap.
    /// This is a third retail gram-gold tier alongside <see cref="GRAM_ALTIN"/> (24 ayar): no fineness
    /// multiplier is ever applied to reach it, the provider already quotes it at 22K.
    /// </remarks>
    AYAR_22 = 13,

    /// <summary>Gram altın, 14 ayar — lira per gram, quoted directly by the provider. The provider
    /// calls it <c>AYAR14</c>.</summary>
    /// <remarks>See <see cref="AYAR_22"/> — same reasoning, one karat lower.</remarks>
    AYAR_14 = 14,

    /// <summary>British Pound Sterling to Turkish Lira</summary>
    GBP_TRY = 15,
}
