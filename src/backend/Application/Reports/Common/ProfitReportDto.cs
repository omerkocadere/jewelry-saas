using KuyumSmart.Application.Vaults.Common;

namespace KuyumSmart.Application.Reports.Common;

/// <summary>
/// What the shop actually earned over a period, in grams of fine gold.
/// </summary>
/// <remarks>
/// <para><b>Has rather than lira, and that is the whole point.</b> A jeweler's position is metal, and
/// lira is only what that metal was worth at the time. Grams are also one unit across every currency a
/// fiş may be written in, so a shop selling in lira and dollars gets one honest total instead of two
/// that cannot be added.</para>
///
/// <para>No localized text travels here — dimensions carry their id and the name snapshotted on the
/// document. The payload is cached per tenant, not per language.</para>
/// </remarks>
public sealed record ProfitReportDto(
    DateOnly From,
    DateOnly To,
    ProfitTotalsDto Totals,
    IReadOnlyList<ProfitDayDto> Daily,
    IReadOnlyList<ProfitRankRowDto> ByProduct,
    IReadOnlyList<ProfitRankRowDto> BySeller,
    IReadOnlyList<ProfitRankRowDto> ByStore,
    IReadOnlyList<ProfitTenderRowDto> ByTender
);

/// <summary>The period's headline figures.</summary>
/// <param name="UnsealedDocumentCount">
/// Documents written while no gold rate was available, which therefore contribute nothing to any
/// figure here. A sale is never refused over a feed outage, so these exist; reporting them is what
/// stops a quiet week being read as a bad one.
/// </param>
/// <param name="UncostedLineCount">
/// Lines inside otherwise-sealed documents whose basis could not be established — a coin nobody
/// quoted, a piece missing a field. Summed from <c>SaleDocument.UncostedLineCount</c>, so it costs no
/// join.
/// </param>
/// <param name="TargetProfit">
/// What the labels said the shop would make: <c>Target − Cost</c>, over the same lines — a cash payout
/// or a coin sold at quote has no label and adds nothing here. Stated rather than left to the client,
/// because the pair below it is the comparison the whole report exists for.
/// </param>
/// <param name="FinenessSurplus">
/// The gold the period's buying took in above what the shop booked it at — the milyem it keeps and
/// has <b>not</b> earned. Deliberately outside <paramref name="TotalProfit"/>: it becomes profit only
/// when that metal leaves, and until then it is what covers the refinery and the assay. A screen
/// printing it beside the profit has to say which is which, or a good buying month reads as twice
/// the month it was.
/// </param>
/// <param name="TargetVariance">
/// <paramref name="ItemProfit"/> − <paramref name="TargetProfit"/>. Negative means the counter sold
/// under its labels, which is the same direction every other figure on the report runs in.
/// <b>Item profit only</b>, deliberately: a hurda bought well is real money but it is not the shop
/// hitting its price list, and folding it in here would let a good buying week hide a month of
/// discounting.
/// </param>
public sealed record ProfitTotalsDto(
    int DocumentCount,
    int UnsealedDocumentCount,
    int UncostedLineCount,
    decimal Cost,
    decimal Target,
    decimal Realized,
    decimal ItemProfit,
    decimal DrawerProfit,
    decimal TenderProfit,
    decimal TotalProfit,
    decimal TargetProfit,
    decimal TargetVariance,
    decimal FinenessSurplus
);

/// <summary>One day of the period. Days with no sales are absent rather than zero-filled.</summary>
public sealed record ProfitDayDto(DateOnly Day, int DocumentCount, decimal ItemProfit, decimal TenderProfit)
{
    public decimal TotalProfit => ItemProfit + TenderProfit;
}

/// <summary>
/// One row of a ranking — a product, a seller, a store.
/// </summary>
/// <param name="Id">
/// <c>null</c> when the dimension has none: a fiş written by a user who has since been removed still
/// has their name snapshotted on it, and dropping the row would lose the profit with it.
/// </param>
/// <param name="Label">
/// The name as snapshotted on the document, never joined. A seller who leaves and a product that is
/// trashed both have to keep reading correctly.
/// </param>
public sealed record ProfitRankRowDto(int? Id, string Label, int SaleCount, decimal Profit);

/// <summary>What taking one kind of valuable in earned over the period.</summary>
/// <remarks>
/// <para><b>Its own shape rather than <see cref="ProfitRankRowDto"/>.</b> That one is keyed by an
/// <c>int</c> and a valuable has no integer identity — a 22K hurda is four columns.</para>
///
/// <para>The label is left to the client for the reason <c>ByStore</c> leaves its own:
/// <c>ValuableNamer</c> is already there, and a name resolved on the server is a second copy that
/// goes stale the day a coin is renamed.</para>
/// </remarks>
public sealed record ProfitTenderRowDto(ValuableRefDto Asset, int TenderCount, decimal Profit);
