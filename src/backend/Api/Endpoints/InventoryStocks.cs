using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Application.InventoryStocks.GetInventoryScanProducts;
using KuyumSmart.Application.InventoryStocks.GetInventoryScanReport;
using KuyumSmart.Application.InventoryStocks.GetInventoryStocks;

namespace KuyumSmart.Api.Endpoints;

public sealed class InventoryStocks : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetInventoryStockList, string.Empty)
            .Produces<PaginatedList<InventoryStockSummaryDto>>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapGet(GetInventoryScanReport, "{id:int}")
            .Produces<InventoryStockSummaryDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapGet(GetInventoryScanProducts, "{inventoryStockId:int}/products")
            .Produces<PaginatedList<InventoryProductDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);
    }

    private static async Task<IResult> GetInventoryStockList(
        ISender sender,
        [AsParameters] GetInventoryStocksQuery query
    )
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> GetInventoryScanReport(ISender sender, int id)
    {
        var result = await sender.Send(new GetInventoryScanReportQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> GetInventoryScanProducts(
        ISender sender,
        [AsParameters] GetInventoryScanProductsQuery query
    )
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
