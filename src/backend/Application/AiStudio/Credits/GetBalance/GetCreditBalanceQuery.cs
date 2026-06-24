using KuyumSmart.Application.AiStudio.Credits.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Credits;

namespace KuyumSmart.Application.AiStudio.Credits.GetBalance;

/// <summary>
/// Returns a tenant's usable credit balance and nearest expiry. SuperAdmin may query any tenant via
/// <c>TenantId</c>; a TenantAdmin always reads their own tenant (the requested id is ignored), matching
/// the resolution used by <c>GetSubscriptionByTenant</c>. Not cached — balance changes outside the
/// command pipeline (the render pipeline consumes credits directly), so a live read avoids stale values.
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
        int tenantId;
        if (currentUser.IsSuperAdmin)
            tenantId = request.TenantId;
        else if (currentUser.IsTenantAdmin)
            tenantId = currentUser.TenantId!.Value;
        else
            return Result.Failure<CreditBalanceDto>(CreditErrors.AccessDenied);

        return await wallet.GetBalanceAsync(tenantId, cancellationToken);
    }
}
