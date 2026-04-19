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
    : IQueryHandler<GetInventoryStocksQuery, PaginatedList<InventoryStockSummaryDto>>,
        ITenantScoped
{
    public async Task<Result<PaginatedList<InventoryStockSummaryDto>>> Handle(
        GetInventoryStocksQuery request,
        CancellationToken cancellationToken
    )
    {
        // Use explicit UTC offset so DateTimeOffset comparisons on Created are unambiguous.
        var dateStart = request.DateOn is not null
            ? (DateTimeOffset?)new DateTimeOffset(request.DateOn.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
            : null;
        var dateEnd = dateStart?.AddDays(1);

        var pagedStocks = await dbContext
            .InventoryStocks.WhereIf(request.StoreId, s => s.StoreId == request.StoreId!.Value)
            .WhereIf(request.DateOn, s => s.Created >= dateStart!.Value && s.Created < dateEnd!.Value)
            .Select(s => new
            {
                s.Id,
                s.StoreId,
                StoreName = s.Store!.Name,
                s.Notes,
                s.Created,
                ScannedCount = s.Details.Count,
                s.StockAtCount,
                s.FoundCount,
                s.MissingCount,
                s.SurplusCount,
            })
            .OrderBy(request.OrderBy ?? "Created desc")
            .ToPaginatedListAsync(request.PageNumberValue, request.PageSizeValue);

        var dtos = pagedStocks
            .Items.Select(s =>
            {
                var matchPercentage =
                    s.StockAtCount > 0
                        ? Math.Min(100m, Math.Round((decimal)s.FoundCount / s.StockAtCount * 100, 1))
                        : 0m;

                return new InventoryStockSummaryDto
                {
                    Id = s.Id,
                    StoreId = s.StoreId,
                    StoreName = s.StoreName,
                    Notes = s.Notes,
                    Created = s.Created,
                    ScannedCount = s.ScannedCount,
                    StockAtCount = s.StockAtCount,
                    FoundCount = s.FoundCount,
                    MissingCount = s.MissingCount,
                    SurplusCount = s.SurplusCount,
                    MatchPercentage = matchPercentage,
                };
            })
            .ToList();

        return new PaginatedList<InventoryStockSummaryDto>(
            dtos,
            pagedStocks.TotalCount,
            pagedStocks.PageNumber,
            pagedStocks.PageSize
        );
    }
}
