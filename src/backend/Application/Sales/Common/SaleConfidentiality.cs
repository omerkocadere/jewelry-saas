namespace KuyumSmart.Application.Sales.Common;

/// <summary>
/// What a fiş made the shop, and who may read it.
/// </summary>
/// <remarks>
/// <para><b>One gate, every read path</b> — the same rule, and the same reason, as
/// <c>ProductConfidentiality</c>. The fiş's profit columns used to be gated by a
/// <c>showsProfit ? x : y</c> written out once per field, fourteen times across the document record
/// and both line mappers, with the flag threaded through each mapper as a parameter. Fourteen
/// independent copies of one decision is fourteen chances to add a fifteenth field and forget it, and
/// a field that is forgotten does not fail — it ships.</para>
///
/// <para><b>Applied last, over a fully built DTO.</b> Mapping conditionally instead reads as the
/// tighter rule while being the looser one: the totals are wanted by whoever may see them and have to
/// be computed either way, so they are built and then removed. It also keeps this a pure function over
/// a DTO — testable without a user, a document or a database.</para>
///
/// <para><b><see cref="SaleTenderDto.StandardAmount"/> deliberately survives.</b> It is what the seller
/// was shown at the counter to negotiate against — the shop's own standard value for the metal being
/// taken in, not a margin. What it would earn does not survive: <see cref="SaleTenderDto.PureGoldValue"/>
/// and the tender's profit both go. This carve-out is the field a second author is most likely to get
/// wrong in either direction, which is why it is stated here once rather than inferred per call site.</para>
///
/// <para><b>Zero rather than null for the document totals</b>, because the wire contract says these are
/// non-nullable and a seller's screen never reaches the block that prints them. The line-level figures
/// are nullable and go to <c>null</c> — there, null already means "not costed", and a redacted line is
/// honestly indistinguishable from one that could not be costed.</para>
/// </remarks>
public static class SaleConfidentiality
{
    /// <summary>
    /// Strips everything that says what the fiş earned, unless <paramref name="showsProfit"/>.
    /// </summary>
    /// <param name="showsProfit">
    /// <c>currentUser.CanSeeEarnings</c> at every call site. Passed rather than read here so this stays
    /// a pure function over a DTO.
    /// </param>
    public static SaleDocumentDto Redact(SaleDocumentDto dto, bool showsProfit) =>
        showsProfit
            ? dto
            : dto with
            {
                PureGoldRate = null,
                // Travels with the rate, not separately: a source with no rate beside it would still
                // tell a StoreStaff whether the counter typed a number that day, which is exactly the
                // fact the rate itself was withheld to hide.
                PureGoldRateSource = null,
                CostPureGold = 0m,
                TargetPureGold = 0m,
                RealizedPureGold = 0m,
                ItemProfitPureGold = 0m,
                TenderProfitPureGold = 0m,
                TotalProfitPureGold = 0m,
                // Withheld with the rest: it is the metal measured against what the shop paid for it,
                // and a reader who may not see the cost may not see the gap over it either.
                FinenessSurplusPureGold = 0m,
                UncostedLineCount = 0,
                Items = [.. dto.Items.Select(Redact)],
                Tenders = [.. dto.Tenders.Select(Redact)],
            };

    /// <summary>
    /// The same strip over a list row — the second read path onto the same document.
    /// </summary>
    /// <remarks>
    /// <para><b>The list is not a lighter version of the fiş, it is the one the counter has open all
    /// day.</b> It carries its own record rather than <see cref="SaleDocumentDto"/>, so it sat outside
    /// this gate and published a rate and a rate <i>source</i> that <see cref="Redact(SaleDocumentDto,
    /// bool)"/> deliberately nulls — two read paths stating opposite rules about one column.</para>
    ///
    /// <para><b><see cref="SaleDocumentListItemDto.TotalProfitPureGold"/> is nulled here rather than in
    /// the query's projection.</b> It used to be a <c>showsProfit ? … : null</c> in the SQL, which is
    /// one more place the decision lives — the fourteen inline ternaries this class was written to
    /// replace. The figure is a sum of two columns already on the row, so building it and removing it
    /// costs nothing worth keeping a second rule for.</para>
    ///
    /// <para><b>The rate goes even though a determined reader could approximate it</b> from the money
    /// and the fine grams already on the row. Approximating is not reading it, the fiş screen already
    /// withholds it, and a column that is withheld in one place and printed in another teaches a reader
    /// that neither rule is real. The <i>source</i> is reconstructible from nothing at all.</para>
    /// </remarks>
    public static SaleDocumentListItemDto Redact(SaleDocumentListItemDto dto, bool showsProfit) =>
        showsProfit
            ? dto
            : dto with
            {
                TotalProfitPureGold = null,
                PureGoldRate = null,
                PureGoldRateSource = null,
            };

    private static SaleItemDto Redact(SaleItemDto item) =>
        item with
        {
            CostPureGoldGrams = null,
            TargetPureGoldGrams = null,
            RealizedPureGoldGrams = null,
            ProfitPureGoldGrams = null,
        };

    private static SaleTenderDto Redact(SaleTenderDto tender) =>
        tender with
        {
            StandardPureGoldGrams = null,
            PureGoldValue = null,
            ProfitPureGoldGrams = null,
        };
}
