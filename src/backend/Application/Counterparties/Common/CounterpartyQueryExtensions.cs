using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;

namespace KuyumSmart.Application.Counterparties.Common;

/// <summary>Extensions used across customer query handlers.</summary>
public static class CounterpartyQueryExtensions
{
    /// <summary>
    /// Name-or-phone search, matching the way names and phone numbers are actually stored.
    /// </summary>
    /// <remarks>
    /// Each half of the term is reduced the way its column is. A name is matched against its folded key
    /// (<see cref="Counterparty.NameSearchKey"/>), so "yilmaz", "YILMAZ" and "Yılmaz" find the same card. A
    /// phone number is stored as E.164, so a typed "0532 111" is reduced to its digits — see
    /// <see cref="CounterpartyPhoneNumber.ToSearchDigits"/> for what "the same way" means. Written once because
    /// the list and the picker have to find the same customer: a seller who finds someone in the search box
    /// and not in the list has no way to tell which is lying.
    /// </remarks>
    public static IQueryable<Counterparty> WhereMatchesSearch(this IQueryable<Counterparty> query, string? term)
    {
        var trimmed = term?.Trim();
        var name = Counterparty.NameSearchKeyOf(trimmed ?? string.Empty);
        var digits = CounterpartyPhoneNumber.ToSearchDigits(trimmed);
        var searchesByPhone = !string.IsNullOrEmpty(digits);

        return query.WhereIf(
            trimmed,
            c =>
                c.NameSearchKey.Contains(name)
                || (searchesByPhone && c.PhoneNumber != null && c.PhoneNumber.Contains(digits!))
        );
    }

    /// <summary>
    /// Narrows to who owes, who is owed, or who is square — judged across every unit at once.
    /// </summary>
    /// <remarks>
    /// <para>A customer who owes 12 g of has and nothing in lira is a debtor, which is why every clause
    /// asks <c>Any</c> over the balance rows rather than looking at one unit.</para>
    ///
    /// <para><b><see cref="CounterpartyBalanceFilter.Creditor"/> is not the mirror of
    /// <see cref="CounterpartyBalanceFilter.Debtor"/>.</b> It is "owed in something and owing in nothing" —
    /// a customer holding 12 g of credit while owing 5.000 ₺ is a debtor, because that is the one the
    /// tenant has to act on. The extra <c>&amp;&amp; !Any(&gt; 0)</c> is the whole rule, and it is exactly
    /// the clause a second copy drops.</para>
    ///
    /// <para>Two overloads because the two screens enter from different roots — the customer list from
    /// <see cref="Counterparty"/>, the balance list from <see cref="CurrentAccount"/> — and EF needs a
    /// literal expression tree per root. The rule itself is stated once, here.</para>
    /// </remarks>
    public static IQueryable<Counterparty> WhereBalanceState(
        this IQueryable<Counterparty> query,
        CounterpartyBalanceFilter? state
    ) =>
        query
            .WhereIf(state == CounterpartyBalanceFilter.Debtor, c => c.CurrentAccount!.Balances.Any(b => b.Balance > 0))
            .WhereIf(
                state == CounterpartyBalanceFilter.Creditor,
                c =>
                    c.CurrentAccount!.Balances.Any(b => b.Balance < 0)
                    && !c.CurrentAccount.Balances.Any(b => b.Balance > 0)
            )
            .WhereIf(
                state == CounterpartyBalanceFilter.Settled,
                c => !c.CurrentAccount!.Balances.Any(b => b.Balance != 0)
            );

    /// <inheritdoc cref="WhereBalanceState(IQueryable{Counterparty}, CounterpartyBalanceFilter?)" />
    public static IQueryable<CurrentAccount> WhereBalanceState(
        this IQueryable<CurrentAccount> query,
        CounterpartyBalanceFilter? state
    ) =>
        query
            .WhereIf(state == CounterpartyBalanceFilter.Debtor, a => a.Balances.Any(b => b.Balance > 0))
            .WhereIf(
                state == CounterpartyBalanceFilter.Creditor,
                a => a.Balances.Any(b => b.Balance < 0) && !a.Balances.Any(b => b.Balance > 0)
            )
            .WhereIf(state == CounterpartyBalanceFilter.Settled, a => !a.Balances.Any(b => b.Balance != 0));
}
