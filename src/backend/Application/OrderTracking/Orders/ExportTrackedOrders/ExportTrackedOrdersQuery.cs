using System.Globalization;
using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Domain.OrderTracking;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Application.OrderTracking.Orders.ExportTrackedOrders;

/// <summary>
/// The orders the list shows, as a spreadsheet — one row per piece, the columns of the tenant's own order sheet.
/// </summary>
public sealed record ExportTrackedOrdersQuery : IQuery<byte[]>, ITenantScoped, ITrackedOrderFilter
{
    public TrackedOrderStatus[]? Statuses { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public OrderDate? DateOf { get; init; }
    public CallFilter? Call { get; init; }
    public string? CustomerKey { get; init; }
    public OrderPaymentMethod? PaymentMethod { get; init; }
    public OrderPaymentStatus? PaymentStatus { get; init; }
    public string? PaymentNote { get; init; }
    public string? OrderNote { get; init; }
    public string? CancelReason { get; init; }
    public OrderChannel? Channel { get; init; }
    public OrderKind? Kind { get; init; }
    public int? ProductKindId { get; init; }
    public int? ProductGroupId { get; init; }
    public CatalogFulfilment? Fulfilment { get; init; }
    public int? ProductId { get; init; }
    public string? ChainType { get; init; }
    public string? Size { get; init; }
    public string? Figure { get; init; }
    public string? Plating { get; init; }
    public OrderSearchScope? SearchIn { get; init; }
    public int[]? StageIds { get; init; }
    public bool? WithoutStage { get; init; }
    public bool? UpdatedOnly { get; init; }
    public bool? UrgentOnly { get; init; }
    public bool? DuplicatesOnly { get; init; }
    public bool? ConflictsOnly { get; init; }
    public bool? DhlConflictsOnly { get; init; }
    public CarrierStep[]? CarrierSteps { get; init; }
    public string? City { get; init; }
    public string? District { get; init; }
    public string? SearchTerm { get; init; }
    public ExportFormat? Format { get; init; }
}

internal sealed class ExportTrackedOrdersQueryHandler(
    IApplicationDbContext context,
    ILocalizer localizer,
    TimeProvider timeProvider,
    [FromKeyedServices(ExportFormat.Excel)] IExportBuilder excelBuilder,
    [FromKeyedServices(ExportFormat.Csv)] IExportBuilder csvBuilder
) : IQueryHandler<ExportTrackedOrdersQuery, byte[]>
{
    /// <summary>Two years of a busy tenant's open orders; a sheet past this is not one anyone reads.</summary>
    private const int ExportLimit = 20_000;

    public async Task<Result<byte[]>> Handle(ExportTrackedOrdersQuery request, CancellationToken cancellationToken)
    {
        var duplicateIds =
            request.DuplicatesOnly == true
                ? await OrderDuplicates.FlaggedIdsAsync(
                    context,
                    await OrderDuplicates.WindowAsync(context, cancellationToken),
                    cancellationToken
                )
                : null;
        var found = context
            .TrackedOrders.AsNoTracking()
            .Filter(request, context, timeProvider.GetTenantToday(), duplicateIds);
        // The sheet runs the way the list does by default, the exact letters first included.
        var sorted = found.InListOrder(request, context, orderBy: null, GetTrackedOrdersQuery.Sorts);
        // Read with the filter, split in three, so a search runs three times; not by id, as the list reads its page
        // (GetTrackedOrdersQueryHandler). A sheet holds up to 20,000 orders, and past 2,100 ids EF sends them as one JSON
        // parameter, which SQL Server reads with a lookup per id: for a 6,216-order tenant the three reads by id took
        // 120,587 pages, and these take 1,357.
        var orders = await sorted.Take(ExportLimit).Include(o => o.Lines).AsSplitQuery().ToListAsync(cancellationToken);

        // The sheet has no duplicates column: the filter narrows it, and no order's others are looked up. Nor does it say
        // what an order's latest step was, or who took it, only when: one look-up per order buys nothing it prints.
        var read = await TrackedOrderReadModel.ForAsync(
            context,
            orders,
            timeProvider,
            duplicateWindowDays: null,
            latestSteps: false,
            cancellationToken
        );
        var rows = orders
            .Select(order => read.ListItem(order))
            .SelectMany(order => order.Lines.Select(line => (Order: order, Line: line)))
            .ToList();

        string Label(string key) => localizer[$"Export.OrderTracking.{key}"];
        string Local(DateTimeOffset at) => at.AtTenant().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

        (string, Func<(TrackedOrderListItemDto Order, TrackedOrderLineDto Line), object?>)[] columns =
        [
            (Label("Number"), r => r.Order.Number),
            (Label("Channel"), r => localizer[$"Export.OrderTracking.Channel.{r.Order.Channel}"]),
            (Label("Kind"), r => localizer[$"Export.OrderTracking.Kind.{r.Order.Kind}"]),
            (Label("WebNumber"), r => r.Order.ExternalOrderNumber),
            (Label("OrderedAt"), r => Local(r.Order.OrderedAt)),
            (Label("Created"), r => Local(r.Order.Created)),
            // Only the step's day, the order's own LastActivityAt. The sheet reads no step (latestSteps: false above),
            // so LastActivity's Kind and By name every order's creation and its creator: a column of either must
            // turn the read back on, at one look-up per order.
            (Label("LastActivity"), r => Local(r.Order.LastActivity.At)),
            (Label("DelayDays"), r => r.Order.DelayDays),
            (
                Label("SpecialShipDate"),
                r => r.Order.SpecialShipDate?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
            ),
            (Label("Urgent"), r => r.Order.IsUrgent ? localizer["Export.Yes"] : null),
            (Label("ProductKind"), r => r.Line.KindName),
            (
                Label("Fulfilment"),
                r => r.Line.Fulfilment is { } f ? localizer[$"Export.OrderTracking.Fulfilment.{f}"] : null
            ),
            (Label("Product"), r => r.Line.ProductName),
            (Label("Quantity"), r => r.Line.Quantity),
            (Label("Personalization"), r => r.Line.Personalization),
            (Label("Figure"), r => ValuesText(r.Line, LineField.Figure)),
            (Label("ChainType"), r => ValuesText(r.Line, LineField.ChainType)),
            (Label("Size"), r => ValuesText(r.Line, LineField.Size)),
            (Label("Plating"), r => ValuesText(r.Line, LineField.Plating)),
            (Label("StoneStyle"), r => ValuesText(r.Line, LineField.StoneStyle)),
            (Label("DesignTemplate"), r => ValuesText(r.Line, LineField.DesignTemplate)),
            (Label("FontByImage"), r => r.Line.FontByImage ? localizer["Export.Yes"] : null),
            (Label("Stage"), r => r.Line.StageName),
            (Label("Note"), r => r.Order.Note),
            (Label("PaymentNote"), r => r.Order.PaymentNote),
            (Label("Customer"), r => r.Order.CustomerName),
            (Label("CustomerOrderCount"), r => r.Order.CustomerOrderCount),
            (Label("City"), r => r.Order.City),
            (Label("District"), r => r.Order.District),
            (Label("Phone"), r => r.Order.Phone),
            (Label("Status"), r => localizer[$"Export.OrderTracking.Status.{r.Order.Status}"]),
            (Label("CancelReason"), r => r.Order.CancelReason),
            (Label("CancelNote"), r => r.Order.CancelNote),
            (Label("TrackingNumber"), r => r.Order.TrackingNumber),
            (Label("DhlStatus"), r => r.Order.CarrierStatusText),
            (
                Label("ShippedAt"),
                r => r.Order.ShippedAt?.TenantDay().ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
            ),
            (Label("UnitPrice"), r => r.Line.UnitPrice),
            (Label("Total"), r => r.Order.Total),
            (
                Label("PaymentMethod"),
                r => r.Order.PaymentMethod is { } m ? localizer[$"Export.OrderTracking.Payment.{m}"] : null
            ),
        ];

        var builder = request.Format == ExportFormat.Csv ? csvBuilder : excelBuilder;
        return builder.Build(rows, columns);
    }

    /// <summary>A piece's values in one column, in one cell in the order they were picked: two charms "Nazar, Kalp".</summary>
    private static string? ValuesText(TrackedOrderLineDto line, LineField field) =>
        line.Choices.Any(c => c.Field == field)
            ? string.Join(", ", line.Choices.Where(c => c.Field == field).Select(c => c.Value))
            : null;
}
