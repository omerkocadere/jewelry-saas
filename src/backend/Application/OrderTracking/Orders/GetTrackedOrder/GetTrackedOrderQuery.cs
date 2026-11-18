using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Dhl;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;

/// <summary>One order in full — its address, notes, parcel, calls and timeline, with who did each step.</summary>
public sealed record GetTrackedOrderQuery(int Id) : IQuery<TrackedOrderDetailDto>, ITenantScoped;

internal sealed class GetTrackedOrderQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : IQueryHandler<GetTrackedOrderQuery, TrackedOrderDetailDto>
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

        var read = await TrackedOrderReadModel.ForAsync(
            context,
            [order],
            timeProvider,
            await OrderDuplicates.WindowAsync(context, cancellationToken),
            latestSteps: true,
            cancellationToken
        );
        // A web order's customer has no record; the WhatsApp customer of the same phone and name is the same person.
        var customerId = read.CustomerIdOf(order);
        var tenantNote = customerId is { } id
            ? await context
                .WhatsAppCustomers.Where(c => c.Id == id)
                .Select(c => c.Note)
                .FirstOrDefaultAsync(cancellationToken)
            : null;
        var names = await context.Users.ResolveAsync(
            order.Calls.Select(c => c.CreatedBy).Concat(order.Events.Select(e => e.CreatedBy)),
            cancellationToken
        );
        var copies = await context
            .TrackedOrders.Where(o => o.SourceOrderId == order.Id)
            .OrderBy(o => o.Id)
            .Select(o => new OrderLinkDto(o.Id, o.Number, o.Kind, o.Status))
            .ToListAsync(cancellationToken);
        // A resend made by mistake and cancelled leaves the order free to be sent again — the resend command's own rule.
        var resent = copies.Any(c => c.Kind == OrderKind.ResendAfterReturn && c.Status != TrackedOrderStatus.Cancelled);

        return new TrackedOrderDetailDto(
            read.ListItem(order),
            order.IsManual,
            order.AddressLine,
            order.CustomerNote,
            order.ShippingFee,
            order.RemainingCollection,
            order.Carrier,
            order.DeliveredAt,
            order.ReturnedAt,
            order.CancelledAt,
            order.DuplicateDismissedAt,
            [
                .. order
                    .Calls.OrderByDescending(c => c.CalledAt)
                    .ThenByDescending(c => c.Id)
                    .Select(c => new TrackedOrderCallDto(
                        c.Id,
                        c.CalledAt,
                        c.Note,
                        currentUser.MayDelete(c),
                        names.GetOrNull(c.CreatedBy)
                    )),
            ],
            [
                .. order
                    .Events.OrderByDescending(e => e.At)
                    .ThenByDescending(e => e.Id)
                    .Select(e => new TrackedOrderEventDto(e.Kind, e.At, e.Detail, names.GetOrNull(e.CreatedBy))),
            ],
            await CustomerHistory.ReturnsAsync(context, customerId, order.CustomerKey, order.Id, cancellationToken),
            await CustomerHistory.PurchasesAsync(context, customerId, order.CustomerKey, cancellationToken),
            await CustomerHistory.OtherOrdersAsync(context, order.CustomerId, order.Id, cancellationToken),
            tenantNote,
            order.SourceOrderId is not { } sourceId
                ? null
                : await context
                    .TrackedOrders.Where(o => o.Id == sourceId)
                    .Select(o => new OrderLinkDto(o.Id, o.Number, o.Kind, o.Status))
                    .FirstOrDefaultAsync(cancellationToken),
            copies,
            order.CanResend().IsSuccess && !resent,
            order.CanRepair().IsSuccess,
            order.CanDelete().IsSuccess && copies.Count == 0,
            order.CanReopen().IsSuccess,
            order.DhlParcelId is { } parcelId
                ? await DhlDoorGaps.OfParcelAsync(context, parcelId, cancellationToken)
                : null
        );
    }
}
