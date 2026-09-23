namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// The fine metal a fiş settles in — the register its profit is measured and reported in.
/// </summary>
/// <remarks>
/// <para><b>Not <c>MetalType</c>, and the distance between the two is the point.</b>
/// <see cref="Products.MetalType"/> says what a piece is <i>made of</i>; this says which register a
/// whole document balances in. They coincide on an ordinary fiş and come apart the moment anything
/// else is on it: the 2.000 ₺ a customer hands over is made of nothing, and it is has altın in a gold
/// fiş and has gümüş in a silver one. A single enum serving both questions would let a product's
/// material decide how a banknote converts.</para>
///
/// <para><b>No zero member, deliberately.</b> <c>MetalType.Gold</c> is 0, so a settlement field that
/// was never filled in reads as gold and every figure computed from it looks ordinary. Numbering from
/// one makes <c>default</c> an invalid value that nothing here will value.</para>
/// </remarks>
public enum FineMetal
{
    /// <summary>Grams of fine gold (has altın).</summary>
    Gold = 1,

    /// <summary>Grams of fine silver (has gümüş).</summary>
    Silver = 2,
}

/// <summary>Bridges <see cref="FineMetal"/> to the units the rest of the ledger is written in.</summary>
public static class FineMetalExtensions
{
    /// <summary>The settlement unit a balance in this metal is carried in.</summary>
    /// <remarks>
    /// The one place the two vocabularies meet. A residual carried in grams names a
    /// <see cref="SettlementUnit"/>, a fiş names a <see cref="FineMetal"/>, and whether those two
    /// agree is what decides whether the debt can be valued at all.
    /// </remarks>
    public static SettlementUnit ToSettlementUnit(this FineMetal metal) =>
        metal == FineMetal.Gold ? SettlementUnit.PureGoldGram : SettlementUnit.PureSilverGram;

    /// <summary>
    /// The metal a balance carried in grams names, or <c>null</c> for money, which names none — the
    /// inverse of <see cref="ToSettlementUnit"/>.
    /// </summary>
    public static FineMetal? ToFineMetal(this SettlementUnit unit) =>
        unit switch
        {
            SettlementUnit.PureGoldGram => FineMetal.Gold,
            SettlementUnit.PureSilverGram => FineMetal.Silver,
            _ => null,
        };

    /// <summary>The register a piece off the shelf settles in, given what it is made of.</summary>
    /// <remarks>
    /// The whole distance between the two enums, in one line: <see cref="Products.MetalType"/> is a
    /// material and <see cref="FineMetal"/> is a register. Every crossing between them goes through here,
    /// so "silver jewelry settles in has gümüş" is stated once.
    /// </remarks>
    public static FineMetal ToFineMetal(this Products.MetalType metal) =>
        metal == Products.MetalType.Gold ? FineMetal.Gold : FineMetal.Silver;
}
