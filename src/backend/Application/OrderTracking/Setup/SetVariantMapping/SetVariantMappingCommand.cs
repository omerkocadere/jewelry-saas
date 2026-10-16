using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SetVariantMapping;

/// <summary>
/// Files a web-shop variant type under another column. The web orders already here are read again and refiled — the
/// sync rereads everything since the import date at once.
/// </summary>
public sealed record SetVariantMappingCommand(int Id, LineField Field) : ICommand, ITenantScoped;

internal sealed class SetVariantMappingCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IOrderTrackingSyncScheduler sync,
    TimeProvider timeProvider
) : ICommandHandler<SetVariantMappingCommand>
{
    public async Task<Result> Handle(SetVariantMappingCommand request, CancellationToken cancellationToken)
    {
        var mapping = await context.VariantFieldMappings.FirstOrDefaultAsync(
            m => m.Id == request.Id,
            cancellationToken
        );
        if (mapping is null)
            return Result.Failure(OrderTrackingErrors.MappingNotFound);
        if (mapping.Field == request.Field)
            return Result.Success();

        var tenantId = currentUser.TenantId!.Value;
        mapping.MapTo(request.Field);
        var settings = await OrderTrackingSettingsStore.GetOrCreateAsync(
            context,
            tenantId,
            timeProvider.GetUtcNow(),
            cancellationToken
        );
        settings.RereadOrders();
        await context.SaveChangesAsync(cancellationToken);

        sync.RunNow(tenantId, refreshCatalog: false);
        return Result.Success();
    }
}
