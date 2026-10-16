using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Application.OrderTracking.Setup.SetImportFrom;

/// <summary>
/// How far back web orders are brought into the panel. Moved earlier, the orders since then come in on the next sync,
/// which runs at once; moved later, orders already here stay.
/// </summary>
public sealed record SetOrderImportFromCommand(DateOnly ImportFrom) : ICommand, ITenantScoped;

internal sealed class SetOrderImportFromCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IOrderTrackingSyncScheduler sync,
    TimeProvider timeProvider
) : ICommandHandler<SetOrderImportFromCommand>
{
    public async Task<Result> Handle(SetOrderImportFromCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        var settings = await OrderTrackingSettingsStore.GetOrCreateAsync(
            context,
            tenantId,
            timeProvider.GetUtcNow(),
            cancellationToken
        );
        settings.SetImportFrom(request.ImportFrom.AtShopMidnight());
        settings.RereadOrders();
        await context.SaveChangesAsync(cancellationToken);

        sync.RunNow(tenantId, refreshCatalog: false);
        return Result.Success();
    }
}
