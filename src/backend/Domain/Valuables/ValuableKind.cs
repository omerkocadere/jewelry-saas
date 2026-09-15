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
///
/// <para><b>The numbers are stored, so they are never reused or closed up.</b> A gap is a kind that
/// no longer exists, and renumbering the ones after it would change what every persisted row
/// means.</para>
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

    /// <summary>
    /// Silver bullion by weight (gümüş külçe), held at 999. Quantity is grams.
    /// </summary>
    /// <remarks>
    /// The one silver a drawer holds. Silver otherwise reaches the counter as finished pieces, which
    /// are barcoded stock and never a valuable; the shops this serves do not buy silver by weight to
    /// melt, so there is no silver counterpart to <see cref="ScrapGold"/> and no milyem to price one
    /// under. A stamped bar is priced off the market's own silver quote.
    /// </remarks>
    SilverBar = 6,
}
