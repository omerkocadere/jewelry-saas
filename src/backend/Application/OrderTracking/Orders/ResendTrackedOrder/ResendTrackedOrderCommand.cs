using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.ResendTrackedOrder;

/// <summary>
/// "İadeden yeniden sevk et": a returned order sent again, as a new WhatsApp order of the same customer and pieces —
/// a parcel of its own for the DHL matching. Once per returned order; a double tap or a second tab is refused.
/// </summary>
public sealed record ResendTrackedOrderCommand(int SourceId) : ICommand<int>, ITenantScoped;

internal sealed class ResendTrackedOrderCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IOrderArrivalBus arrivals,
    TimeProvider timeProvider
) : ICommandHandler<ResendTrackedOrderCommand, int>
{
    public async Task<Result<int>> Handle(ResendTrackedOrderCommand request, CancellationToken cancellationToken)
    {
        var source = await context
            .TrackedOrders.Include(o => o.Lines)
            // One order, its pieces and their choices: a handful of rows, read in one round trip as one consistent state.
            .AsSingleQuery()
            .FirstOrDefaultAsync(o => o.Id == request.SourceId, cancellationToken);
        if (source is null)
            return Result.Failure<int>(OrderTrackingErrors.OrderNotFound);
        // Refused before the number is reserved: a refusal leaves no gap in the tenant's numbers.
        if (source.CanResend() is { IsFailure: true } refused)
            return Result.Failure<int>(refused.Error);
        if (await ResentAsync(source.Id, cancellationToken))
            return Result.Failure<int>(OrderTrackingErrors.AlreadyResent);
        // The customer becomes a WhatsApp record below, and no record stands without a number.
        if (TrackedOrderFormRules.PhoneOf(source.Phone) is null)
            return Result.Failure<int>(OrderTrackingErrors.PhoneMissing);

        // The customer's record — a returned web order's customer becomes a WhatsApp customer here, as the tenant
        // starts talking to them on WhatsApp. Sent again is an order of the customer's: the returned one stays theirs,
        // and this is the next — so "iade 1, teslim 1" reads two orders, found by the key the web order already holds.
        var record = await WhatsAppCustomers.FindOrMakeAsync(
            context,
            source.CustomerName,
            source.Phone,
            cancellationToken
        );
        var earlier = await CustomerHistory.PurchasesAsync(
            context,
            record.Id == 0 ? null : record.Id,
            record.Key,
            cancellationToken
        );
        var number = await TrackedOrderNumbering.ReserveAsync(context, source.TenantId, 1, cancellationToken);
        var copy = TrackedOrder.ResendOf(source, number, earlier + 1, timeProvider.GetUtcNow());
        if (copy.IsFailure)
            return Result.Failure<int>(copy.Error);

        copy.Value.BelongTo(record);
        record.TakeAddressOf(copy.Value);
        context.TrackedOrders.Add(copy.Value);
        try
        {
            await WhatsAppCustomers.SaveAsync(context, cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another tab got past the check at the same time: the filtered unique index kept the second row out. Asked
            // of the database, not the exception — anything else is a real failure.
            if (await ResentAsync(source.Id, CancellationToken.None))
                return Result.Failure<int>(OrderTrackingErrors.AlreadyResent);
            throw;
        }

        // A new order on the panel, as one typed in the form: the colleagues' lists ask again.
        arrivals.Publish(source.TenantId, new OrderArrival(copy.Value.Id, currentUser.UserId));
        return copy.Value.Id;
    }

    private Task<bool> ResentAsync(int sourceId, CancellationToken cancellationToken) =>
        context.TrackedOrders.AnyAsync(
            // A resend made by mistake and cancelled frees its source to be sent again.
            o =>
                o.SourceOrderId == sourceId
                && o.Kind == OrderKind.ResendAfterReturn
                && o.Status != TrackedOrderStatus.Cancelled,
            cancellationToken
        );
}
