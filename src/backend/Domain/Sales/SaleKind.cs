using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Sales;

/// <summary>
/// The register a fiş balances in — and therefore what its profit is a number of.
/// </summary>
/// <remarks>
/// <para><b>A fiş is of exactly one kind.</b> Gold and silver are two different metals and neither
/// converts into the other; a watch has no has value at all and earns money in its own currency.
/// Adding them would produce a figure with no unit, so a basket that mixes them is refused at the
/// counter rather than reported as a total nobody can read.</para>
///
/// <para>The numbers are stored on the document — see <c>SaleDocument.Kind</c> — so they are never
/// reused or renumbered.</para>
/// </remarks>
public enum SaleKind
{
    /// <summary>Settles in has altın. Cash, card and veresiye all convert at the has altın rate.</summary>
    Gold = 1,

    /// <summary>Settles in has gümüş. Cash, card and veresiye convert at the has gümüş rate.</summary>
    Silver = 2,

    /// <summary>
    /// Watches, accessories — pieces priced at a fixed cost. Profit is money in the piece's own
    /// currency, and only money may settle it.
    /// </summary>
    FixedCost = 3,
}

/// <summary>Bridges <see cref="SaleKind"/> to the register its figures are written in.</summary>
public static class SaleKindExtensions
{
    /// <summary>
    /// The fine metal this kind settles in, or <c>null</c> for a fixed-cost fiş, which settles in none.
    /// </summary>
    /// <remarks>
    /// The one crossing between "which kind of document is this" and "what are its legs worth". Stated
    /// once so that a caller cannot answer <c>FineMetal.Gold</c> for a watch and quietly measure a
    /// lira cost in grams.
    /// </remarks>
    public static FineMetal? ToFineMetal(this SaleKind kind) =>
        kind switch
        {
            SaleKind.Gold => FineMetal.Gold,
            SaleKind.Silver => FineMetal.Silver,
            _ => null,
        };
}

/// <summary>
/// Reads a basket and says which kind of fiş it is, or that it is not one at all.
/// </summary>
/// <remarks>
/// <para><b>Every leg either constrains the document or it does not.</b> A ring, a handful of hurda,
/// a silver bracelet and a watch each say what the fiş has to be; banknotes, a card slip and a
/// residual carried in money fit any of them and say nothing. So the whole rule is one fold: gather
/// the constraints, and a basket is coherent exactly when they agree.</para>
///
/// <para>Written as a fold rather than as a list of forbidden pairs — "gold with silver", "metal with
/// fixed cost", "a fixed-cost fiş with a metal tender", "a gold fiş leaving a has gümüş debt" — because
/// those four are the same rule seen from four sides, and stated four times the fifth combination is
/// the one nobody wrote down.</para>
///
/// <para><b>A fiş of nothing but money is a gold fiş.</b> Changing money over the counter is a gold
/// dealer's trade and its margin is has altın; leaving it unclassified would leave the commonest
/// no-metal document with no profit figure at all.</para>
/// </remarks>
public static class SaleKinds
{
    /// <summary>
    /// The kind every constraint in <paramref name="legs"/> agrees on.
    /// </summary>
    /// <param name="legs">
    /// One entry per line, tender and residual on the document — <c>null</c> where that leg imposes
    /// nothing. The four <c>Of…</c> methods below are what produce them.
    /// </param>
    /// <returns>
    /// The single kind the basket is, or <see cref="SaleErrors.MixedKinds"/> when two legs want
    /// different ones.
    /// </returns>
    public static Result<SaleKind> Of(IEnumerable<SaleKind?> legs)
    {
        SaleKind? settled = null;

        foreach (var leg in legs)
        {
            if (leg is not { } kind)
                continue;

            if (settled is { } already && already != kind)
                return Result.Failure<SaleKind>(SaleErrors.MixedKinds);

            settled = kind;
        }

        return Result.Success(settled ?? SaleKind.Gold);
    }

    /// <summary>What a barcoded piece off the shelf requires of the fiş it is sold on.</summary>
    /// <remarks>
    /// A gram-based row with no metal type constrains nothing: the validator requires one on every
    /// write, and refusing a document over a stale row would close the counter rather than cost it a
    /// profit figure — which the unvalued leg already does.
    /// </remarks>
    public static SaleKind? OfProduct(PricingMode mode, MetalType? metal) =>
        (mode, metal) switch
        {
            (PricingMode.FixedCost, _) => SaleKind.FixedCost,
            (PricingMode.GramBased, MetalType.Gold) => SaleKind.Gold,
            (PricingMode.GramBased, MetalType.Silver) => SaleKind.Silver,
            _ => null,
        };

    /// <summary>What an unbarcoded valuable — off the drawer or over the counter — requires.</summary>
    /// <remarks>Money is made of no metal and requires nothing.</remarks>
    public static SaleKind? OfValuable(ValuableKind kind) =>
        kind switch
        {
            ValuableKind.GoldCoin or ValuableKind.ScrapGold or ValuableKind.GoldBar => SaleKind.Gold,
            ValuableKind.SilverBar => SaleKind.Silver,
            _ => null,
        };

    /// <summary>
    /// What a tender requires — read off its substance, not off the button the seller pressed.
    /// </summary>
    /// <remarks>
    /// Cash, card and havale are all money and fit any fiş, including a fixed-cost one. Hurda,
    /// sarrafiye and bullion are metal, and a metal tender is exactly what a watch may not be paid
    /// with: the shop would be taking gold against a lira cost and the document would owe a profit
    /// figure in two units at once.
    /// </remarks>
    public static SaleKind? OfTender(TenderKind kind) => OfValuable(kind.ToValuableKind());

    /// <summary>What the debt a fiş leaves on the customer's account requires.</summary>
    /// <remarks>
    /// A debt in grams names its metal and therefore names the fiş's; a debt in money names nothing.
    /// This is what refuses a gold fiş that would leave a has gümüş balance, and a watch sold on a
    /// gold-gram account.
    /// </remarks>
    public static SaleKind? OfResidualUnit(SettlementUnit unit) =>
        unit switch
        {
            SettlementUnit.PureGoldGram => SaleKind.Gold,
            SettlementUnit.PureSilverGram => SaleKind.Silver,
            _ => null,
        };
}
