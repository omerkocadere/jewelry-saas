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
    /// <summary>Gram based Gold (XAU) to Turkish Lira</summary>
    XAU_TRY = 1,

    /// <summary>Gram based Gold (XAU) to US Dollar</summary>
    XAU_USD = 2,

    /// <summary>Gram based Gold (XAU) to Euro</summary>
    XAU_EUR = 3,

    /// <summary>Gram based Silver (XAG) to Turkish Lira</summary>
    XAG_TRY = 4,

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
