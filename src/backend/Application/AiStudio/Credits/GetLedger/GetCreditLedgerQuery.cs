using KuyumSmart.Application.AiStudio.Credits.Common;
using KuyumSmart.Domain.AiStudio.Credits;

namespace KuyumSmart.Application.AiStudio.Credits.GetLedger;

/// <summary>
/// Paged credit ledger (movement history) for a tenant. SuperAdmin may query any tenant via <c>TenantId</c>;
/// a TenantAdmin always reads their own tenant (the requested id is ignored), matching the resolution used
/// by <c>GetSubscriptionByTenant</c>. Uses an explicit TenantId predicate with query filters bypassed so it
/// works uniformly for SuperAdmin (no ambient tenant) and tenant users.
/// </summary>
public sealed record GetCreditLedgerQuery : QueryParamsBase, IQuery<PaginatedList<CreditTransactionDto>>
{
    public int TenantId { get; init; }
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

        var paged = await dbContext
            .CreditTransactions.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId)
            .OrderBy(request.OrderBy ?? "Created desc")
            .ProjectToPagedAsync<CreditTransactionDto>(request);

        return paged;
    }
}
