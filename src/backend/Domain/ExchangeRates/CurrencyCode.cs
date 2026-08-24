namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Every instrument a price provider quotes for us: currency and metal pairs, and minted coins.
/// </summary>
/// <remarks>
/// <para><b>Coins belong here even though <c>GoldCoin</c> is data.</b> The two lists answer different
/// questions. <c>GoldCoin</c> is what a shop trades and a shop can add to it; this is what a provider
/// <i>quotes</i>, which is the provider's fixed list and not ours. A coin the shop invented is quoted
/// by nobody, so it gets no price and the seller types one — the same thing that already happens to
/// reşat and hamit, which no provider quotes either.</para>
///
/// <para>The column stores the <b>name</b> (<c>HasConversion&lt;string&gt;</c>), so the numbers are
/// free to move but the names never can.</para>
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

    // ── Minted coins (sarrafiye) ────────────────────────────────────────────
    // Quoted in lira, per piece. Numbered from 100 so the pair block above stays visibly its own
    // thing; the gap costs nothing because the column stores names.
    //
    // Named in our vocabulary, not the provider's: Harem calls the full coin TEK, the beşibirlik
    // ATA5, and spells gremse with an extra e. Those are its names for our coins, and the mapping
    // lives in HaremFeedMapper where the rest of the provider's dialect already lives.
    //
    // Eski and yeni are separate because the market prices them separately — 0.3% to 1.9% apart.
    // A shop that quotes them alike settles at the wrong number on every coin that crosses the
    // counter.

    /// <summary>Eski çeyrek, lira per coin.</summary>
    CEYREK_ESKI = 100,

    /// <summary>Yeni çeyrek, lira per coin.</summary>
    CEYREK_YENI = 101,

    /// <summary>Eski yarım, lira per coin.</summary>
    YARIM_ESKI = 102,

    /// <summary>Yeni yarım, lira per coin.</summary>
    YARIM_YENI = 103,

    /// <summary>Eski tam, lira per coin. The provider calls it TEK.</summary>
    TAM_ESKI = 104,

    /// <summary>Yeni tam, lira per coin.</summary>
    TAM_YENI = 105,

    /// <summary>Eski ata (cumhuriyet), lira per coin.</summary>
    ATA_ESKI = 106,

    /// <summary>Yeni ata (cumhuriyet), lira per coin.</summary>
    ATA_YENI = 107,

    /// <summary>Eski gremse, lira per coin. The provider spells it GREMESE.</summary>
    GREMSE_ESKI = 108,

    /// <summary>Yeni gremse, lira per coin.</summary>
    GREMSE_YENI = 109,

    /// <summary>Eski beşibirlik, lira per coin. The provider calls it ATA5.</summary>
    BESIBIRLIK_ESKI = 110,

    /// <summary>Yeni beşibirlik, lira per coin.</summary>
    BESIBIRLIK_YENI = 111,
}
