using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;

/// <summary>
/// "Güncelle" on an order of either channel: the customer changed their mind — the address, the payment, a letter. On a
/// WhatsApp order the panel owns all of it, and the customer's record follows. On a web order it sets right what the web
/// shop sent — the customer, address, pieces and total — and a save that changes any of it marks the order "Güncellendi",
/// so the next sync leaves it (<see cref="TrackedOrder.Edit"/>). What the tenant decides about an order, without
/// opening the form, is <c>UpdateTrackedOrderTermsCommand</c>'s.
/// </summary>
public sealed record UpdateTrackedOrderCommand : ICommand, ITenantScoped, ITrackedOrderForm
{
    public int Id { get; init; }

    /// <summary>The day the customer wrote, set right — the clock of the day kept by the form. None leaves it.</summary>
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

    /// <summary>
    /// A web order's total as the tenant sets it right — the web shop's figure, never its pieces summed. None keeps it.
    /// A WhatsApp order's total is its pieces and shipping, so the form sends none.
    /// </summary>
    public decimal? Total { get; init; }

    /// <summary>
    /// The form's "Güncellendi" switch. A WhatsApp order takes it as it is; a web order changed by the save is marked
    /// whatever it says, and any other save reads it (<see cref="TrackedOrder.Edit"/>).
    /// </summary>
    public bool MarkUpdated { get; init; }

    /// <summary>
    /// Another name or phone on an order whose customer has other WhatsApp orders: the customer set right on all of
    /// them, or this order another customer's. Needed only then — and never on a web order, whose customer is no record.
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
            // One order, its pieces and their choices: a handful of rows, read in one round trip as one consistent state.
            .AsSingleQuery()
            .FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        var drafts = await TrackedOrderLineDrafts.BuildAsync(
            context,
            request.Lines,
            [.. order.Lines],
            localizer,
            cancellationToken
        );
        if (drafts.IsFailure)
            return Result.Failure(drafts.Error);
        var noted = await PaymentNotes.ResolveAsync(
            context,
            localizer,
            request.PaymentNote,
            order.PaymentNoteId,
            cancellationToken
        );
        if (noted.IsFailure)
            return Result.Failure(noted.Error);

        var customer = TrackedOrderFormRules.CustomerOf(request, order.Recipient());
        var key = TrackedOrder.KeyOf(customer.Name, customer.Phone);
        var savedKey = order.CustomerKey;
        // A web order's customer is the web shop's: set right on this order alone, never a record of the tenant's own.
        var record = order is { IsManual: true, CustomerId: { } customerId }
            ? await context.WhatsAppCustomers.FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken)
            : null;
        List<TrackedOrder> others = record is null
            ? []
            : await WhatsAppCustomers
                .OrdersOf(context, record.Id)
                .Where(o => o.Id != order.Id)
                .ToListAsync(cancellationToken);

        // Another key, with other orders to the customer, is the tenant's to say.
        if (key != savedKey && others.Count > 0 && request.CustomerChange is null)
            return Result.Failure(OrderTrackingErrors.CustomerChangeUnstated);

        var now = timeProvider.GetUtcNow();
        var spelt = (order.CustomerName, order.Phone);
        var placed = order.OrderedAt;
        var edited = order.Edit(
            customer,
            TrackedOrderFormRules.TermsOf(request, noted.Value),
            request.PaymentMethod,
            request.ShippingFee,
            request.GiftNote,
            drafts.Value,
            [.. request.Lines.Select(l => l.Id)],
            now,
            request.PaymentStatus,
            request.OrderedAt,
            request.Total,
            request.MarkUpdated,
            request.RemainingCollection
        );
        if (edited.IsFailure)
            return edited;

        if (order.IsManual)
        {
            // "N. sipariş" is counted by the day the orders were placed: a day set right counts the customer's again.
            if (order.OrderedAt != placed && record is not null)
                await CustomerHistory.RecountAsync(context, [order, .. others], record.Key, cancellationToken);

            var linked = await LinkCustomerAsync(
                order,
                record,
                others,
                savedKey,
                spelt,
                request.CustomerChange,
                now,
                cancellationToken
            );
            if (linked.IsFailure)
                return linked;
        }
        else if (order.CustomerKey != savedKey || order.OrderedAt != placed)
        {
            // A web order set right on another customer or day: the typed orders of both customers are counted again.
            await CustomerHistory.RecountKeysAsync(context, [savedKey, order.CustomerKey], cancellationToken);
        }
        await WhatsAppCustomers.SaveAsync(context, cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// The edited order's customer record, after the edit: set right with all their orders, joined to the customer the
    /// tenant already has under the new key, or left for another customer — the order's address offered to whichever.
    /// Refused only by a merge whose two notes do not fit together.
    /// </summary>
    private async Task<Result> LinkCustomerAsync(
        TrackedOrder order,
        WhatsAppCustomer? record,
        List<TrackedOrder> others,
        string savedKey,
        (string Name, string Phone) spelt,
        CustomerChange? change,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        // An order saved before customers were records joins the record of its phone and name.
        if (record is null)
        {
            await JoinAsync(order, cancellationToken);
            return Result.Success();
        }

        if (order.CustomerKey == savedKey)
        {
            // The same customer spelt otherwise ("Ahmet ornek", "Ahmet Örnek") is set right everywhere — only a spelling
            // this edit changed: an edit of the address alone leaves the customer as they are, however each is spelt.
            if ((order.CustomerName, order.Phone) != spelt)
                await WhatsAppCustomers.RenameAsync(
                    context,
                    record,
                    order.CustomerName,
                    order.Phone,
                    now,
                    cancellationToken
                );
            record.TakeAddressOf(order);
            return Result.Success();
        }

        // This order alone to the customer typed; the one it leaves is counted without it and gets its own door back.
        // With nothing else to leave, it is the record itself set right — below — not an empty record left behind.
        if (change == CustomerChange.AnotherCustomer && others.Count > 0)
        {
            await CustomerHistory.RecountAsync(context, others, record.Key, cancellationToken);
            await WhatsAppCustomers.GiveBackAddressAsync(context, record, order, cancellationToken);
            await JoinAsync(order, cancellationToken);
            return Result.Success();
        }

        // The customer set right — asked, or with nothing else to move. A customer the tenant already has under the new
        // key takes them in: one person, one record.
        var existing = await context.WhatsAppCustomers.FirstOrDefaultAsync(
            c => c.Key == order.CustomerKey && c.Id != record.Id,
            cancellationToken
        );
        if (existing is null)
        {
            await WhatsAppCustomers.RenameAsync(
                context,
                record,
                order.CustomerName,
                order.Phone,
                now,
                cancellationToken
            );
            record.TakeAddressOf(order);
            return Result.Success();
        }
        var merged = await WhatsAppCustomers.MergeAsync(context, record, existing, now, cancellationToken);
        if (merged.IsFailure)
            return merged;
        existing.TakeAddressOf(order);
        return Result.Success();
    }

    /// <summary>The order to the record of its phone and name — found or made — counted among their orders.</summary>
    private async Task JoinAsync(TrackedOrder order, CancellationToken cancellationToken)
    {
        var target = await WhatsAppCustomers.FindOrMakeAsync(
            context,
            order.CustomerName,
            order.Phone,
            cancellationToken
        );
        List<TrackedOrder> theirs =
            target.Id == 0
                ? []
                : await WhatsAppCustomers
                    .OrdersOf(context, target.Id)
                    .Where(o => o.Id != order.Id)
                    .ToListAsync(cancellationToken);
        order.BelongTo(target);
        target.TakeAddressOf(order);
        await CustomerHistory.RecountAsync(context, [order, .. theirs], target.Key, cancellationToken);
    }
}
