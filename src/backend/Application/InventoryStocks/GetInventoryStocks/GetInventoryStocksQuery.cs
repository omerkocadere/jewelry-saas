using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryStocks;

public sealed record GetInventoryStocksQuery
    : QueryParamsBase,
        IQuery<PaginatedList<InventoryStockSummaryDto>>,
        ITenantScoped
{
    public int? StoreId { get; init; }
    public DateOnly? DateOn { get; init; }

    /// <summary>Optional multi-select filter — include only scans with one of these scan types.</summary>
    public InventoryScanType[]? ScanTypes { get; init; }

    /// <summary>Optional multi-select filter — include only scans with one of these statuses.</summary>
    public InventoryStockStatus[]? Statuses { get; init; }

    /// <summary>
    /// Optional multi-select filter — include only scans where any participant
    /// (RFID operator or QR participant) is in this user-id set.
    /// </summary>
    public int[]? ScannedByUserIds { get; init; }
}

internal sealed class GetInventoryStocksQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<GetInventoryStocksQuery, PaginatedList<InventoryStockSummaryDto>>
{
    public async Task<Result<PaginatedList<InventoryStockSummaryDto>>> Handle(
        GetInventoryStocksQuery request,
        CancellationToken cancellationToken
    )
    {
        // Explicit UTC offset so DateTimeOffset comparisons on Created are unambiguous.
        var dateStart = request.DateOn is { } dateOn
            ? (DateTimeOffset?)new DateTimeOffset(dateOn.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
            : null;
        var dateEnd = dateStart?.AddDays(1);

        var paged = await dbContext
            .InventoryStocks.Where(s => s.Details.Any() || s.ScanType == InventoryScanType.QrCode)
            .WhereIf(request.StoreId, s => s.StoreId == request.StoreId!.Value)
            .WhereIf(request.DateOn, s => s.Created >= dateStart!.Value && s.Created < dateEnd!.Value)
            .WhereIf(request.ScanTypes?.Length > 0, s => request.ScanTypes!.Contains(s.ScanType))
            // Explicit status filter: honour as-is (Canceled visible for audit).
            // No filter: hide Canceled by default — they clutter the list and produce no report.
            .WhereIf(request.Statuses?.Length > 0, s => s.Status.HasValue && request.Statuses!.Contains(s.Status.Value))
            .WhereIf(request.Statuses is null or [], s => s.Status != InventoryStockStatus.Canceled)
            .WhereIf(
                request.ScannedByUserIds?.Length > 0,
                s => s.Participants.Any(p => request.ScannedByUserIds!.Contains(p.UserId))
            )
            .OrderBy(request.OrderBy ?? "Created desc")
            .ProjectToPagedAsync<InventoryStockSummaryDto>(request);

        // Participants are populated by Mapster (single query via User nav prop).
        // Derive creator display name in memory — no additional DB round-trip.
        foreach (var item in paged.Items)
        {
            var creator = item.Participants.FirstOrDefault(p => p.UserId == item.CreatedBy);
            item.CreatedByUserName = creator?.DisplayName ?? string.Empty;
        }

        return paged;
    }
}
