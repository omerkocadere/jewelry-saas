namespace KuyumSmart.Domain.Sales;

/// <summary>
/// What a document adds up to: money each way, and fine metal each way.
/// </summary>
/// <param name="ItemsTotal">What the customer took away, in the document's currency.</param>
/// <param name="TendersTotal">What the customer handed over, in the document's currency.</param>
/// <param name="PureGoldOut">Fine gold that went out, in grams at nominal fineness.</param>
/// <param name="PureGoldIn">Fine gold that came in, in grams at nominal fineness.</param>
/// <remarks>
/// <para><b>The whole document reduces to one subtraction.</b> Everything a fiş asserts about money
/// is <c>items − tenders</c>, and that number is the debt. It is computed here, in one place, so a
/// handler cannot arrive at it a second way.</para>
///
/// <para><b>Sign convention, matching the current-account ledger exactly:</b> positive means the
/// customer owes the tenant. A sign flipped here does not fail — it reverses a debt, and the tenant then
/// chases someone it owes money to. Nothing downstream can catch that, because a reversed balance is
/// a perfectly valid number.</para>
///
/// <para><b>The two gold figures are the direction of the physical gold, at hallmark.</b> The fiş list
/// reads them for its "Altın aldın / verdin / Takas / Para" chip and prints neither; every has a screen
/// prints is the valuation the profit was worked out from, carried on the lines as
/// <c>FineValue</c>.</para>
/// </remarks>
public readonly record struct SaleTotals(
    decimal ItemsTotal,
    decimal TendersTotal,
    decimal PureGoldOut,
    decimal PureGoldIn
)
{
    /// <summary>What a fiş's own lines add up to.</summary>
    /// <remarks>
    /// <b>The one derivation.</b> <c>SaleDocument.Complete</c> folds its totals through this, and a
    /// handler that needs them before the document exists — to ask for a customer, to size a residual
    /// — asks the same function of the same lines, so the two cannot disagree.
    /// </remarks>
    public static SaleTotals Of(IEnumerable<SaleDocumentItem> items, IEnumerable<SaleDocumentTender> tenders)
    {
        decimal itemsTotal = 0m,
            tendersTotal = 0m,
            pureGoldOut = 0m,
            pureGoldIn = 0m;

        foreach (var item in items)
        {
            itemsTotal += item.LineTotal;
            pureGoldOut += item.PureGoldGrams;
        }

        foreach (var tender in tenders)
        {
            tendersTotal += tender.LineAmount;
            pureGoldIn += tender.PureGoldGrams;
        }

        return new SaleTotals(itemsTotal, tendersTotal, pureGoldOut, pureGoldIn);
    }

    /// <summary>
    /// What is left on the current account. Positive: the customer owes (veresiye). Negative: the
    /// tenant owes.
    /// </summary>
    public decimal CurrentAccountAmount => ItemsTotal - TendersTotal;

    /// <summary>True when the document closes with nothing outstanding either way.</summary>
    public bool IsSettled => CurrentAccountAmount == 0m;
}
