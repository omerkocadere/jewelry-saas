using System.Diagnostics;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// What one leg of a fiş is worth in the fiş's own fine metal.
/// </summary>
/// <remarks>
/// <para><b>One rule, one place.</b> A fiş's profit is the has of everything that came in minus the
/// has of everything that went out, so every leg — a ring, a handful of hurda, two çeyrek, a banknote,
/// what is left on the customer's account — has to reduce to the same unit by the same arithmetic.
/// Written per leg kind at each call site it would be written differently at least once, and a
/// document whose two sides were measured differently reports a profit nobody made.</para>
///
/// <para><b>Metal counts at what the shop counts it at, never at what it paid.</b> That is the whole
/// mechanism: a shop that buys 22K at 890 milyem and counts it at 900 earns ten milyem a gram the
/// moment the chain crosses the counter, and it is the has milyemi — not the buying one — that says
/// so. Prices are <see cref="ValuationMath"/>'s business and take no part here.</para>
///
/// <para><b>No rate is fetched and no tenant is read.</b> Everything variable arrives on the
/// <see cref="ValuationBoard"/>, which is what lets every figure below be pinned by a test with no
/// database and no feed behind it.</para>
/// </remarks>
public static class FineValuation
{
    /// <summary>
    /// What <paramref name="quantity"/> of <paramref name="asset"/> counts for in
    /// <paramref name="metal"/>.
    /// </summary>
    /// <param name="metal">
    /// The fiş's own metal. Money converts at this metal's gram rate — a banknote inside a silver fiş
    /// is has gümüş and stays there — and a metal valuable of the other metal is a programmer error,
    /// not a runtime case: <c>SaleKinds.Of</c> has already refused a mixed document.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="quantity"/> is negative.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="asset"/> is made of the other metal, or is not a valid valuable reference.
    /// </exception>
    public static LegValuation Of(ValuableRef asset, decimal quantity, FineMetal metal, ValuationBoard board)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(quantity);

        if (!asset.IsValid())
            throw new InvalidOperationException($"'{asset.AssetKey}' is not a valid valuable reference.");

        // Money is made of no metal and belongs to whichever one the fiş settles in.
        if (asset.Kind == ValuableKind.Cash)
            return OfCash(asset.Currency!.Value, quantity, metal, board);

        if (MetalOf(asset.Kind) != metal)
            throw new InvalidOperationException(
                $"'{asset.AssetKey}' is not made of the metal a {metal} fiş settles in."
            );

        return asset switch
        {
            // The coin's own has figure: the market settles a çeyrek at 1,605 where its metal assays
            // to 1,606664, and every sarrafiye board in the country quotes the former.
            { GoldCoinId: { } coinId } => Fine(board.CoinPureGoldOf(coinId) * quantity),

            // Hurda counts at the shop's own has milyemi; a bar at its hallmark, because a stamped bar
            // is assayed and carries no milyem spread to set. 999 is the only hallmark a silver bar
            // exists at, so its arm needs no board entry either.
            { Kind: ValuableKind.ScrapGold, Purity: { } purity } => Fine(quantity * board.ScrapFinenessOf(purity)),
            { Kind: ValuableKind.GoldBar, Purity: { } purity } => Fine(PureMetal.GoldGrams(purity, quantity)),
            { Kind: ValuableKind.SilverBar, Purity: { } purity } => Fine(PureMetal.Grams(purity, quantity)),

            _ => throw new UnreachableException($"No has value for {asset.Kind} — IsValid should have refused it."),
        };
    }

    /// <summary>
    /// What one piece off the shelf counts for, in <paramref name="metal"/>.
    /// </summary>
    /// <param name="metal">
    /// The fiş's own metal, exactly as in <see cref="Of"/>. <b>Taken rather than read off the piece</b>,
    /// because a silver bracelet on a gold fiş would otherwise come back as a plain number of grams
    /// and be added to the has altın column — the piece knows what it is made of and only the document
    /// knows what that means.
    /// </param>
    /// <remarks>
    /// <para><b>No rate in the expression at all.</b> A 14K ring of 2,00 g with 272 milyem of labour
    /// carries <c>(0,272 + 0,585) × 2,00 = 1,714</c> g of has whatever gold costs today, and that is
    /// the figure a jeweler recognises. Crossing it through money and back would multiply and divide
    /// by the same number and pay two roundings for it.</para>
    ///
    /// <para>A gram-based row missing a field comes back <see cref="LegValuation.Unvalued"/> rather
    /// than zero: an incomplete card leaves the fiş uncomputed, it does not make the piece free. A row
    /// carrying no metal type at all is the same case — the validator requires one on every write, and
    /// refusing a document over a stale row would close the counter.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The piece is made of the other metal, or is priced at a fixed cost — which is not measured in
    /// has at all, its profit being money in its own currency (<see cref="Sales.FixedCostProfit"/>).
    /// </exception>
    public static LegValuation OfProduct(Product product, FineMetal metal) =>
        product switch
        {
            { PricingMode: PricingMode.FixedCost } => throw new InvalidOperationException(
                $"Product {product.Code} is priced at a fixed cost and carries no has value — see FixedCostProfit."
            ),
            { PricingMode: PricingMode.GramBased, MetalType: { } made } when MetalOf(made) != metal =>
                throw new InvalidOperationException(
                    $"Product {product.Code} is {made} and cannot be measured on a {metal} fiş."
                ),
            { PricingMode: PricingMode.GramBased, MetalType: Products.MetalType.Gold } => new(
                ProductCost.PureGoldOf(product)
            ),
            { PricingMode: PricingMode.GramBased, MetalType: Products.MetalType.Silver } => new(
                ProductCost.PureSilverOf(product)
            ),
            _ => LegValuation.Unvalued,
        };

    /// <summary>
    /// What a sum of money counts for: the amount divided by the fiş metal's own gram rate.
    /// </summary>
    /// <param name="amount">
    /// Signed. A payout is negative to its caller and stays negative through the division — dropping
    /// the sign would turn money the shop handed over into money it took in.
    /// </param>
    /// <remarks>
    /// Gold reads <c>HAS_ALTIN</c>/<c>HAS_USD</c>/<c>HAS_EUR</c> and silver <c>GUMUS_TL</c>/
    /// <c>XAG_USD</c>/<c>XAG_EUR</c>. <b>Never the other metal's rate</b>: a silver fiş's profit is
    /// has gümüş, and converting its lira at the gold rate would report the shop's silver margin as
    /// gold it never owned.
    /// </remarks>
    public static LegValuation OfMoney(
        decimal amount,
        DisplayCurrency currency,
        FineMetal metal,
        ValuationBoard board
    ) =>
        board.RateFor(metal, currency) is { Price: > 0m } rate
            ? new LegValuation(ValuationMath.FineGramsOf(amount, rate.Price))
            : LegValuation.Unvalued;

    /// <summary>
    /// What a fiş leaves on the customer's account counts for.
    /// </summary>
    /// <param name="unit">The register the debt is carried in — the document's money, or fine grams.</param>
    /// <param name="amount">
    /// Signed, in <paramref name="unit"/>. Positive means the customer owes, which is a receivable
    /// coming in; the caller decides which side of the difference it lands on.
    /// </param>
    /// <remarks>
    /// <para><b>A debt already carried in grams is already the answer.</b> It was converted once, at
    /// the rate the two of them agreed, and re-deriving it here would restate what they settled on.</para>
    ///
    /// <para><b>Nothing left is worth nothing, in any register and at any rate</b> — checked first, so
    /// it holds for a zero in any unit. A fiş that settled carries a zero residual in its own money;
    /// asked of the board, that zero would come back unvalued whenever the feed is quiet, and a barter
    /// — hurda in, a çeyrek out, not a lira on it — would lose its profit figure over a rate nothing on
    /// it needs.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// A debt that is not zero is carried in the other metal's grams — a gold fiş leaving a has gümüş
    /// balance. The classifier refuses such a document before it is written.
    /// </exception>
    public static LegValuation OfResidual(SettlementUnit unit, decimal amount, FineMetal metal, ValuationBoard board) =>
        unit switch
        {
            _ when amount == 0m => new LegValuation(0m),
            _ when unit == metal.ToSettlementUnit() => new LegValuation(ValuationMath.RoundFineGrams(amount)),
            _ when unit.IsMetal() => throw new InvalidOperationException(
                $"A {metal} fiş cannot carry a residual in {unit}."
            ),
            _ => OfCash(unit, amount, metal, board),
        };

    /// <summary>
    /// Cash named by its settlement unit, which is how a drawer and a ledger both spell it.
    /// </summary>
    /// <remarks>
    /// Sterling comes back unvalued: the feed quotes no has pair for it, so nothing can say what a
    /// GBP note is worth in gold, and an unvalued leg leaves the whole fiş uncomputed rather than
    /// reported short by one line.
    /// </remarks>
    private static LegValuation OfCash(SettlementUnit unit, decimal amount, FineMetal metal, ValuationBoard board) =>
        unit.ToDisplayCurrency() is { } currency ? OfMoney(amount, currency, metal, board) : LegValuation.Unvalued;

    /// <summary>The module's fine-gram precision, lifted over "nothing could say".</summary>
    private static LegValuation Fine(decimal? fineGrams) =>
        fineGrams is { } grams ? new LegValuation(ValuationMath.RoundFineGrams(grams)) : LegValuation.Unvalued;

    /// <summary>
    /// The metal a countable valuable is made of, or <c>null</c> for money, which is made of none.
    /// </summary>
    /// <remarks>
    /// <para>A gold valuable inside a silver fiş is not a condition to degrade over: the only way one
    /// arrives is a caller that skipped <see cref="Sales.SaleKinds"/>, and quietly valuing it at the
    /// other metal's rate would put silver grams in a gold column with every figure downstream adding
    /// up.</para>
    ///
    /// <para><b>Public because a caller valuing a drawer has to ask before it calls
    /// <see cref="Of"/></b>, which throws on the wrong register rather than guessing. <c>null</c> for cash
    /// is the useful half for <c>VaultHoldings</c>: money is made of no metal, so it moves neither total
    /// there. The Kasa card asks a different question — which column to print money in — and answers it
    /// itself.</para>
    /// </remarks>
    public static FineMetal? MetalOf(ValuableKind kind) =>
        kind switch
        {
            ValuableKind.GoldCoin or ValuableKind.ScrapGold or ValuableKind.GoldBar => FineMetal.Gold,
            ValuableKind.SilverBar => FineMetal.Silver,
            _ => null,
        };

    /// <summary>The register a piece off the shelf settles in, given what it is made of.</summary>
    /// <remarks>
    /// The whole distance between the two enums, in one line: <c>MetalType</c> is a material and
    /// <see cref="FineMetal"/> is a register. Every crossing between them on this side goes through
    /// here, so "silver jewelry settles in has gümüş" is stated once.
    /// </remarks>
    private static FineMetal MetalOf(Products.MetalType metal) =>
        metal == Products.MetalType.Gold ? FineMetal.Gold : FineMetal.Silver;
}
