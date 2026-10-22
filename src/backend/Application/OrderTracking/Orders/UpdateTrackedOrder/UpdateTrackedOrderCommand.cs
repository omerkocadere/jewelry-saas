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
    public OrderKind Kind { get; init; } = OrderKind.NewSale;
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

        var edited = order.EditManual(
            TrackedOrderFormRules.CustomerOf(request),
            TrackedOrderFormRules.TermsOf(request),
            request.PaymentMethod,
            request.ShippingFee,
            request.GiftNote,
            drafts.Value,
            [.. request.Lines.Select(l => l.Id)],
            timeProvider.GetUtcNow()
        );
        if (edited.IsFailure)
            return edited;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
