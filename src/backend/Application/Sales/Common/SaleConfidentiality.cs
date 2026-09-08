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
                UncostedLineCount = 0,
                Items = [.. dto.Items.Select(Redact)],
                Tenders = [.. dto.Tenders.Select(Redact)],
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
        tender with { PureGoldValue = null, ProfitPureGoldGrams = null };
}
