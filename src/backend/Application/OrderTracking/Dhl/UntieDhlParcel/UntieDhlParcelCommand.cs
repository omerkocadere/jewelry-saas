using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl.UntieDhlParcel;

/// <summary>
/// "Eşleşmeyi kaldır": a wrong tie undone. The parcel leaves every order holding it — each goes back to where it stood
/// before the parcel (<see cref="Domain.OrderTracking.TrackedOrder.DropDhlParcel"/>) — and returns to the waiting list,
/// where no rule of the import ties it again: only a person.
/// </summary>
/// <remarks>
/// A parcel that holds no order is waiting already: nothing is undone, and it stays as it was — the next upload may
/// still tie it by itself.
/// </remarks>
public sealed record UntieDhlParcelCommand(int ParcelId) : ICommand, ITenantScoped;

internal sealed class UntieDhlParcelCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<UntieDhlParcelCommand>
{
    public async Task<Result> Handle(UntieDhlParcelCommand request, CancellationToken cancellationToken)
    {
        if (!await DhlSwitch.IsOnAsync(context, cancellationToken))
            return Result.Failure(OrderTrackingErrors.DhlOff);

        var parcel = await context.DhlParcels.FirstOrDefaultAsync(p => p.Id == request.ParcelId, cancellationToken);
        if (parcel is null)
            return Result.Failure(OrderTrackingErrors.DhlParcelNotFound);

        var holders = await context.TrackedOrders.Where(o => o.DhlParcelId == parcel.Id).ToListAsync(cancellationToken);
        if (holders.Count == 0)
            return Result.Success();

        var now = timeProvider.GetUtcNow();
        foreach (var order in holders)
        {
            // Each holds this parcel, so none is refused.
            if (order.DropDhlParcel(now) is { IsFailure: true } dropped)
                return dropped;
        }

        parcel.Untied();
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
