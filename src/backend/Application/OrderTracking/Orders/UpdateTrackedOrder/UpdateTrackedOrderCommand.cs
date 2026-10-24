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
        var others = await CustomerHistory.WhatsAppOrdersOf(context, savedKey, order.Id).ToListAsync(cancellationToken);

        // The same key spelt otherwise ("Ahmet ornek", "Ahmet Örnek") is the same customer, set right everywhere.
        // Another key, with other orders to the customer, is the shop's to say.
        var correction = key == savedKey || request.CustomerChange == CustomerChange.Correction;
        if (key != savedKey && others.Count > 0 && request.CustomerChange is null)
            return Result.Failure(OrderTrackingErrors.CustomerChangeUnstated);

        var now = timeProvider.GetUtcNow();
        var spelt = (order.CustomerName, order.Phone);
        var edited = order.EditManual(
            customer,
            TrackedOrderFormRules.TermsOf(request),
            request.PaymentMethod,
            request.ShippingFee,
            request.GiftNote,
            drafts.Value,
            [.. request.Lines.Select(l => l.Id)],
            now,
            request.PaymentStatus
        );
        if (edited.IsFailure)
            return edited;

        // Only a spelling this edit changed is carried over: an edit of the address alone leaves the customer's other
        // orders as they are, however each is spelt.
        if (correction && (order.CustomerName, order.Phone) != spelt)
        {
            foreach (var other in others)
                other.CorrectCustomer(order.CustomerName, order.Phone, now);
        }

        // Another key: the order joins that customer's purchases — all of this customer's with it, on a correction — and
        // whoever it leaves is counted without it. Both in the order the purchases came.
        if (key != savedKey)
        {
            var joined = await CustomerHistory.WhatsAppOrdersOf(context, key, order.Id).ToListAsync(cancellationToken);
            if (correction)
            {
                CustomerHistory.Recount([order, .. others, .. joined]);
            }
            else
            {
                CustomerHistory.Recount(others);
                CustomerHistory.Recount([order, .. joined]);
            }
        }

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
