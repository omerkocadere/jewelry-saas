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
/// <para><b>The whole difference goes, not just its answer.</b> A fiş's profit is Σ has in − Σ has out
/// and nothing else, so a seller holding every leg's <see cref="LegDto.FineValue"/> holds the profit
/// one subtraction away. Every leg's has value is withheld, and so are a fixed-cost line's cost and
/// profit — the cost plus the visible line total <i>is</i> the profit.</para>
///
/// <para><b>What deliberately survives, and why it rebuilds nothing:</b></para>
/// <list type="bullet">
/// <item><see cref="LegDto.PureGoldGrams"/> — the karat times the scale, printed on the fiş. The has a
/// piece counts for adds its işçilik, which the product endpoints already withhold.</item>
/// <item><see cref="LegDto.StandardAmount"/> — the counter's negotiating figure. It is priced at the
/// shop's <i>alış</i> milyem or çarpanı; profit is measured at the <i>has</i> one, which is on no
/// payload a seller can read.</item>
/// <item><see cref="LegDto.RateUsed"/> — the market quote the seller was shown at the counter. For a
/// hurda it is the day's has rate, which values the money legs but leaves every metal leg — the other
/// side of the difference — unknown.</item>
/// </list>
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
