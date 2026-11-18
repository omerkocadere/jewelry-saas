using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;

namespace KuyumSmart.Application.CurrentAccounts.Common;

/// <summary>What narrows the balance list — implemented by the paged list and by its totals.</summary>
/// <remarks>
/// The totals above the table have to add up the rows the table is showing. Two readers each
/// spelling the predicates out would be a filtered list under the sum of a different one, and the
/// jeweler reading "atölyelere borcum" off the top has no way to tell which half is wrong.
/// </remarks>
internal interface IBalanceFilter
{
    /// <summary>Free text over the card's name and phone number.</summary>
    string? SearchTerm { get; }

    CounterpartyBalanceFilter? BalanceState { get; }

    /// <summary>Customers, wholesalers or workshops. Unset, every card the caller may see.</summary>
    CounterpartyRole? Role { get; }
}

internal static class BalanceFilters
{
    /// <param name="customers">
    /// The card rows the search and the role are matched against. Passed in because an account holds
    /// only a <c>CounterpartyId</c>.
    /// </param>
    /// <param name="user">
    /// Who is reading. Applied here rather than left to each caller because the tenant filter knows
    /// nothing of roles: forget it and a seller reads what the tenant owes every workshop — see
    /// <see cref="CounterpartyAccess"/>.
    /// </param>
    /// <remarks>
    /// <para><b>One subquery over the cards answers all three questions</b> — may this user see the
    /// card, does it match the search, is it of the role asked for — and it is applied on every read,
    /// the owner's unfiltered book included. It is also what keeps a deleted card's account out: the
    /// list's rows reach the card's name through a filtered required navigation, an inner join that drops
    /// such an account, so totals read without this subquery counted a balance no row showed.</para>
    ///
    /// <para><b>The search is the customer list's own</b> (<c>WhereMatchesSearch</c>), name or phone.
    /// This list used to match the name alone under a box that says "ad veya telefon".</para>
    /// </remarks>
    public static IQueryable<CurrentAccount> ApplyBalanceFilters(
        this IQueryable<CurrentAccount> accounts,
        IBalanceFilter filter,
        IQueryable<Counterparty> counterparties,
        ICurrentUser user
    )
    {
        var cards = counterparties
            .VisibleTo(user)
            .WhereMatchesSearch(filter.SearchTerm)
            .WhereIf(filter.Role, c => c.Role == filter.Role!.Value);

        return accounts.Where(a => cards.Any(c => c.Id == a.CounterpartyId)).WhereBalanceState(filter.BalanceState);
    }
}
