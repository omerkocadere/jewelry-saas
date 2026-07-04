using KuyumSmart.Application.AiStudio.Credits.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Credits;

namespace KuyumSmart.Application.AiStudio.Credits.GetBalance;

/// <summary>
/// Returns a tenant's usable credit balance and nearest expiry. SuperAdmin may query any tenant via
/// <c>TenantId</c>; every tenant-scoped role (TenantAdmin and StockOfficer — both can render, so both see
/// the wallet on the create page) always reads its own tenant — the requested id is ignored, matching the
/// resolution used by <c>GetSubscriptionByTenant</c>. Not cached — balance changes outside the command
/// pipeline (the render pipeline consumes credits directly), so a live read avoids stale values.
/// </summary>
public sealed record GetCreditBalanceQuery(int TenantId) : IQuery<CreditBalanceDto>;

internal sealed class GetCreditBalanceQueryHandler(IAiStudioCreditService wallet, ICurrentUser currentUser)
    : IQueryHandler<GetCreditBalanceQuery, CreditBalanceDto>
{
    public async Task<Result<CreditBalanceDto>> Handle(
        GetCreditBalanceQuery request,
        CancellationToken cancellationToken
    )
    {
        // The endpoint policy gates the roles; here only the tenant is resolved. Non-SuperAdmins are pinned
        // to their own tenant regardless of the requested id — a foreign wallet can never be read.
        int tenantId;
        if (currentUser.IsSuperAdmin)
            tenantId = request.TenantId;
        else if (currentUser.TenantId is { } ownTenantId)
            tenantId = ownTenantId;
        else
            return Result.Failure<CreditBalanceDto>(CreditErrors.AccessDenied);

        return await wallet.GetBalanceAsync(tenantId, cancellationToken);
    }
}
