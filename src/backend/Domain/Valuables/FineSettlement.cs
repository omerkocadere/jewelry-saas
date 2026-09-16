using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// The register one document settles in, and the board that says what its legs are worth there.
/// </summary>
/// <param name="Metal">
/// The fiş's own metal, or <c>null</c> for a document that measures nothing in has — a watch, an
/// accessory, anything priced at a fixed cost, whose profit is money in its own currency.
/// </param>
/// <param name="Board">The day's rates and the shop's own multipliers, read once for this request.</param>
/// <remarks>
/// <para><b>Two facts that must never travel apart.</b> Every leg of a fiş is valued by the same pair:
/// change either one between two legs and the difference between the document's two sides is a profit
/// nobody made. Threaded as a pair through building a line, a tender and a residual, there is one
/// place for both to be decided and no call site free to decide differently.</para>
///
/// <para><b>A fixed-cost fiş answers <see cref="LegValuation.Unvalued"/> to everything, and that is
/// the truth rather than a gap.</b> A watch carries no has and neither does the money it was paid for
/// on that document; the fiş's profit is <see cref="Sales.FixedCostProfit"/>'s answer, folded from the
/// lines, and nothing on it consults a has figure. Stating it here once is what keeps
/// "fixed cost has no has value" out of every caller.</para>
/// </remarks>
public sealed record FineSettlement(FineMetal? Metal, ValuationBoard Board)
{
    /// <inheritdoc cref="FineValuation.Of"/>
    public LegValuation Of(ValuableRef asset, decimal quantity) =>
        Metal is { } metal ? FineValuation.Of(asset, quantity, metal, Board) : LegValuation.Unvalued;

    /// <inheritdoc cref="FineValuation.OfProduct"/>
    public LegValuation OfProduct(Product product) =>
        Metal is { } metal ? FineValuation.OfProduct(product, metal) : LegValuation.Unvalued;

    /// <inheritdoc cref="FineValuation.OfResidual"/>
    public LegValuation OfResidual(SettlementUnit unit, decimal amount) =>
        Metal is { } metal ? FineValuation.OfResidual(unit, amount, metal, Board) : LegValuation.Unvalued;

    /// <summary>The gram rate this document's money converts at, or <c>null</c> when nothing quotes it.</summary>
    public FineRate? RateIn(DisplayCurrency currency) => Metal is { } metal ? Board.RateFor(metal, currency) : null;
}
