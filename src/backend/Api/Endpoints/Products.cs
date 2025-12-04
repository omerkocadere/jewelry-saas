using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Products.GetByShortCode;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Endpoints;

public class Products : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetByShortCode, "{shortCode}")
            .WithName("GetProductByShortCode")
            .WithSummary("Get product by ShortCode")
            .WithDescription(
                "Requires authentication. Returns product data from the authenticated user's tenant. This endpoint is distinct from the demo endpoint and only exposes data belonging to the current tenant."
            )
            .Produces<ProductDto>(200)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .RequireAuthorization();
    }

    private static async Task<IResult> GetByShortCode(ISender sender, string shortCode)
    {
        var result = await sender.Send(new GetProductByShortCodeQuery(shortCode));
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
