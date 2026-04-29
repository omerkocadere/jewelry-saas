using KuyumSmart.Application.InventoryStocks.Common;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryStocks;

public sealed record GetInventoryStocksQuery
    : QueryParamsBase,
        IQuery<PaginatedList<InventoryStockSummaryDto>>,
        ITenantScoped
{
    public int? StoreId { get; init; }
    public DateOnly? DateOn { get; init; }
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
            .InventoryStocks.Where(s => s.Details.Any())
            .WhereIf(request.StoreId, s => s.StoreId == request.StoreId!.Value)
            .WhereIf(request.DateOn, s => s.Created >= dateStart!.Value && s.Created < dateEnd!.Value)
            .OrderBy(request.OrderBy ?? "Created desc")
            .ProjectToPagedAsync<InventoryStockSummaryDto>(request);

        return paged;
    }
}
