using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Products;

/// <summary>
/// What a piece cost the tenant, and what it is meant to sell for — the two figures a realised profit
/// is measured against.
/// </summary>
/// <remarks>
/// <para><b>Cost is the price formula without the margin.</b> A gram-based piece is priced at
/// <c>(Workmanship + Fineness) × NetWeight × Rate × (1 + ProfitMargin/100)</c>; strip the last factor
/// and what is left is what the metal and the labour came to. Writing that subtraction here rather
/// than beside each caller is what keeps the two from drifting — the multiplier used to be spelled out
/// twice, once per pricing mode.</para>
///
/// <para><b>Two ways to ask, and the difference matters.</b> <see cref="FineOf(Product)"/> answers in
/// fine metal and needs no rate at all: a 14K piece carries <c>(0.100 + 0.585) × 2.00 = 1.370</c> grams of
/// has whatever gold costs today, and that is the number a jeweler recognises. <see cref="MoneyOf"/>
/// answers in money and is the only way to cost the pieces has cannot describe — a silver bracelet,
/// or a watch priced off a fixed cost. Both exist because neither is a special case of the other:
/// dividing a money cost by the has rate reintroduces a rate the gram-based answer never needed.</para>
///
/// <para>Pure arithmetic — nothing is fetched and no tenant is read. The caller supplies the rate.</para>
/// </remarks>
public static class ProductCost
{
    /// <summary>
    /// Fine metal the piece cost, in grams of its own metal: <c>(İşçilik + Milyem) × NetGram</c>.
    /// </summary>
    /// <returns>
    /// The grams and the register they are counted in, or <c>null</c> for anything this cannot answer
    /// honestly — a fixed-cost piece, or a gram-based row missing a field. <b>Not zero:</b> zero is a
    /// real cost and would report the piece as pure profit the moment it sold.
    /// </returns>
    /// <remarks>
    /// <para><b>Rate-free on purpose.</b> The gram rate a gold piece is priced off <i>is</i> the has rate,
    /// so <c>cost × rate ÷ rate</c> would be an exact round trip on paper and two roundings in practice.
    /// A silver fiş balances in has gümüş exactly the way a gold one balances in has altın: a 925
    /// bracelet of 40 g with 120 milyem of labour carries <c>(0.120 + 0.925) × 40 = 41.800</c> g of fine
    /// silver, no rate in the expression.</para>
    ///
    /// <para><b>The metal travels with the grams.</b> A bare <c>decimal?</c> is exactly how 46.25 g of
    /// fine silver came to be booked as gold — see <see cref="PureMetal.GoldGrams"/> — so the caller is
    /// handed the register and cannot put the figure in the wrong column.</para>
    /// </remarks>
    public static (FineMetal Metal, decimal Grams)? FineOf(Product product) =>
        FineOf(product.PricingMode, product.MetalType, product.Purity, product.NetWeight, product.Workmanship);

    /// <inheritdoc cref="FineOf(Product)"/>
    /// <remarks>
    /// The field-by-field overload, for the read path: a projected DTO carries the same five columns but
    /// is not a <see cref="Product"/>. One body, so the entity and the projection cannot answer
    /// differently — the failure mode a second copy of this arithmetic would have.
    /// </remarks>
    public static (FineMetal Metal, decimal Grams)? FineOf(
        PricingMode mode,
        MetalType? metal,
        Karat? purity,
        decimal? netWeight,
        decimal? workmanship
    ) =>
        (mode, metal, purity, netWeight, workmanship) switch
        {
            (PricingMode.GramBased, { } made, { } p, { } weight, { } labour) => (
                made.ToFineMetal(),
                ValuationMath.RoundFineGrams(FinenessWithLabour(p, labour) * weight)
            ),
            _ => null,
        };

    /// <summary>
    /// The fine metal in the piece itself — net gram × milyem, before any labour — the half of
    /// <see cref="FineOf(Product)"/> that is not işçilik.
    /// </summary>
    /// <returns><c>null</c> while the hallmark or the weight is missing.</returns>
    public static decimal? MetalShareOf(Karat? purity, decimal? netWeight) =>
        purity is { } p && netWeight is { } weight ? ValuationMath.RoundFineGrams(p.GetFineness() * weight) : null;

    /// <summary>
    /// Fine gold the piece cost, in grams — <see cref="FineOf(Product)"/> for a gold piece, <c>null</c>
    /// for anything else, a silver one included.
    /// </summary>
    public static decimal? PureGoldOf(Product product) => FineOf(product) is (FineMetal.Gold, var grams) ? grams : null;

    /// <summary>
    /// Fine silver the piece cost, in grams — <see cref="FineOf(Product)"/> for a silver piece, <c>null</c>
    /// for anything else, a gold one included.
    /// </summary>
    public static decimal? PureSilverOf(Product product) =>
        FineOf(product) is (FineMetal.Silver, var grams) ? grams : null;

    /// <summary>
    /// What the piece cost in money, at the rate its pricing mode is denominated against.
    /// </summary>
    /// <param name="rate">
    /// The metal gram rate for <see cref="PricingMode.GramBased"/>, in the display currency; the
    /// conversion factor from <c>FixedCostCurrency</c> to the display currency for
    /// <see cref="PricingMode.FixedCost"/>. <c>null</c> when neither is available — a feed outage, or a
    /// currency nothing quotes.
    /// </param>
    /// <returns><c>null</c> when the rate is missing or the row does not carry the fields its mode needs.</returns>
    public static decimal? MoneyOf(
        PricingMode mode,
        Karat? purity,
        decimal? netWeight,
        decimal? workmanship,
        decimal? fixedCost,
        decimal? rate
    ) =>
        (mode, purity, netWeight, workmanship, fixedCost, rate) switch
        {
            (PricingMode.GramBased, { } p, { } weight, { } labour, _, > 0m and { } r) => FinenessWithLabour(p, labour)
                * weight
                * r,
            (PricingMode.FixedCost, _, _, _, { } cost, > 0m and { } r) => cost * r,
            _ => null,
        };

    /// <summary>
    /// The piece's label — what it is meant to sell for, in money: <paramref name="moneyCost"/> plus the
    /// target margin, to the kuruş.
    /// </summary>
    /// <param name="moneyCost">What the piece cost, at full precision — <see cref="MoneyOf"/>'s answer.</param>
    /// <param name="profitMargin">Percentage, as stored on the product — <c>30.00</c> is 30%.</param>
    /// <remarks>
    /// <para><b>The one statement of it.</b> The product screen prints this figure and the fiş measures a
    /// seller's floor from it, and the two used to spell the expression out separately. At the default
    /// latitude the floor <i>is</i> the label, so the day they drifted by a kuruş, staff would be refused
    /// the price printed on the screen.</para>
    ///
    /// <para>Rounded once, on the product, by <see cref="ValuationMath.RoundMoney"/>: half a kuruş goes
    /// away from zero, as every money figure here does. <see cref="TargetFineOf"/> is the same rule in has.</para>
    /// </remarks>
    public static decimal LabelOf(decimal moneyCost, decimal profitMargin) =>
        ValuationMath.RoundMoney(moneyCost * (1 + profitMargin / 100m));

    /// <summary>
    /// The fine metal the piece is meant to fetch: <paramref name="fineCost"/> plus the target margin, in
    /// the same metal — has altın for a gold piece, has gümüş for a silver one.
    /// </summary>
    /// <param name="profitMargin">Percentage, as stored on the product — <c>30.00</c> is 30%.</param>
    /// <remarks>
    /// Named for its unit rather than left generic, because it rounds to three decimals. A money figure
    /// put through it would come back with a third decimal no price list has, and the mistake would look
    /// right.
    /// </remarks>
    public static decimal TargetFineOf(decimal fineCost, decimal profitMargin) =>
        ValuationMath.RoundFineGrams(fineCost * (1 + profitMargin / 100m));

    /// <summary>
    /// The coefficient a gram of this piece is priced by — its hallmark plus the labour the tenant put in.
    /// </summary>
    /// <remarks>
    /// <c>Workmanship</c> is a milyem coefficient, not money and not a percentage: 100 milyem of labour
    /// on a 585 piece is <c>0.100 + 0.585</c>. The validator bounds it to [0, 0.999].
    /// </remarks>
    private static decimal FinenessWithLabour(Karat purity, decimal workmanship) => workmanship + purity.GetFineness();
}
