namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// What a countable thing of value *is* — the discriminator every vault balance, vault movement and
/// sale tender carries.
/// </summary>
/// <remarks>
/// <para>These are the unbarcoded valuables a jeweler's drawer holds. Barcoded stock is a
/// <c>Product</c> and stays with its store; it never appears here.</para>
///
/// <para>Scrap and bars are separated on purpose even though both are "grams of gold at a karat":
/// they are counted apart at the drawer, and they price apart — scrap is bought under its hallmark
/// (the shop's margin), a bar close to spot.</para>
/// </remarks>
public enum ValuableKind
{
    /// <summary>Banknotes and coin of a currency. Quantity is an amount of money.</summary>
    Cash = 1,

    /// <summary>Minted gold (sarrafiye) — çeyrek, yarım, tam, ata, beşibirlik. Quantity is a count of pieces.</summary>
    GoldCoin = 2,

    /// <summary>Scrap gold (hurda) bought over the counter, held by karat. Quantity is grams.</summary>
    ScrapGold = 3,

    /// <summary>Gold bullion by weight (gram altın / külçe), held by karat. Quantity is grams.</summary>
    GoldBar = 4,

    /// <summary>Scrap silver, held by millesimal purity. Quantity is grams.</summary>
    ScrapSilver = 5,

    /// <summary>
    /// Silver bullion by weight (gümüş külçe), held at 999. Quantity is grams.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="ScrapSilver"/> for the same reason <see cref="GoldBar"/> is separate
    /// from <see cref="ScrapGold"/>, and it is not cosmetic: booked as scrap, a certified ingot is
    /// paid for under the shop's hurda milyem — a discount that belongs to metal of unknown alloy,
    /// not to a stamped 999 bar. The drawer counts the two apart for the same reason.
    /// </remarks>
    SilverBar = 6,
}
