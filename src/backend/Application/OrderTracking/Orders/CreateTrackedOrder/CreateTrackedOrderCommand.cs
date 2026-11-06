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
    public decimal? RemainingCollection { get; init; }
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
        TrackedOrder? repairOf = null;
        if (request.RepairOf is { } sourceId)
        {
            repairOf = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == sourceId, cancellationToken);
            if (repairOf is null)
                return Result.Failure<int>(OrderTrackingErrors.OrderNotFound);
            // Refused before the number is reserved: a refusal leaves no gap in the tenant's numbers.
            if (repairOf.CanRepair() is { IsFailure: true } refused)
                return Result.Failure<int>(refused.Error);
        }

        var drafts = await TrackedOrderLineDrafts.BuildAsync(context, request.Lines, [], localizer, cancellationToken);
        if (drafts.IsFailure)
            return Result.Failure<int>(drafts.Error);
        var noted = await PaymentNotes.ResolveAsync(context, localizer, request.PaymentNote, null, cancellationToken);
        if (noted.IsFailure)
            return Result.Failure<int>(noted.Error);

        var tenantId = currentUser.TenantId!.Value;
        var customer = TrackedOrderFormRules.CustomerOf(request);
        var now = timeProvider.GetUtcNow();

        // The customer's record — found by the phone and folded name, or made with this order.
        var record = await WhatsAppCustomers.FindOrMakeAsync(context, customer.Name, customer.Phone, cancellationToken);
        // The customer's purchases before this one, web orders too — the sheet's "müşteri sipariş sayısı".
        var earlier = await CustomerHistory.PurchasesAsync(
            context,
            record.Id == 0 ? null : record.Id,
            record.Key,
            cancellationToken
        );
        // A repair is no new purchase: the customer's count is what it was.
        var customerOrderCount = repairOf is null ? earlier + 1 : earlier;

        var number = await TrackedOrderNumbering.ReserveAsync(context, tenantId, 1, cancellationToken);
        var order = TrackedOrder.Enter(
            number,
            request.OrderedAt ?? now,
            customer,
            TrackedOrderFormRules.TermsOf(request, noted.Value),
            request.PaymentMethod,
            request.ShippingFee,
            request.GiftNote,
            drafts.Value,
            customerOrderCount,
            now,
            request.PaymentStatus,
            repairOf,
            request.RemainingCollection
        );
        if (order.IsFailure)
            return Result.Failure<int>(order.Error);

        order.Value.BelongTo(record);
        record.TakeAddressOf(order.Value);
        context.TrackedOrders.Add(order.Value);
        await WhatsAppCustomers.SaveAsync(context, cancellationToken);

        arrivals.Publish(tenantId, new OrderArrival(order.Value.Id, currentUser.UserId));
        return order.Value.Id;
    }
}
