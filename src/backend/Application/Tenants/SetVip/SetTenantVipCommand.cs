using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.SetVip;

public sealed record SetTenantVipCommand(int TenantId, bool IsVip) : ICommand;

public sealed class SetTenantVipCommandHandler(
    IApplicationDbContext dbContext,
    ISubscriptionStatusService subscriptionStatusService
) : ICommandHandler<SetTenantVipCommand>
{
    public async Task<Result> Handle(SetTenantVipCommand request, CancellationToken cancellationToken)
    {
        var tenant = await dbContext.Tenants.SingleOrDefaultAsync(t => t.Id == request.TenantId, cancellationToken);

        if (tenant is null)
            return Result.Failure(TenantErrors.NotFound);

        if (tenant.IsVip == request.IsVip)
            return Result.Success();

        tenant.IsVip = request.IsVip;
        await dbContext.SaveChangesAsync(cancellationToken);

        // Invalidate the cached subscription status so the VIP flag takes effect immediately.
        await subscriptionStatusService.InvalidateCacheAsync(request.TenantId, cancellationToken);

        return Result.Success();
    }
}
