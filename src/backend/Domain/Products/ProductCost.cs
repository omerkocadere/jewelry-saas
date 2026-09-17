using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Products;

/// <summary>
/// What a piece cost the shop, and what it is meant to sell for — the two figures a realised profit
/// is measured against.
/// </summary>
/// <remarks>
/// <para><b>Cost is the price formula without the margin.</b> A gram-based piece is priced at
/// <c>(Workmanship + Fineness) × NetWeight × Rate × (1 + ProfitMargin/100)</c>; strip the last factor
/// and what is left is what the metal and the labour came to. Writing that subtraction here rather
/// than beside each caller is what keeps the two from drifting — the multiplier used to be spelled out
/// twice, once per pricing mode.</para>
///
/// <para><b>Two ways to ask, and the difference matters.</b> <see cref="PureGoldOf"/> answers in fine
/// gold and needs no rate at all: a 14K piece carries <c>(0.100 + 0.585) × 2.00 = 1.370</c> grams of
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
    /// Fine gold the piece cost, in grams: <c>(İşçilik + Milyem) × NetGram</c>.
    /// </summary>
    /// <returns>
    /// <c>null</c> for anything this cannot answer honestly — a fixed-cost piece, a silver one, or a
    /// gram-based row missing a field. <b>Not zero:</b> zero is a real cost and would report a silver
    /// bracelet as pure profit the moment it sold.
    /// </returns>
    /// <remarks>
    /// Rate-free on purpose. The gram rate a gold piece is priced off <i>is</i> the has rate, so
    /// <c>cost × rate ÷ rate</c> would be an exact round trip on paper and two roundings in practice.
    /// </remarks>
    public static decimal? PureGoldOf(Product product) =>
        PureGoldOf(product.PricingMode, product.MetalType, product.Purity, product.NetWeight, product.Workmanship);

    /// <inheritdoc cref="PureGoldOf(Product)"/>
    /// <remarks>
    /// The field-by-field overload, for the read path: a projected DTO carries the same five columns but
    /// is not a <see cref="Product"/>. One body, so the entity and the projection cannot answer
    /// differently — the failure mode a second copy of this arithmetic would have.
    /// </remarks>
    public static decimal? PureGoldOf(
        PricingMode mode,
        MetalType? metal,
        Karat? purity,
        decimal? netWeight,
        decimal? workmanship
    ) =>
        (mode, metal, purity, netWeight, workmanship) switch
        {
            (PricingMode.GramBased, Products.MetalType.Gold, { } p, { } weight, { } labour) =>
                ValuationMath.RoundFineGrams(FinenessWithLabour(p, labour) * weight),
            _ => null,
        };

    /// <summary>
    /// Fine silver the piece cost, in grams: <c>(İşçilik + Milyem) × NetGram</c>.
    /// </summary>
    /// <returns>
    /// <c>null</c> for anything this cannot answer honestly — a fixed-cost piece, a gold one, or a
    /// gram-based row missing a field.
    /// </returns>
    /// <remarks>
    /// <para><b>The same arithmetic as <see cref="PureGoldOf(Product)"/>, and it has to be.</b> A
    /// silver fiş balances in has gümüş exactly the way a gold one balances in has altın: a 925
    /// bracelet of 40 g with 120 milyem of labour carries <c>(0.120 + 0.925) × 40 = 41.800</c> g of
    /// fine silver, no rate in the expression. Silver had no has answer at all before the fiş started
    /// settling in it, and reached the profit figures through a money cost divided by the <i>gold</i>
    /// rate — which reported a silver bracelet's margin as gold the shop never owned.</para>
    ///
    /// <para><b>Separate from <see cref="PureGoldOf(Product)"/> rather than one metal-agnostic
    /// method</b>, because the caller has to know which column the grams belong in. A single answer
    /// returning a bare <c>decimal?</c> is exactly how 46.25 g of fine silver came to be booked as
    /// gold — see <see cref="PureMetal.GoldGrams"/>.</para>
    /// </remarks>
    public static decimal? PureSilverOf(Product product) =>
        PureSilverOf(product.PricingMode, product.MetalType, product.Purity, product.NetWeight, product.Workmanship);

    /// <inheritdoc cref="PureSilverOf(Product)"/>
    /// <remarks>
    /// The field-by-field overload, for the read path — the silver twin of
    /// <see cref="PureGoldOf(PricingMode, MetalType?, Karat?, decimal?, decimal?)"/>, and one body for the
    /// same reason.
    /// </remarks>
    public static decimal? PureSilverOf(
        PricingMode mode,
        MetalType? metal,
        Karat? purity,
        decimal? netWeight,
        decimal? workmanship
    ) =>
        (mode, metal, purity, netWeight, workmanship) switch
        {
            (PricingMode.GramBased, Products.MetalType.Silver, { } p, { } weight, { } labour) =>
                ValuationMath.RoundFineGrams(FinenessWithLabour(p, labour) * weight),
            _ => null,
        };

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
            (PricingMode.GramBased, { } p, { } weight, { } labour, _, > 0m and { } r) =>
                FinenessWithLabour(p, labour) * weight * r,
            (PricingMode.FixedCost, _, _, _, { } cost, > 0m and { } r) => cost * r,
            _ => null,
        };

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
    /// The coefficient a gram of this piece is priced by — its hallmark plus the labour the shop put in.
    /// </summary>
    /// <remarks>
    /// <c>Workmanship</c> is a milyem coefficient, not money and not a percentage: 100 milyem of labour
    /// on a 585 piece is <c>0.100 + 0.585</c>. The validator bounds it to [0, 0.999].
    /// </remarks>
    private static decimal FinenessWithLabour(Karat purity, decimal workmanship) =>
        workmanship + purity.GetFineness();
}
