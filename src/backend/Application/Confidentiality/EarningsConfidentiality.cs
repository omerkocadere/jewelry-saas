using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;

namespace KuyumSmart.Application.Confidentiality;

/// <summary>
/// What the shop earned and what it valued its goods at, and who may read either.
/// </summary>
/// <remarks>
/// <para><b>One component per role gate, every read path.</b> This is the one place that decides what
/// <c>ICurrentUser.CanSeeEarnings</c> hides, as <c>ProductConfidentiality</c> is for
/// <c>CanSeeProductCost</c>; a handler reads the flag and hands it over, nothing more. Written as a
/// <c>showsProfit ? x : y</c> per field it was fourteen independent copies of one decision; after that,
/// the day summary and the customer card each gated their has by hand again — and a field somebody
/// forgets does not fail, it ships. Every shape this gate governs is redacted here, and the allow-list
/// test beside it names each one, so a figure added to any of them is either named as readable or
/// withheld.</para>
///
/// <para><b>Beside the features, not under one.</b> It redacts a fiş, a period of fişler, a
/// customer's fişler and a drawer's transactions, so it lives at the nearest folder all of them share. Not in
/// <c>Application/Common</c>, which knows no feature and should not start here.</para>
///
/// <para><b>Applied last, over a fully built DTO.</b> The figures are wanted by whoever may see them
/// and have to be computed either way, so they are built and then removed. It also keeps this a pure
/// function over a DTO — testable without a user, a document or a database — and it keeps a handler
/// from deciding again, inline, what a seller may read.</para>
///
/// <para><b>What is withheld from a reader who may not see earnings</b> — every role but the admins:
/// <list type="bullet">
/// <item>the fiş's profit rows and whether they could be computed, every leg's
/// <see cref="LegDto.FineValue"/>, and a fixed-cost line's cost and profit. A fiş's profit is Σ has in
/// − Σ has out and nothing else, so leaving the legs' has values would leave the profit one
/// subtraction away; and a fixed-cost line's cost beside its visible total <i>is</i> its profit;</item>
/// <item>every has on the day summary's goods — per row, per side, and the net — and the has a customer
/// has bought. Each is a sum of the same <c>FineValue</c>s, and a piece's includes its işçilik.</item>
/// </list>
/// A drawer's history is on the list only through the fişler it shows whole: a movement is a quantity
/// and nothing else, so it carries no earning to withhold.</para>
///
/// <para><b>A rate is not withheld, and withholding one never was a boundary.</b> The gold and silver
/// rates a fiş was sealed at stay on it for every role. They are what the counter quoted out loud, the
/// shop's rate bar prints them to everybody all day, and the customer's copy of the fiş is the only
/// record of what the metal cost at that minute — a seller who could not read it could not date their
/// own fiş. Nulling them here would also hide nothing: a hurda, sarrafiye or bar leg carries that same
/// gram rate as <see cref="LegDto.RateUsed"/>, which a seller reads by name, so one of the two would
/// have had to go and the owner's answer was that a rate is public.</para>
///
/// <para><b>For most fişler this is an honest UI, not a boundary.</b> What a seller still reads — the
/// goods themselves (a coin's count, a hurda's weight and karat on each leg; the list row's nominal
/// <c>PureGoldOut</c> and <c>PureGoldIn</c>, which drive its direction chip), the counter's own
/// negotiating figures (<see cref="LegDto.StandardAmount"/>, <see cref="LegDto.RateUsed"/>) and the
/// rates the fiş was sealed at — is enough to rebuild the profit of a sarrafiye, hurda or money-only fiş: a
/// coin's nominal has is its has çarpanı unless the shop has set its own, hurda is weighed at its
/// hallmark, and money converts at a rate every screen in the shop prints. The trade reads those
/// margins off its price board anyway, and the owner chose to accept that rather than hide more:
/// sellers do not see a profit or a valued has anywhere, and the Kasa screen keeps showing has values
/// to every role.</para>
///
/// <para><b>The one real boundary is a piece's işçilik.</b> A barcoded piece counts for
/// <c>(milyem + işçilik) × net gram</c>, and the product endpoints withhold işçilik from StoreStaff
/// (<c>ProductConfidentiality</c>), so a seller cannot rebuild the has of a piece off the shelf — on
/// the fiş, on the day summary or on the customer card. A StockOfficer sees the product card, so from
/// that role even this is an honest UI.</para>
///
/// <para><b>Withheld is its own value, never a fabricated one.</b> A withheld list goes empty and a
/// withheld figure goes <c>null</c> — <c>IsProfitUncomputed</c> included, rather than <c>false</c>,
/// which beside an empty profit list would be a state no real fiş is ever in, stated as if it were
/// true.</para>
/// </remarks>
public static class EarningsConfidentiality
{
    /// <summary>
    /// Strips everything that says what the fiş earned, unless <paramref name="showsEarnings"/>.
    /// </summary>
    /// <param name="showsEarnings">
    /// <c>currentUser.CanSeeEarnings</c> at every call site. Passed rather than read here so this stays
    /// a pure function over a DTO.
    /// </param>
    public static SaleDocumentDto Redact(SaleDocumentDto dto, bool showsEarnings) =>
        showsEarnings
            ? dto
            : dto with
            {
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
    /// <param name="showsEarnings"><c>currentUser.CanSeeEarnings</c>, as everywhere.</param>
    public static SaleDocumentListItemDto Redact(SaleDocumentListItemDto dto, bool showsEarnings) =>
        showsEarnings
            ? dto
            : dto with { Profits = [], IsProfitUncomputed = null };

    /// <summary>
    /// A period's takings with the money and the counts intact, and no has anywhere in its goods.
    /// </summary>
    /// <remarks>
    /// The endpoint is the counter's own day summary and is open to every tenant role. Each row keeps
    /// its register — the fiş's kind, which the seller rang up — because that is what tells a gold ring
    /// from a silver bracelet on the card; only what the rows were worth goes.
    /// </remarks>
    /// <param name="showsEarnings"><c>currentUser.CanSeeEarnings</c>, as everywhere.</param>
    public static SalesSummaryDto Redact(SalesSummaryDto dto, bool showsEarnings) =>
        showsEarnings
            ? dto
            : dto with
            {
                Goods = dto.Goods with
                {
                    Sold = Redact(dto.Goods.Sold),
                    Bought = Redact(dto.Goods.Bought),
                    Net = [],
                },
            };

    /// <summary>
    /// A customer's card with what they paid and how often, and not the has of what they took.
    /// </summary>
    /// <remarks>
    /// Read at the counter, mid-sale, by whoever is serving them. The lira total stays: it is what the
    /// customer paid, which the seller rang up.
    /// </remarks>
    /// <param name="showsEarnings"><c>currentUser.CanSeeEarnings</c>, as everywhere.</param>
    public static Counterparty360Dto Redact(Counterparty360Dto dto, bool showsEarnings) =>
        showsEarnings ? dto : dto with { HasBought = [] };

    /// <summary>
    /// A drawer's transaction with what crossed and where, and not what the fiş earned.
    /// </summary>
    /// <remarks>
    /// The Kasa Hareketleri list shows a fiş whole, so it is a third read path onto the same document
    /// and withholds what the document withholds: the profit and every leg's has value. A transaction
    /// that is not a fiş earns nothing and carries no profit to withhold; its <c>null</c> stays
    /// <c>null</c>, so the shape a seller reads does not change with the kind of row.
    /// </remarks>
    /// <param name="showsEarnings"><c>currentUser.CanSeeEarnings</c>, as everywhere.</param>
    public static VaultTransactionDto Redact(VaultTransactionDto dto, bool showsEarnings)
    {
        if (showsEarnings)
            return dto;

        return dto with
        {
            Profits = dto.Profits is null ? null : [],
            IsProfitUncomputed = null,
            Legs = [.. dto.Legs.Select(Redact)],
        };
    }

    /// <summary>One leg, without what it was worth to the shop.</summary>
    private static LegDto Redact(LegDto leg) =>
        leg with
        {
            FineValue = null,
            CostAmount = null,
            CostCurrency = null,
            Profit = null,
        };

    /// <summary>One side of a period's goods, counted and priced but not valued.</summary>
    private static GoodsSideDto Redact(GoodsSideDto side) =>
        side with
        {
            Fine = [],
            Rows = [.. side.Rows.Select(row => row with { Fine = null })],
        };
}
