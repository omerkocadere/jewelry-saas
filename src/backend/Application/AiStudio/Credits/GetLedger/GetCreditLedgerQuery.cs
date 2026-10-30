using KuyumSmart.Application.AiStudio.Credits.Common;
using KuyumSmart.Domain.AiStudio.Credits;

namespace KuyumSmart.Application.AiStudio.Credits.GetLedger;

/// <summary>
/// Paged credit ledger (movement history) for a tenant. SuperAdmin may query any tenant via <c>TenantId</c>;
/// a TenantAdmin always reads their own tenant (the requested id is ignored), matching the resolution used
/// by <c>GetSubscriptionByTenant</c>. The platform reads the shop it names across shops (<c>AcrossShops()</c>);
/// a TenantAdmin reads its own shop's ledger as its scope does.
/// </summary>
public sealed record GetCreditLedgerQuery
    : QueryParamsBase,
        IQuery<PaginatedList<CreditTransactionDto>>,
        ITenantScoped,
        IOpenToSuperAdmin
{
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of("created");

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    public int TenantId { get; init; }

    /// <summary>Optional movement-type filter; null returns every type. Server-side because the ledger is paged —
    /// filtering in the client would only ever narrow the page already fetched.</summary>
    public CreditTransactionType? Type { get; init; }
}

internal sealed class GetCreditLedgerQueryHandler(IApplicationDbContext dbContext, ICurrentUser currentUser)
    : IQueryHandler<GetCreditLedgerQuery, PaginatedList<CreditTransactionDto>>
{
    public async Task<Result<PaginatedList<CreditTransactionDto>>> Handle(
        GetCreditLedgerQuery request,
        CancellationToken cancellationToken
    )
    {
        int tenantId;
        if (currentUser.IsSuperAdmin)
            tenantId = request.TenantId;
        else if (currentUser.IsTenantAdmin)
            tenantId = currentUser.TenantId!.Value;
        else
            return Result.Failure<PaginatedList<CreditTransactionDto>>(CreditErrors.AccessDenied);

        var movements = dbContext.DataScope.IsPlatform
            ? dbContext.CreditTransactions.AcrossShops()
            : dbContext.CreditTransactions;
        var query = movements
            .Where(t => t.TenantId == tenantId)
            .WhereIf(request.Type, t => t.Type == request.Type!.Value);

        var paged = await query
            .OrderBy(request.OrderBy ?? "created desc", GetCreditLedgerQuery.Sorts)
            .ProjectToPagedAsync<CreditTransactionDto>(request, cancellationToken);

        return paged;
    }
}
