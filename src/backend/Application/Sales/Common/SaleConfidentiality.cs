namespace KuyumSmart.Application.Sales.Common;

/// <summary>
/// What a fiş made the shop, and who may read it.
/// </summary>
/// <remarks>
/// <para><b>One gate, every read path</b> — the same rule, and the same reason, as
/// <c>ProductConfidentiality</c>. Written as a <c>showsProfit ? x : y</c> per field it was fourteen
/// independent copies of one decision, and a field that is forgotten does not fail — it ships.</para>
///
/// <para><b>Applied last, over a fully built DTO.</b> The figures are wanted by whoever may see them
/// and have to be computed either way, so they are built and then removed. It also keeps this a pure
/// function over a DTO — testable without a user, a document or a database.</para>
///
/// <para><b>What is withheld from a reader who may not see earnings</b> — every role but the admins:
/// the fiş's profit rows and whether they could be computed, the sealed gold and silver rates, every
/// leg's <see cref="LegDto.FineValue"/>, and a fixed-cost line's cost and profit. A fiş's profit is
/// Σ has in − Σ has out and nothing else, so leaving the legs' has values would leave the profit one
/// subtraction away; and a fixed-cost line's cost beside its visible total <i>is</i> its profit.</para>
///
/// <para><b>For most fişler this is an honest UI, not a boundary.</b> What a seller still reads — the
/// goods themselves (a coin's count, a hurda's weight and karat on each leg; the list row's nominal
/// <c>PureGoldOut</c> and <c>PureGoldIn</c>, which drive its direction chip), the counter's own
/// negotiating figures
/// (<see cref="LegDto.StandardAmount"/>, <see cref="LegDto.RateUsed"/>) and the day's public rates — is
/// enough to rebuild the profit of a sarrafiye, hurda or money-only fiş: a coin's nominal has is its has
/// çarpanı unless the shop has set its own, hurda is weighed at its hallmark, and money converts at a
/// rate every screen in the shop prints. The trade reads those margins off its price board anyway, and
/// the owner chose to accept that rather than hide more: sellers do not see a profit or a has value on
/// the fiş, the list or its legs, and the Kasa screen keeps showing has values to every role.</para>
///
/// <para><b>The one real boundary is a piece's işçilik.</b> A barcoded piece counts for
/// <c>(milyem + işçilik) × net gram</c>, and the product endpoints withhold işçilik from StoreStaff
/// (<c>ProductConfidentiality</c>), so a seller cannot rebuild the profit of a fiş that sells pieces off
/// the shelf. A StockOfficer sees the product card, so from that role even this is an honest UI.</para>
///
/// <para><b>Withheld is its own value, never a fabricated one.</b> <c>IsProfitUncomputed</c> goes to
/// <c>null</c> rather than <c>false</c>: <c>false</c> beside an empty profit list would be a state no
/// real fiş is ever in, stated as if it were true.</para>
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
                // tell a seller whether the counter typed a number that day, which is exactly the fact
                // the rate itself was withheld to hide.
                PureGoldRateSource = null,
                PureSilverRate = null,
                Profits = [],
                IsProfitUncomputed = null,
                Legs = [.. dto.Legs.Select(Redact)],
            };

    /// <summary>
    /// The same strip over a list row — the second read path onto the same document.
    /// </summary>
    /// <remarks>
    /// The list is not a lighter version of the fiş, it is the one the counter has open all day. It
    /// carries its own record, so it has to pass through this gate by name: a column withheld in one
    /// place and printed in another teaches a reader that neither rule is real.
    /// </remarks>
    public static SaleDocumentListItemDto Redact(SaleDocumentListItemDto dto, bool showsProfit) =>
        showsProfit
            ? dto
            : dto with
            {
                Profits = [],
                IsProfitUncomputed = null,
                PureGoldRate = null,
                PureGoldRateSource = null,
            };

    /// <summary>One leg, without what it was worth to the shop.</summary>
    private static LegDto Redact(LegDto leg) =>
        leg with
        {
            FineValue = null,
            CostAmount = null,
            CostCurrency = null,
            Profit = null,
        };
}
