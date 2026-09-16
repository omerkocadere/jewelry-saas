using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Reports.Common;

/// <summary>
/// What the shop earned over a period — işlem kârı, summed per unit.
/// </summary>
/// <remarks>
/// <para><b>Per unit, and never across units.</b> A gold fiş earns has altın, a silver one has gümüş,
/// and a watch earns money in the currency it was bought in. Every figure here is a list of
/// <see cref="ProfitUnitTotalDto"/> rows, one per unit that earned anything in the slice, and a screen
/// prints them side by side — "0,412 has altın · 5,000 has gümüş · 100 €". Adding them would produce a
/// number with no unit.</para>
///
/// <para>No localized text travels here — dimensions carry their id and the name snapshotted on the
/// document. The payload is cached per tenant, not per language.</para>
/// </remarks>
public sealed record ProfitReportDto(
    DateOnly From,
    DateOnly To,
    ProfitTotalsDto Totals,
    IReadOnlyList<ProfitDayDto> Daily,
    IReadOnlyList<ProfitRankRowDto> BySeller,
    IReadOnlyList<ProfitRankRowDto> ByStore
);

/// <summary>The period's headline figures.</summary>
/// <param name="DocumentCount">Every completed fiş in the period, computed or not.</param>
/// <param name="UncomputedDocumentCount">
/// Fişler that report no profit because a leg could not be valued — an outage on the rate, a coin the
/// catalog no longer carries. A sale is never refused over that, so these exist; counting them is what
/// stops a quiet week being read as a bad one.
/// </param>
/// <param name="Profits">What the computed fişler earned, one row per unit.</param>
public sealed record ProfitTotalsDto(
    int DocumentCount,
    int UncomputedDocumentCount,
    IReadOnlyList<ProfitUnitTotalDto> Profits
);

/// <summary>One day of the period. Days with no sales are absent rather than zero-filled.</summary>
public sealed record ProfitDayDto(DateOnly Day, int DocumentCount, IReadOnlyList<ProfitUnitTotalDto> Profits);

/// <summary>
/// One row of a ranking — a seller, a store.
/// </summary>
/// <param name="Id">
/// <c>null</c> when the dimension has none: a fiş written by a user who has since been removed still
/// has their name snapshotted on it, and dropping the row would lose the profit with it.
/// </param>
/// <param name="Label">
/// The name as snapshotted on the document, never joined — a seller who leaves has to keep reading
/// correctly. Empty for a store, whose name the client already holds.
/// </param>
/// <param name="SaleCount">Completed fişler in the slice, computed or not, whatever they earned in.</param>
/// <param name="Profits">What they earned, one row per unit, each with its own fiş count.</param>
public sealed record ProfitRankRowDto(int? Id, string Label, int SaleCount, IReadOnlyList<ProfitUnitTotalDto> Profits);

/// <summary>What a slice earned in one unit, and how many fişler earned it.</summary>
/// <param name="DocumentCount">
/// The fişler behind <paramref name="Amount"/> — only those that earned in this unit. A seller's gold
/// figure beside a count of every fiş they wrote, watches included, would read as "this much gold from
/// that many fişler", which it is not.
/// </param>
public sealed record ProfitUnitTotalDto(SettlementUnit Unit, decimal Amount, int DocumentCount);
