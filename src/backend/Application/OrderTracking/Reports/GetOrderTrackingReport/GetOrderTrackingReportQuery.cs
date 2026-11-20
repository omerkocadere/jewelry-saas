using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Reports.GetOrderTrackingReport;

/// <summary>
/// The owner's report on the order panel for a period — a preset ending today, or two days the reader picked
/// (<see cref="ReportPeriod.Custom"/>), in the tenant's days.
/// </summary>
public sealed record GetOrderTrackingReportQuery(ReportPeriod Period, DateOnly? From = null, DateOnly? To = null)
    : IQuery<OrderTrackingReportDto>,
        ITenantScoped;

/// <remarks>
/// Every stored order of the tenant is read, narrowly, and the figures are made in memory by
/// <see cref="OrderTrackingReportBuilder"/>: the records span all history and last year's column a year back, and a
/// tenant of Eli Star's size holds a few thousand orders a year. Revisit if a tenant passes some fifty thousand.
/// </remarks>
internal sealed class GetOrderTrackingReportQueryHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : IQueryHandler<GetOrderTrackingReportQuery, OrderTrackingReportDto>
{
    public async Task<Result<OrderTrackingReportDto>> Handle(
        GetOrderTrackingReportQuery request,
        CancellationToken cancellationToken
    )
    {
        var today = timeProvider.GetTenantToday();

        var orders = await context
            .TrackedOrders.AsNoTracking()
            .Select(o => new ReportOrder(
                o.Id,
                o.Channel,
                o.Kind,
                o.Status,
                o.OrderedAt,
                o.SpecialShipDate,
                o.ShippedAt,
                o.CancelledAt,
                o.DeliveredAt,
                o.Total,
                o.PaymentMethod,
                o.PaymentStatus,
                o.City,
                o.CustomerKey,
                o.CustomerName,
                o.CustomerId,
                o.CustomerOrderCount,
                o.CallBackOn,
                // The tenant's reason in its words now — a rename follows — or none: the system's own is the next column.
                context
                    .OrderCancelReasons.Where(r => r.Id == o.CancelReasonId)
                    .Select(r => r.Name)
                    .FirstOrDefault(),
                o.CancelSystemReason,
                o.Lines.Select(l => new ReportLine(
                        l.CatalogProductId,
                        l.ProductName,
                        l.ImageId,
                        l.Quantity,
                        l.UnitPrice * l.Quantity,
                        l.Choices.Where(c => c.Field == LineField.Plating)
                            .OrderBy(c => c.Position)
                            .Select(c => c.Value)
                            .ToList(),
                        l.ProductionStageId,
                        l.StageSetAt,
                        l.RetiredStageName != null
                    ))
                    .ToList()
            ))
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        var kinds = await context
            .OrderProductKinds.AsNoTracking()
            .ToDictionaryAsync(k => k.Id, k => k.Name, cancellationToken);
        var groups = await context
            .OrderProductGroups.AsNoTracking()
            .ToDictionaryAsync(g => g.Id, g => g.Name, cancellationToken);
        var products = await context
            .OrderCatalogProducts.AsNoTracking()
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.ImageId,
                p.KindId,
                p.Fulfilment,
                GroupIds = p.Groups.Select(g => g.GroupId).ToList(),
            })
            .ToListAsync(cancellationToken);
        var catalog = products
            .Select(p => new ReportCatalogProduct(
                p.Id,
                p.Name,
                p.ImageId,
                p.KindId is { } kindId ? kinds.GetValueOrDefault(kindId) : null,
                p.Fulfilment,
                [.. p.GroupIds.Select(id => groups.GetValueOrDefault(id)).OfType<string>()]
            ))
            .ToList();

        var stages = await context
            .ProductionStages.Select(s => new ReportStage(s.Id, s.Name))
            .ToListAsync(cancellationToken);
        var merchantId = await context
            .OrderTrackingSettings.Select(s => s.MerchantId)
            .FirstOrDefaultAsync(cancellationToken);

        return OrderTrackingReportBuilder.Build(
            new ReportInput(orders, catalog, stages, merchantId),
            ReportWindow.Resolve(request.Period, today, request.From, request.To),
            today
        );
    }
}
