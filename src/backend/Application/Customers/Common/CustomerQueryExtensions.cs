using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.Customers.Common;

/// <summary>Extensions used across customer query handlers.</summary>
public static class CustomerQueryExtensions
{
    /// <summary>
    /// Name-or-phone search, matching the way phone numbers are actually stored.
    /// </summary>
    /// <remarks>
    /// A phone number is stored as E.164, so a typed "0532 111" has to be reduced the same way before
    /// it can match — see <see cref="CustomerPhoneNumber.ToSearchDigits"/> for what "the same way"
    /// means. Written once because the list and the picker have to find the same customer: a seller
    /// who finds someone in the search box and not in the list has no way to tell which is lying.
    /// </remarks>
    public static IQueryable<Customer> WhereMatchesSearch(this IQueryable<Customer> query, string? term)
    {
        var trimmed = term?.Trim();
        var digits = CustomerPhoneNumber.ToSearchDigits(trimmed);
        var searchesByPhone = !string.IsNullOrEmpty(digits);

        return query.WhereIf(
            trimmed,
            c =>
                c.FullName.Contains(trimmed!)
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
    /// <para><b><see cref="CustomerBalanceFilter.Creditor"/> is not the mirror of
    /// <see cref="CustomerBalanceFilter.Debtor"/>.</b> It is "owed in something and owing in nothing" —
    /// a customer holding 12 g of credit while owing 5.000 ₺ is a debtor, because that is the one the
    /// shop has to act on. The extra <c>&amp;&amp; !Any(&gt; 0)</c> is the whole rule, and it is exactly
    /// the clause a second copy drops.</para>
    ///
    /// <para>Two overloads because the two screens enter from different roots — the customer list from
    /// <see cref="Customer"/>, the balance list from <see cref="CurrentAccount"/> — and EF needs a
    /// literal expression tree per root. The rule itself is stated once, here.</para>
    /// </remarks>
    public static IQueryable<Customer> WhereBalanceState(this IQueryable<Customer> query, CustomerBalanceFilter? state) =>
        query
            .WhereIf(state == CustomerBalanceFilter.Debtor, c => c.CurrentAccount!.Balances.Any(b => b.Balance > 0))
            .WhereIf(
                state == CustomerBalanceFilter.Creditor,
                c =>
                    c.CurrentAccount!.Balances.Any(b => b.Balance < 0)
                    && !c.CurrentAccount.Balances.Any(b => b.Balance > 0)
            )
            .WhereIf(state == CustomerBalanceFilter.Settled, c => !c.CurrentAccount!.Balances.Any(b => b.Balance != 0));

    /// <inheritdoc cref="WhereBalanceState(IQueryable{Customer}, CustomerBalanceFilter?)" />
    public static IQueryable<CurrentAccount> WhereBalanceState(
        this IQueryable<CurrentAccount> query,
        CustomerBalanceFilter? state
    ) =>
        query
            .WhereIf(state == CustomerBalanceFilter.Debtor, a => a.Balances.Any(b => b.Balance > 0))
            .WhereIf(
                state == CustomerBalanceFilter.Creditor,
                a => a.Balances.Any(b => b.Balance < 0) && !a.Balances.Any(b => b.Balance > 0)
            )
            .WhereIf(state == CustomerBalanceFilter.Settled, a => !a.Balances.Any(b => b.Balance != 0));
}
