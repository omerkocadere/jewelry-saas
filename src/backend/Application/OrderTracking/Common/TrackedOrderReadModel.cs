using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// What an order's rows need from beside it — stage names, the catalogue's kind and stock-or-drawing, the store's
/// picture host — read once for a page of orders and laid onto each.
/// </summary>
/// <remarks>
/// The list, the detail and the Excel all print an order the same way; this is the one place that says how.
/// </remarks>
internal sealed class TrackedOrderReadModel
{
    private readonly Dictionary<int, ProductionStage> _stages;
    private readonly Dictionary<int, (CatalogFulfilment? Fulfilment, string? KindName)> _catalog;
    private readonly string? _merchantId;
    private readonly DateOnly _today;
    private readonly Dictionary<string, int> _customers;
    private readonly IReadOnlyDictionary<int, IReadOnlyList<DuplicateOrderDto>> _duplicates;
    private readonly Dictionary<int, (TrackedOrderEventKind Kind, int? By)> _latestSteps;
    private readonly UserNameLookup _names;
    private readonly Dictionary<int, string> _paymentNotes;
    private readonly Dictionary<int, string> _cancelReasons;

    private TrackedOrderReadModel(
        Dictionary<int, ProductionStage> stages,
        Dictionary<int, (CatalogFulfilment?, string?)> catalog,
        string? merchantId,
        DateOnly today,
        Dictionary<string, int> customers,
        IReadOnlyDictionary<int, IReadOnlyList<DuplicateOrderDto>> duplicates,
        Dictionary<int, (TrackedOrderEventKind, int?)> latestSteps,
        UserNameLookup names,
        Dictionary<int, string> paymentNotes,
        Dictionary<int, string> cancelReasons
    )
    {
        _paymentNotes = paymentNotes;
        _cancelReasons = cancelReasons;
        _stages = stages;
        _catalog = catalog;
        _merchantId = merchantId;
        _today = today;
        _customers = customers;
        _duplicates = duplicates;
        _latestSteps = latestSteps;
        _names = names;
    }

    /// <param name="duplicateWindowDays">
    /// The owner's duplicate window (<see cref="OrderDuplicates.WindowAsync"/>): the orders' possible duplicates are
    /// looked up for their customers only (<see cref="OrderDuplicates.OfAsync"/>). Null where none is shown — the Excel
    /// has no column for them.
    /// </param>
    /// <param name="latestSteps">
    /// Whether each order's latest step is read — what it was and who took it, the list's and the detail's "Son işlem".
    /// False for the Excel, which prints only the step's day, the order's own <see cref="TrackedOrder.LastActivityAt"/>:
    /// its rows name the order's creation instead.
    /// </param>
    public static async Task<TrackedOrderReadModel> ForAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<TrackedOrder> orders,
        TimeProvider timeProvider,
        int? duplicateWindowDays,
        bool latestSteps,
        CancellationToken cancellationToken
    )
    {
        var stages = await context.ProductionStages.AsNoTracking().ToDictionaryAsync(s => s.Id, cancellationToken);

        var productIds = orders
            .SelectMany(o => o.Lines)
            .Select(l => l.CatalogProductId)
            .OfType<int>()
            .Distinct()
            .ToList();
        var catalog =
            productIds.Count == 0
                ? []
                : await context
                    .OrderCatalogProducts.Where(p => productIds.Contains(p.Id))
                    .Select(p => new
                    {
                        p.Id,
                        p.Fulfilment,
                        KindName = context
                            .OrderProductKinds.Where(k => k.Id == p.KindId)
                            .Select(k => k.Name)
                            .FirstOrDefault(),
                    })
                    .ToDictionaryAsync(p => p.Id, p => (p.Fulfilment, p.KindName), cancellationToken);

        var merchantId = await context
            .OrderTrackingSettings.Select(s => s.MerchantId)
            .FirstOrDefaultAsync(cancellationToken);

        // The words of the notes and reasons these orders hold by id — renamed in the tenant's list, they read renamed here.
        var noteIds = orders.Select(o => o.PaymentNoteId).OfType<int>().Distinct().ToList();
        var paymentNotes =
            noteIds.Count == 0
                ? []
                : await context
                    .OrderPaymentNotes.Where(n => noteIds.Contains(n.Id))
                    .Select(n => new { n.Id, n.Name })
                    .ToDictionaryAsync(n => n.Id, n => n.Name, cancellationToken);
        var reasonIds = orders.Select(o => o.CancelReasonId).OfType<int>().Distinct().ToList();
        var cancelReasons =
            reasonIds.Count == 0
                ? []
                : await context
                    .OrderCancelReasons.Where(r => reasonIds.Contains(r.Id))
                    .Select(r => new { r.Id, r.Name })
                    .ToDictionaryAsync(r => r.Id, r => r.Name, cancellationToken);

        // A web order names the WhatsApp record of its phone and name, when there is one: the same person to open.
        var keys = orders
            .Where(o => o.CustomerId is null && o.CustomerKey != "")
            .Select(o => o.CustomerKey)
            .Distinct()
            .ToList();
        var customers =
            keys.Count == 0
                ? []
                : await context
                    .WhatsAppCustomers.Where(c => keys.Contains(c.Key))
                    // The two columns, not the record: the selectors of ToDictionaryAsync run on loaded, tracked rows.
                    .Select(c => new { c.Key, c.Id })
                    .ToDictionaryAsync(c => c.Key, c => c.Id, cancellationToken);

        var duplicates = duplicateWindowDays is { } window
            ? await OrderDuplicates.OfAsync(context, orders, window, cancellationToken)
            : new Dictionary<int, IReadOnlyList<DuplicateOrderDto>>();

        // Each order's latest timeline step — its "Son işlem" — and who took it; the step's day is the order's own
        // LastActivityAt, the one the list sorts and filters by. The step carries its order's id from the order, not from
        // its own column: that keeps EF's APPLY, a TOP(1) per order on the timeline's index, where the step's column
        // lets EF number the tenant's whole timeline and join it — on KuyumSmartTest 975 pages and 47 ms for a page of
        // 25 orders.
        var orderIds = orders.Select(o => o.Id).ToList();
        var steps =
            !latestSteps || orderIds.Count == 0
                ? []
                : await (
                    from o in context.TrackedOrders.Where(o => orderIds.Contains(o.Id))
                    from step in o
                        .Events.OrderByDescending(e => e.At)
                        .ThenByDescending(e => e.Id)
                        .Select(e => new
                        {
                            OrderId = o.Id,
                            e.Kind,
                            e.CreatedBy,
                        })
                        .Take(1)
                    select step
                ).ToDictionaryAsync(s => s.OrderId, s => (s.Kind, s.CreatedBy), cancellationToken);
        var names = await context.Users.ResolveAsync(
            orders.Select(o => o.CreatedBy).Concat(steps.Values.Select(s => s.CreatedBy)),
            cancellationToken
        );

        return new TrackedOrderReadModel(
            stages,
            catalog,
            merchantId,
            timeProvider.GetTenantToday(),
            customers,
            duplicates,
            steps,
            names,
            paymentNotes,
            cancelReasons
        );
    }

    /// <summary>The order's payment note in the words the list has for it now; null with none.</summary>
    public string? PaymentNoteOf(TrackedOrder order) =>
        order.PaymentNoteId is { } id ? _paymentNotes.GetValueOrDefault(id) : null;

    /// <summary>
    /// The order's cancel reason: the tenant's entry in its words now, or the system's own; null for an order that is not
    /// cancelled.
    /// </summary>
    public string? CancelReasonOf(TrackedOrder order) =>
        order.CancelReasonId is { } id
            ? _cancelReasons.GetValueOrDefault(id)
            : order.CancelSystemReason is { } system
                ? TrackedOrder.NameOf(system)
                : null;

    /// <param name="matching">
    /// The pieces that brought the order, each with whether it holds the letters searched
    /// (<see cref="TrackedOrderFilterExtensions.MatchingLinesAsync"/>): they come first — the letters' piece before the
    /// rest — so the row shows what it was found by. Otherwise the pieces keep the order they were taken in.
    /// </param>
    public TrackedOrderListItemDto ListItem(TrackedOrder order, IReadOnlyDictionary<int, bool>? matching = null) =>
        new(
            order.Id,
            order.Number,
            order.Channel,
            order.Kind,
            order.Status,
            order.ExternalOrderNumber,
            order.OrderedAt,
            order.SpecialShipDate,
            order.IsUrgent,
            order.CustomerName,
            order.Phone,
            order.City,
            order.District,
            order.CustomerOrderCount,
            order.Total,
            order.PaymentMethod,
            PaymentNoteOf(order),
            order.PaymentNoteId,
            order.Note,
            order.GiftNote,
            order.TrackingNumber,
            order.TrackingLink,
            order.ShippedAt,
            DelayDays(order, _today),
            [
                .. order
                    .Lines.OrderBy(l => Rank(matching, l.Id))
                    .ThenBy(l => l.Id)
                    .Select(l => Line(l, matching?.ContainsKey(l.Id) == true)),
            ],
            order.CallBackOn,
            order.CallBackOn is { } callBack ? callBack.DayNumber - _today.DayNumber : null,
            order.CallBackNote,
            order.PaymentStatus,
            order.CustomerKey,
            CustomerIdOf(order),
            order.MarkedUpdatedAt,
            _duplicates.GetValueOrDefault(order.Id) ?? [],
            order.Created,
            _names.GetOrNull(order.CreatedBy),
            LastActivity(order),
            order.HasChannelConflict,
            order.HasDhlConflict,
            order.ChannelStatus,
            CancelReasonOf(order),
            order.CancelNote,
            order.CarrierStep,
            order.CarrierStatusText,
            order.CarrierStatusAt,
            order.DhlParcelId
        );

    /// <summary>
    /// The order's latest step, on its own day, <see cref="TrackedOrder.LastActivityAt"/>. Read without the steps (the
    /// Excel, <c>latestSteps: false</c>), every order names its creation and its creator here, and only the day is
    /// true. Read with them, every order is born with its Created step, so one with none is only an order read before
    /// its timeline was saved — its creation is its latest step.
    /// </summary>
    private OrderActivityDto LastActivity(TrackedOrder order)
    {
        var (kind, by) = _latestSteps.TryGetValue(order.Id, out var step)
            ? step
            : (TrackedOrderEventKind.Created, order.CreatedBy);
        return new OrderActivityDto(kind, order.LastActivityAt, _names.GetOrNull(by));
    }

    /// <summary>The WhatsApp customer an order belongs to, its own or the record of its phone and name.</summary>
    public int? CustomerIdOf(TrackedOrder order) =>
        order.CustomerId ?? (_customers.TryGetValue(order.CustomerKey, out var id) ? id : null);

    /// <param name="isMatch">The list's filter chose this piece; false wherever no filter is asked (the detail, the Excel).</param>
    public TrackedOrderLineDto Line(TrackedOrderLine line, bool isMatch = false)
    {
        var stage = line.ProductionStageId is { } stageId ? _stages.GetValueOrDefault(stageId) : null;
        var catalog = line.CatalogProductId is { } productId ? _catalog.GetValueOrDefault(productId) : default;
        return new TrackedOrderLineDto(
            line.Id,
            line.CatalogProductId,
            line.ProductName,
            IkasImages.Url(_merchantId, line.ImageId, IkasImages.Thumbnail),
            IkasImages.Url(_merchantId, line.ImageId, IkasImages.Full),
            line.Quantity,
            line.UnitPrice,
            line.Personalization,
            line.ChoicesInOrder(),
            line.FontByImage,
            stage?.Id,
            // The one place a piece's stage name is made: a deleted stage leaves its name on the piece, and no id or
            // colour.
            stage?.Name ?? line.RetiredStageName,
            stage?.Color,
            catalog.Fulfilment,
            catalog.KindName,
            line.StageSetAt,
            isMatch
        );
    }

    /// <summary>The letters' piece, then the filter's other pieces, then the rest.</summary>
    private static int Rank(IReadOnlyDictionary<int, bool>? matching, int lineId)
    {
        if (matching is null || !matching.TryGetValue(lineId, out var letters))
            return 2;
        return letters ? 0 : 1;
    }

    /// <summary>
    /// Tenant days the order has waited to go: from the day it was due to leave — the day it was placed, or the ship-after
    /// day the customer asked for when that is later — to the day it left (shipped, cancelled or delivered), and to today
    /// while it is still here. Never below zero, so an order asked to wait reads 0 until its day comes. Null for an order
    /// that left on a day the web shop did not say — cancelled at the door, or shipped with no parcel number: it is not
    /// still waiting, and today is not its day.
    /// </summary>
    internal static int? DelayDays(TrackedOrder order, DateOnly today) =>
        DelayDays(
            order.OrderedAt,
            order.SpecialShipDate,
            order.Status,
            order.ShippedAt,
            order.CancelledAt,
            order.DeliveredAt,
            today
        );

    /// <inheritdoc cref="DelayDays(TrackedOrder, DateOnly)"/>
    /// <remarks>The same rule over an order's fields, for a report that reads them without loading the order.</remarks>
    internal static int? DelayDays(
        DateTimeOffset orderedAt,
        DateOnly? specialShipDate,
        TrackedOrderStatus status,
        DateTimeOffset? shippedAt,
        DateTimeOffset? cancelledAt,
        DateTimeOffset? deliveredAt,
        DateOnly today
    )
    {
        var due = orderedAt.TenantDay();
        if (specialShipDate is { } shipAfter && shipAfter > due)
            due = shipAfter;

        var left = shippedAt ?? cancelledAt ?? deliveredAt;
        if (left is null && status != TrackedOrderStatus.Open)
            return null;

        var to = left is { } at ? at.TenantDay() : today;
        return Math.Max(0, to.DayNumber - due.DayNumber);
    }
}
