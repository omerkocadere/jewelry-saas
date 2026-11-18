using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;

namespace KuyumSmart.Application.Counterparties.Common;

/// <summary>
/// The single writer for "may this user see this card?".
/// </summary>
/// <remarks>
/// <para><b>A supplier's card says what the tenant paid.</b> Its account is debited with the has and the
/// labour of every delivery, so its balance and its statement are the cost of the goods on the shelf —
/// the figure withheld from the counter everywhere else (<see cref="ICurrentUser.CanSeeProductCost"/>).
/// A card that is not a <see cref="CounterpartyRole.Customer"/> is therefore read only by those who may
/// see cost: the owner and the stock officer.</para>
///
/// <para><b>Enforced in the query, never on the screen.</b> Every endpoint under <c>/api/Counterparties</c>
/// and <c>/api/CurrentAccounts</c> admits the counter, because serving a customer is the counter's
/// job, and the tenant filter knows nothing of roles — so a handler that forgets this hands a seller
/// the workshop's statement, and nothing in the response says so.</para>
///
/// <para><b>Out of sight reads as not found</b>, not as forbidden: a seller learns nothing about a
/// supplier by guessing ids, not even that the card exists.</para>
///
/// <para>One copy, for the reason <c>VaultAccess</c> is one copy: a second would be the one that
/// forgot a case.</para>
/// </remarks>
internal static class CounterpartyAccess
{
    /// <summary>Narrows cards to the ones this user may see.</summary>
    /// <remarks>
    /// Composable, and meant to be composed: a read that reaches a card by another road — a note, a
    /// special date, a ledger entry — captures this query and asks <c>Any</c> of it inside its own.
    /// </remarks>
    public static IQueryable<Counterparty> VisibleTo(this IQueryable<Counterparty> counterparties, ICurrentUser user) =>
        user.CanSeeProductCost ? counterparties : counterparties.Where(c => c.Role == CounterpartyRole.Customer);

    /// <inheritdoc cref="VisibleTo(IQueryable{Counterparty}, ICurrentUser)" />
    /// <remarks>The same rule from the account's side, for the reads that enter through the ledger.</remarks>
    public static IQueryable<CurrentAccount> VisibleTo(this IQueryable<CurrentAccount> accounts, ICurrentUser user) =>
        user.CanSeeProductCost ? accounts : accounts.Where(a => a.Counterparty!.Role == CounterpartyRole.Customer);

    /// <summary>
    /// Says whether this user may reach the card <paramref name="counterpartyId"/>, or that there is no
    /// such card — the same answer for one that does not exist and one they may not see.
    /// </summary>
    public static async Task<Result> EnsureVisibleAsync(
        IApplicationDbContext context,
        ICurrentUser user,
        int counterpartyId,
        CancellationToken cancellationToken
    ) =>
        await context
            .Counterparties.AsNoTracking()
            .VisibleTo(user)
            .AnyAsync(c => c.Id == counterpartyId, cancellationToken)
            ? Result.Success()
            : Result.Failure(CounterpartyErrors.NotFound(counterpartyId));

    /// <summary>
    /// Whether this user may give a card <paramref name="role"/>. Anyone may make a customer; only
    /// those who may see cost may make — or unmake — a supplier.
    /// </summary>
    public static bool MayAssign(ICurrentUser user, CounterpartyRole role) =>
        role is CounterpartyRole.Customer || user.CanSeeProductCost;
}
