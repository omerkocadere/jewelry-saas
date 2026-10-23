using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;

/// <summary>
/// "Güncelleme ekle" on an order typed in the panel: the customer changed their mind — the address, the payment, a
/// letter. A web order's customer and pieces are the web shop's; what the shop decides about one is
/// <c>UpdateTrackedOrderTermsCommand</c>'s.
/// </summary>
public sealed record UpdateTrackedOrderCommand : ICommand, ITenantScoped, ITrackedOrderForm
{
    public int Id { get; init; }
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

    /// <summary>
    /// Another name or phone on an order whose customer has other WhatsApp orders: the customer set right on all of
    /// them, or this order another customer's. Needed only then.
    /// </summary>
    public CustomerChange? CustomerChange { get; init; }
}

internal sealed class UpdateTrackedOrderCommandHandler(
    IApplicationDbContext context,
    ILocalizer localizer,
    TimeProvider timeProvider
) : ICommandHandler<UpdateTrackedOrderCommand>
{
    public async Task<Result> Handle(UpdateTrackedOrderCommand request, CancellationToken cancellationToken)
    {
        var order = await context
            .TrackedOrders.Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);
        if (!order.IsManual)
            return Result.Failure(OrderTrackingErrors.ChannelOwned);

        var drafts = await TrackedOrderLineDrafts.BuildAsync(
            context,
            request.Lines,
            [.. order.Lines],
            localizer,
            cancellationToken
        );
        if (drafts.IsFailure)
            return Result.Failure(drafts.Error);

        var customer = TrackedOrderFormRules.CustomerOf(request);
        var key = TrackedOrder.KeyOf(customer.Name, customer.Phone);
        var savedKey = order.CustomerKey;
        var others = await OthersOfAsync(order, cancellationToken);

        // The same key spelt otherwise ("Ahmet ornek", "Ahmet Örnek") is the same customer, set right everywhere.
        // Another key, with other orders to the customer, is the shop's to say.
        var correction = key == savedKey || request.CustomerChange == CustomerChange.Correction;
        if (key != savedKey && others.Count > 0 && request.CustomerChange is null)
            return Result.Failure(OrderTrackingErrors.CustomerChangeUnstated);

        // This order alone to another customer: counted among that customer's orders.
        int? count =
            correction || order.Kind != OrderKind.NewSale
                ? null
                : await CustomerHistory.NewSalesBeforeAsync(context, key, order.Id, cancellationToken) + 1;

        var edited = order.EditManual(
            customer,
            TrackedOrderFormRules.TermsOf(request, order.Kind),
            request.PaymentMethod,
            request.ShippingFee,
            request.GiftNote,
            drafts.Value,
            [.. request.Lines.Select(l => l.Id)],
            timeProvider.GetUtcNow(),
            request.PaymentStatus,
            count
        );
        if (edited.IsFailure)
            return edited;

        if (correction && others.Count > 0)
        {
            var now = timeProvider.GetUtcNow();
            foreach (var other in others)
                other.CorrectCustomer(order.CustomerName, order.Phone, now);

            // Set right to a customer the shop already has: one customer now, counted again in order.
            if (key != savedKey)
            {
                var joined = await context
                    .TrackedOrders.Where(o =>
                        o.CustomerKey == key && o.Channel == OrderChannel.WhatsApp && o.Id != order.Id
                    )
                    .ToListAsync(cancellationToken);
                if (joined.Count > 0)
                    CustomerHistory.Recount([order, .. others, .. joined]);
            }
        }

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>The customer's other WhatsApp orders — what a correction moves with them. A web order is the web shop's.</summary>
    private async Task<List<TrackedOrder>> OthersOfAsync(TrackedOrder order, CancellationToken cancellationToken) =>
        order.CustomerKey.Length == 0
            ? []
            : await context
                .TrackedOrders.Where(o =>
                    o.CustomerKey == order.CustomerKey && o.Id != order.Id && o.Channel == OrderChannel.WhatsApp
                )
                .ToListAsync(cancellationToken);
}
