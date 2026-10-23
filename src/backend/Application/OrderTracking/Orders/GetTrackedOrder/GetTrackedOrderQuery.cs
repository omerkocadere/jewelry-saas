using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;

/// <summary>One order in full — its address, notes, parcel, calls and timeline, with who did each step.</summary>
public sealed record GetTrackedOrderQuery(int Id) : IQuery<TrackedOrderDetailDto>, ITenantScoped;

internal sealed class GetTrackedOrderQueryHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : IQueryHandler<GetTrackedOrderQuery, TrackedOrderDetailDto>
{
    public async Task<Result<TrackedOrderDetailDto>> Handle(
        GetTrackedOrderQuery request,
        CancellationToken cancellationToken
    )
    {
        var order = await context
            .TrackedOrders.AsNoTracking()
            .Include(o => o.Lines)
            .Include(o => o.Calls)
            .Include(o => o.Events)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure<TrackedOrderDetailDto>(OrderTrackingErrors.OrderNotFound);

        var read = await TrackedOrderReadModel.ForAsync(context, [order], timeProvider, cancellationToken);
        var names = await context.Users.ResolveAsync(
            order.Calls.Select(c => c.CreatedBy).Concat(order.Events.Select(e => e.CreatedBy)),
            cancellationToken
        );

        return new TrackedOrderDetailDto(
            read.ListItem(order),
            order.IsManual,
            order.AddressLine,
            order.GiftNote,
            order.CustomerNote,
            order.ShippingFee,
            order.Carrier,
            order.ShippedAt,
            order.DeliveredAt,
            order.ReturnedAt,
            order.CancelledAt,
            [
                .. order
                    .Calls.OrderByDescending(c => c.CalledAt)
                    .ThenByDescending(c => c.Id)
                    .Select(c => new TrackedOrderCallDto(
                        c.Id,
                        c.CalledAt,
                        c.Note,
                        c.CallBackOn,
                        names.GetOrNull(c.CreatedBy)
                    )),
            ],
            [
                .. order
                    .Events.OrderByDescending(e => e.At)
                    .ThenByDescending(e => e.Id)
                    .Select(e => new TrackedOrderEventDto(e.Kind, e.At, e.Detail, names.GetOrNull(e.CreatedBy))),
            ],
            await CustomerHistory.ReturnsAsync(context, order.CustomerKey, order.Id, cancellationToken),
            await CustomerHistory.OtherOrdersAsync(context, order.CustomerKey, order.Id, cancellationToken),
            await context
                .TrackedOrders.Where(o => o.Id == order.SourceOrderId)
                .Select(o => new OrderLinkDto(o.Id, o.Number, o.Kind, o.Status))
                .FirstOrDefaultAsync(cancellationToken),
            await context
                .TrackedOrders.Where(o => o.SourceOrderId == order.Id)
                .OrderBy(o => o.Id)
                .Select(o => new OrderLinkDto(o.Id, o.Number, o.Kind, o.Status))
                .ToListAsync(cancellationToken)
        );
    }
}
