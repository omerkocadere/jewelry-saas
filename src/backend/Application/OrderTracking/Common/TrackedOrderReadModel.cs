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

    private TrackedOrderReadModel(
        Dictionary<int, ProductionStage> stages,
        Dictionary<int, (CatalogFulfilment?, string?)> catalog,
        string? merchantId,
        DateOnly today
    )
    {
        _stages = stages;
        _catalog = catalog;
        _merchantId = merchantId;
        _today = today;
    }

    public static async Task<TrackedOrderReadModel> ForAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<TrackedOrder> orders,
        TimeProvider timeProvider,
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

        return new TrackedOrderReadModel(stages, catalog, merchantId, timeProvider.GetShopToday());
    }

    /// <param name="matching">
    /// The pieces the list's filter is about, each with whether it holds the letters searched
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
            order.PaymentNote,
            order.Note,
            order.TrackingNumber,
            order.TrackingLink,
            DelayDays(order, _today),
            WaitingStage(order),
            [.. order.Lines.OrderBy(l => Rank(matching, l.Id)).ThenBy(l => l.Id).Select(Line)]
        );

    public TrackedOrderLineDto Line(TrackedOrderLine line)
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
            line.Figure,
            line.ChainType,
            line.Size,
            line.Plating,
            line.StoneStyle,
            line.DesignTemplate,
            line.FontByImage,
            stage?.Id,
            stage?.Name,
            stage?.IsReadyToShip ?? false,
            catalog.Fulfilment,
            catalog.KindName,
            line.ExtraOptions
        );
    }

    /// <summary>
    /// The stage an open order waits on: its least advanced piece's — one with no stage yet before any, then the stages
    /// not ready before the ready ones, each in the shop's order of them.
    /// </summary>
    private TrackedOrderStageDto? WaitingStage(TrackedOrder order)
    {
        if (order.Status != TrackedOrderStatus.Open || order.Lines.Count == 0)
            return null;

        var stages = order
            .Lines.Select(l => l.ProductionStageId is { } id ? _stages.GetValueOrDefault(id) : null)
            .ToList();
        if (stages.Exists(s => s is null))
            return new TrackedOrderStageDto(null, false);

        var least = stages
            .OfType<ProductionStage>()
            .OrderBy(s => s.IsReadyToShip)
            .ThenBy(s => s.SortOrder)
            .ThenBy(s => s.Id)
            .First();
        return new TrackedOrderStageDto(least.Name, least.IsReadyToShip);
    }

    /// <summary>The letters' piece, then the filter's other pieces, then the rest.</summary>
    private static int Rank(IReadOnlyDictionary<int, bool>? matching, int lineId)
    {
        if (matching is null || !matching.TryGetValue(lineId, out var letters))
            return 2;
        return letters ? 0 : 1;
    }

    /// <summary>
    /// Shop days the order has waited to go: from the day it was due to leave — the day it was placed, or the ship-after
    /// day the customer asked for when that is later — to the day it left (shipped, cancelled or delivered), and to today
    /// while it is still here. Never below zero, so an order asked to wait reads 0 until its day comes. Null for an order
    /// that left on a day the web shop did not say — cancelled at the door, or shipped with no parcel number: it is not
    /// still waiting, and today is not its day.
    /// </summary>
    internal static int? DelayDays(TrackedOrder order, DateOnly today)
    {
        var due = DateOnly.FromDateTime(order.OrderedAt.AtShop().DateTime);
        if (order.SpecialShipDate is { } shipAfter && shipAfter > due)
            due = shipAfter;

        var left = order.ShippedAt ?? order.CancelledAt ?? order.DeliveredAt;
        if (left is null && order.Status != TrackedOrderStatus.Open)
            return null;

        var to = left is { } at ? DateOnly.FromDateTime(at.AtShop().DateTime) : today;
        return Math.Max(0, to.DayNumber - due.DayNumber);
    }
}
