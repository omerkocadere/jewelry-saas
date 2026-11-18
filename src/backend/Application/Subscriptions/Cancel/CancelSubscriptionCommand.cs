using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Cancel;

/// <summary>
/// Mark a subscription for cancellation, skipping the Overdue/Suspended warning cycle.
/// Sets <c>CancelAtPeriodEnd=true</c> on the subscription.
/// <para>
/// <b>Access-level effect:</b> Once the current paid period expires, the tenant's status transitions
/// directly to <c>Inactive / PaymentOnly</c>, bypassing the grace and suspension windows.
/// This prevents nagging warnings for tenants who have already decided to leave.
/// If called when the period is already overdue or suspended, the next status read also returns Inactive.
/// </para>
/// <para>
/// Other effects:
/// <list type="bullet">
///   <item>Tenant remains Active (full access) until <c>PeriodEnd</c>.</item>
///   <item><see cref="RecordPaymentCommand" />: a new-period payment auto-resets this flag (pay-to-reactivate).</item>
///   <item>Supplementary payments (top-ups for an existing period) are unaffected.</item>
///   <item>When automatic billing is integrated: signals the provider to stop creating new periods.</item>
/// </list>
/// </para>
/// To undo: use <see cref="UndoCancellationCommand" />.
/// </summary>
public sealed record CancelSubscriptionCommand(int TenantId, string? Reason = null) : ICommand;

public sealed class CancelSubscriptionCommandHandler(
    IApplicationDbContext dbContext,
    SubscriptionStatusChangeNotifier statusChangeNotifier
) : ICommandHandler<CancelSubscriptionCommand>
{
    public async Task<Result> Handle(CancelSubscriptionCommand request, CancellationToken cancellationToken)
    {
        // The platform's request: the tenant it names, read across tenants.
        var subscription = await dbContext
            .Subscriptions.AcrossTenants()
            .ForTenant(request.TenantId, PeriodIncludeStrategy.None)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
        {
            return Result.Failure(SubscriptionErrors.NotFound);
        }

        // Check if already cancelled
        if (subscription.CancelAtPeriodEnd)
        {
            return Result.Failure(SubscriptionErrors.AlreadyCancelled);
        }

        subscription.Cancel(request.Reason);

        await dbContext.SaveChangesAsync(cancellationToken);

        await statusChangeNotifier.NotifyChangedAsync(request.TenantId);

        KuyumSmartTelemetry.Metrics.SubscriptionsCancelled.Add(
            1,
            new KeyValuePair<string, object?>(KuyumSmartTelemetry.Tags.TenantId, request.TenantId)
        );

        return Result.Success();
    }
}
