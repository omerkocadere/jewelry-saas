using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SaveCancelReason;

/// <summary>
/// Adds a cancel reason to the tenant's list, or renames and switches one: the orders that hold it follow, they hold it by
/// id. The last one in use is never turned off — a cancel is picked from the list.
/// </summary>
public sealed record SaveCancelReasonCommand(int? Id, string Name, bool IsActive) : ICommand<int>, ITenantScoped;

internal sealed class SaveCancelReasonCommandHandler(IApplicationDbContext context)
    : ICommandHandler<SaveCancelReasonCommand, int>
{
    public async Task<Result<int>> Handle(SaveCancelReasonCommand request, CancellationToken cancellationToken)
    {
        if (TrackedOrder.IsSystemReasonName(request.Name))
            return Result.Failure<int>(OrderTrackingErrors.SystemReasonName);

        await OrderChoiceStore.EnsureCancelReasonsAsync(context, cancellationToken);

        if (
            !request.IsActive
            && request.Id is { } id
            && await OnlyActiveAsync(id, cancellationToken)
        )
            return Result.Failure<int>(OrderTrackingErrors.LastCancelReason);

        return await OrderChoiceStore.SaveAsync(
            context,
            context.OrderCancelReasons,
            request.Id,
            request.Name,
            request.IsActive,
            OrderCancelReason.Create,
            cancellationToken
        );
    }

    /// <summary>The entry is in use and no other is: turning it off would leave the tenant nothing to cancel with.</summary>
    private async Task<bool> OnlyActiveAsync(int id, CancellationToken cancellationToken) =>
        await context.OrderCancelReasons.AnyAsync(r => r.Id == id && r.IsActive, cancellationToken)
        && !await context.OrderCancelReasons.AnyAsync(r => r.Id != id && r.IsActive, cancellationToken);
}
