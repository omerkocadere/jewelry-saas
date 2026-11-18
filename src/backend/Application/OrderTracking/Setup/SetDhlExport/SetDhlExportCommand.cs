using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Application.OrderTracking.Setup.SetDhlExport;

/// <summary>
/// The owner turns reading DHL's shipment export on or off. Off, an upload is refused; parcels already tied to their
/// orders stay as they are.
/// </summary>
public sealed record SetDhlExportCommand(bool On) : ICommand, ITenantScoped;

internal sealed class SetDhlExportCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<SetDhlExportCommand>
{
    public async Task<Result> Handle(SetDhlExportCommand request, CancellationToken cancellationToken)
    {
        var settings = await OrderTrackingSettingsStore.GetOrCreateAsync(
            context,
            timeProvider.GetUtcNow(),
            cancellationToken
        );
        settings.SetDhlExport(request.On);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
