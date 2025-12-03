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
            .WithDescription("Retrieves product details by short code with current exchange rate applied")
            .Produces<ProductDto>(200)
            .Produces<ProblemDetails>(404);
    }

    private static async Task<IResult> GetByShortCode(ISender sender, string shortCode)
    {
        var result = await sender.Send(new GetProductByShortCodeQuery(shortCode));
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
