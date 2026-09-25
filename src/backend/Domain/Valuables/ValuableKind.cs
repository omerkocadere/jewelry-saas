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
/// no longer exists, and renumbering the ones after it would change what every persisted row means.
/// <b>5 is that gap</b>: it was <c>ScrapSilver</c>, retired whole with its milyem rows, its picker
/// option and the copy that named it — see <see cref="SilverBar"/> for why there is no gümüş hurda.
/// The number stays reserved, so nothing ever stores 5 again and no old row comes to mean something
/// it was not.</para>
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

    // 5 was ScrapSilver. Retired, and the number stays reserved — see the remarks above.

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

/// <summary>Bridges <see cref="ValuableKind"/> to the register its grams are counted in.</summary>
public static class ValuableKindExtensions
{
    /// <summary>
    /// The metal a countable valuable is made of, or <c>null</c> for money, which is made of none.
    /// </summary>
    /// <remarks>
    /// <para><b>The one table.</b> Which fiş a valuable may sit on, which drawer total it adds to, which
    /// transfer total counts it — every one of those asks this, so a new kind is one arm here and no
    /// caller can be left counting it in the wrong column.</para>
    ///
    /// <para>A gold valuable inside a silver fiş is not a condition to degrade over: the only way one
    /// arrives is a caller that skipped <see cref="Sales.SaleKinds"/>, and quietly valuing it at the
    /// other metal's rate would put silver grams in a gold column with every figure downstream adding
    /// up. <c>null</c> for cash is the useful half for <see cref="Vaults.VaultHoldings"/>: money is made
    /// of no metal, so it moves neither total there.</para>
    /// </remarks>
    public static FineMetal? ToFineMetal(this ValuableKind kind) =>
        kind switch
        {
            ValuableKind.GoldCoin or ValuableKind.ScrapGold or ValuableKind.GoldBar => FineMetal.Gold,
            ValuableKind.SilverBar => FineMetal.Silver,
            _ => null,
        };
}
