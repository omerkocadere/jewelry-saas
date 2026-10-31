using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Sales.Common;

/// <summary>What narrows a fiş list — implemented by the paged query, the export and the summary.</summary>
/// <remarks>
/// The export must select exactly what the screen selects, or the jeweler filters a list, exports it,
/// and gets a different set of rows than the one they were looking at. The summary totals the same
/// rows, so it answers through here too rather than repeating the predicates.
/// </remarks>
internal interface ISaleFilter
{
    int? VaultId { get; }
    int? CounterpartyId { get; }
    SaleDocumentStatus? Status { get; }

    /// <summary>Inclusive, and a calendar day rather than an instant — see <see cref="SaleFilters"/>.</summary>
    DateOnly? From { get; }

    /// <summary>Inclusive to the end of that day.</summary>
    DateOnly? To { get; }

    /// <summary>
    /// Free text over the fiş number and the customer's name — the two things a jeweler has when they
    /// go looking for one document. Null on the aggregate readers, which are asked about a period
    /// rather than about a fiş.
    /// <para>Named for <see cref="QueryParamsBase.SearchTerm"/>, which the paged query already
    /// inherits: a second spelling would put two free-text parameters on one endpoint, and the client
    /// generated from it offers both with nothing to say which one searches.</para>
    /// </summary>
    string? SearchTerm { get; }
}

internal static class SaleFilters
{
    /// <param name="reachableVaultIds">
    /// The drawers the caller may see. Applied here rather than left to each caller because the tenant
    /// filter does not narrow to a drawer: forget it and a seller reads every branch's takings.
    /// <para>Left as a query, not a materialised list: composed in, it becomes an <c>IN (SELECT …)</c>
    /// the server resolves alongside the page, which is how the vault-side handlers already spell it.
    /// Awaiting it first bought nothing but a round trip on every sales screen.</para>
    /// </param>
    /// <param name="customers">
    /// The customer rows <see cref="ISaleFilter.SearchTerm"/> matches names against. Passed in because a
    /// fiş holds only a <c>CounterpartyId</c> — the name lives one table away, and a document number is
    /// the half of the search nobody remembers.
    /// </param>
    public static IQueryable<SaleDocument> ApplySaleFilters(
        this IQueryable<SaleDocument> query,
        ISaleFilter filter,
        IQueryable<int> reachableVaultIds,
        IQueryable<Counterparty> counterparties
    )
    {
        // Days in, instants out — the conversion happens once, here, at an explicit UTC anchor.
        // Carrying instants instead is what slid the summary a day back: a browser at UTC+3 sends
        // local midnight as 21:00Z, and *that* instant's date is the day before the one picked.
        var fromUtc = filter.From?.AtMidnightUtc();

        // Exclusive upper bound over a full day: the caller names the last day, and a fiş at 14:00 on
        // it belongs in the range.
        var toExclusiveUtc = filter.To?.AtMidnightUtc().EndOfDayExclusive();

        // Trimmed once: a term arriving with a trailing space from a phone keyboard would otherwise
        // match nothing and look like a fiş that is not there. The name half is folded as the card's
        // key is (Counterparty.NameSearchKey), so "yilmaz" finds Yılmaz's fiş; the number half is
        // matched as typed.
        var term = filter.SearchTerm?.Trim();
        var name = Counterparty.NameSearchKeyOf(term ?? string.Empty);

        return query
            .Where(d => reachableVaultIds.Contains(d.VaultId))
            .WhereIf(filter.VaultId, d => d.VaultId == filter.VaultId!.Value)
            .WhereIf(filter.CounterpartyId, d => d.CounterpartyId == filter.CounterpartyId!.Value)
            .WhereIf(filter.Status, d => d.Status == filter.Status!.Value)
            .WhereIf(fromUtc, d => d.OccurredAt >= fromUtc!.Value)
            .WhereIf(toExclusiveUtc, d => d.OccurredAt < toExclusiveUtc!.Value)
            .WhereIf(
                term,
                d =>
                    d.DocumentNo.Contains(term!)
                    || counterparties.Any(c => c.Id == d.CounterpartyId && c.NameSearchKey.Contains(name))
            );
    }
}
