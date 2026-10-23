using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;

/// <summary>An order taken in a WhatsApp chat, typed into the panel. A web order comes only by the sync.</summary>
public sealed record CreateTrackedOrderCommand : ICommand<int>, ITenantScoped, ITrackedOrderForm
{
    /// <summary>"Tamir / bakım gönder": the delivered order this repair follows. Null for a new sale.</summary>
    public int? RepairOf { get; init; }

    /// <summary>When the customer ordered — now, unless typed later from the chat.</summary>
    public DateTimeOffset? OrderedAt { get; init; }

    public string CustomerName { get; init; } = string.Empty;
    public string Phone { get; init; } = string.Empty;
    public string City { get; init; } = string.Empty;
    public string District { get; init; } = string.Empty;
    public string AddressLine { get; init; } = string.Empty;
    public OrderPaymentMethod? PaymentMethod { get; init; }
    public OrderPaymentStatus? PaymentStatus { get; init; }
    public string? PaymentNote { get; init; }
    public decimal ShippingFee { get; init; }
    public string? GiftNote { get; init; }
    public string? Note { get; init; }
    public DateOnly? SpecialShipDate { get; init; }
    public bool IsUrgent { get; init; }
    public IReadOnlyList<TrackedOrderLineRequest> Lines { get; init; } = [];
}

internal sealed class CreateTrackedOrderCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IOrderArrivalBus arrivals,
    ILocalizer localizer,
    TimeProvider timeProvider
) : ICommandHandler<CreateTrackedOrderCommand, int>
{
    public async Task<Result<int>> Handle(CreateTrackedOrderCommand request, CancellationToken cancellationToken)
    {
        if (request.RepairOf is { } sourceId)
        {
            var sourceStatus = await context
                .TrackedOrders.Where(o => o.Id == sourceId)
                .Select(o => (TrackedOrderStatus?)o.Status)
                .FirstOrDefaultAsync(cancellationToken);
            if (sourceStatus is null)
                return Result.Failure<int>(OrderTrackingErrors.OrderNotFound);
            if (sourceStatus != TrackedOrderStatus.Delivered)
                return Result.Failure<int>(OrderTrackingErrors.NotDelivered);
        }
        var kind = request.RepairOf is null ? OrderKind.NewSale : OrderKind.Repair;

        var drafts = await TrackedOrderLineDrafts.BuildAsync(context, request.Lines, [], localizer, cancellationToken);
        if (drafts.IsFailure)
            return Result.Failure<int>(drafts.Error);

        var tenantId = currentUser.TenantId!.Value;
        var customer = TrackedOrderFormRules.CustomerOf(request);
        var now = timeProvider.GetUtcNow();

        // The customer's own WhatsApp purchases, this one included — the sheet's "müşteri sipariş sayısı".
        var earlier = await CustomerHistory.NewSalesBeforeAsync(
            context,
            TrackedOrder.KeyOf(customer.Name, customer.Phone),
            null,
            cancellationToken
        );
        // A repair is no new purchase: the customer's count is what it was.
        var customerOrderCount = kind == OrderKind.NewSale ? earlier + 1 : earlier;

        var number = await TrackedOrderNumbering.ReserveAsync(context, tenantId, 1, cancellationToken);
        var order = TrackedOrder.Enter(
            number,
            request.OrderedAt ?? now,
            customer,
            TrackedOrderFormRules.TermsOf(request, kind),
            request.PaymentMethod,
            request.ShippingFee,
            request.GiftNote,
            drafts.Value,
            customerOrderCount,
            now,
            request.PaymentStatus,
            request.RepairOf
        );
        context.TrackedOrders.Add(order);
        await context.SaveChangesAsync(cancellationToken);

        arrivals.Publish(tenantId, new OrderArrival(order.Id, currentUser.UserId));
        return order.Id;
    }
}
