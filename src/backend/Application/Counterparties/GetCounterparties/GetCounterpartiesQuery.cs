using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.CounterpartyTags.Common;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.GetCounterparties;

/// <summary>The customer list — paginated, filtered, with each customer's open balances.</summary>
/// <remarks>
/// Deliberately not cached. Every row carries current-account balances, and those move with each
/// collection taken at the counter; a cached list is a list that tells a seller a settled customer
/// still owes money.
/// </remarks>
public sealed record GetCounterpartiesQuery
    : QueryParamsBase,
        IQuery<PaginatedList<CounterpartyListItemDto>>,
        ITenantScoped
{
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of("fullName");

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    public CounterpartyType? Type { get; init; }

    /// <summary>Customers, wholesalers or workshops. Unset, every card the caller may see.</summary>
    public CounterpartyRole? Role { get; init; }

    /// <summary>Wholesalers and workshops only: the suppliers' list, which holds no customer.</summary>
    public bool? SuppliersOnly { get; init; }

    public string? City { get; init; }

    /// <summary>Customers carrying any of these tags.</summary>
    public int[]? TagIds { get; init; }

    public CounterpartyBalanceFilter? BalanceState { get; init; }

    /// <summary>KVKK marketing consent. The filter behind "who may we message".</summary>
    public bool? MarketingConsent { get; init; }
}

internal sealed class GetCounterpartiesQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetCounterpartiesQuery, PaginatedList<CounterpartyListItemDto>>
{
    public async Task<Result<PaginatedList<CounterpartyListItemDto>>> Handle(
        GetCounterpartiesQuery request,
        CancellationToken cancellationToken
    )
    {
        // Supplier cards are the owner's and the stock officer's to read — see CounterpartyAccess.
        var query = context
            .Counterparties.VisibleTo(currentUser)
            .WhereMatchesSearch(request.SearchTerm)
            .WhereIf(request.Type, c => c.Type == request.Type!.Value)
            .WhereIf(request.Role, c => c.Role == request.Role!.Value)
            .WhereIf(request.SuppliersOnly is true, c => c.Role != CounterpartyRole.Customer)
            .WhereIf(request.City, c => c.City == request.City)
            .WhereIf(request.TagIds, c => c.TagLinks.Any(l => request.TagIds!.Contains(l.CounterpartyTagId)))
            .WhereIf(request.MarketingConsent, c => c.MarketingConsent == request.MarketingConsent!.Value)
            .WhereBalanceState(request.BalanceState);

        // `countedOn: query` — the COUNT runs on the entity query, before the per-row subqueries are
        // projected: one that drags the balance and tag lookups along with it pays for data nobody reads.
        var page = await query
            .OrderBy(request.OrderBy ?? "fullName", GetCounterpartiesQuery.Sorts)
            .Select(c => new CounterpartyListItemDto(
                c.Id,
                c.FullName,
                c.Type,
                c.Role,
                c.PhoneNumber,
                c.City,
                c.MarketingConsent,
                c.TagLinks.Select(l => new CounterpartyTagChipDto(l.Tag!.Id, l.Tag.Name, l.Tag.Color)).ToList(),
                // Only what is open. A settled customer shows no chips rather than a row of zeros —
                // the list is scanned for who owes what.
                c.CurrentAccount!.Balances.Where(b => b.Balance != 0)
                    .OrderBy(b => b.Unit)
                    .Select(b => new CurrentAccountBalanceDto(b.Unit, b.Balance))
                    .ToList(),
                c.CurrentAccount.Entries.Max(e => (DateTimeOffset?)e.OccurredAt)
            ))
            .PageByAsync(request, countedOn: query, cancellationToken);

        return Result.Success(page);
    }
}
