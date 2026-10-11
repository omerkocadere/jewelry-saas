using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryStocks;

public sealed record GetInventoryStocksQuery
    : QueryParamsBase,
        IQuery<PaginatedList<InventoryStockReportDto>>,
        ITenantScoped
{
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of("created");

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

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

internal sealed class GetInventoryStocksQueryHandler(IApplicationDbContext dbContext, ICurrentUser currentUser)
    : IQueryHandler<GetInventoryStocksQuery, PaginatedList<InventoryStockReportDto>>
{
    public async Task<Result<PaginatedList<InventoryStockReportDto>>> Handle(
        GetInventoryStocksQuery request,
        CancellationToken cancellationToken
    )
    {
        // Explicit UTC offset so DateTimeOffset comparisons on Created are unambiguous.
        var dateStart = request.DateOn is { } dateOn
            ? (DateTimeOffset?)new DateTimeOffset(dateOn.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
            : null;
        var dateEnd = dateStart?.AddDays(1);

        // The officer's own store first: the request's StoreId then narrows within it, never past it.
        var paged = await dbContext
            .InventoryStocks.Accessible(currentUser)
            .Where(s => s.Details.Any() || s.ScanType == InventoryScanType.QrCode)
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
            .OrderBy(request.OrderBy ?? "created desc", GetInventoryStocksQuery.Sorts)
            .ProjectToPagedAsync<InventoryStockReportDto>(request, cancellationToken);

        // One query for the whole page's participants, however many each scan has. Resolved here
        // rather than joined in the projection because the user rows carry the soft-delete filter,
        // which blanked the participant tags the moment somebody left.
        var names = await dbContext.Users.ResolveAsync(
            paged.Items.SelectMany(s => s.Participants.Select(p => (int?)p.UserId)),
            cancellationToken
        );

        return paged.Map(s => s with { Participants = s.Participants.WithNames(names) });
    }
}
