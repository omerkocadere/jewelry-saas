using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;

/// <summary>An order taken in a WhatsApp chat — or a web order sent again after it came back — typed into the panel.</summary>
public sealed record CreateTrackedOrderCommand : ICommand<int>, ITenantScoped, ITrackedOrderForm
{
    /// <summary>WhatsApp, or Web for a web order being sent again (its first sending is the sync's).</summary>
    public OrderChannel Channel { get; init; } = OrderChannel.WhatsApp;

    public OrderKind Kind { get; init; } = OrderKind.NewSale;

    /// <summary>When the customer ordered — now, unless typed later from the chat.</summary>
    public DateTimeOffset? OrderedAt { get; init; }

    public string CustomerName { get; init; } = string.Empty;
    public string Phone { get; init; } = string.Empty;
    public string City { get; init; } = string.Empty;
    public string District { get; init; } = string.Empty;
    public string AddressLine { get; init; } = string.Empty;
    public OrderPaymentMethod? PaymentMethod { get; init; }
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
        var drafts = await TrackedOrderLineDrafts.BuildAsync(context, request.Lines, [], localizer, cancellationToken);
        if (drafts.IsFailure)
            return Result.Failure<int>(drafts.Error);

        var tenantId = currentUser.TenantId!.Value;
        var customer = TrackedOrderFormRules.CustomerOf(request);
        var now = timeProvider.GetUtcNow();

        // The customer's own count across both channels, this order included — the sheet's "müşteri sipariş sayısı".
        var earlier = await context.TrackedOrders.CountAsync(
            o => o.Phone == customer.Phone && o.Status != TrackedOrderStatus.Cancelled,
            cancellationToken
        );

        var number = await TrackedOrderNumbering.ReserveAsync(context, tenantId, 1, cancellationToken);
        var order = TrackedOrder.Enter(
            number,
            request.Channel,
            request.OrderedAt ?? now,
            customer,
            TrackedOrderFormRules.TermsOf(request),
            request.PaymentMethod,
            request.ShippingFee,
            request.GiftNote,
            drafts.Value,
            earlier + 1,
            now
        );
        context.TrackedOrders.Add(order);
        await context.SaveChangesAsync(cancellationToken);

        arrivals.Publish(tenantId, new OrderArrival(order.Id, order.Number, order.Channel, order.CustomerName));
        return order.Id;
    }
}
