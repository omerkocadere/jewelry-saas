using KuyumSmart.Api.Extensions;

namespace KuyumSmart.Api.Endpoint;

public class Products : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetProductByShortCode, "/{shortCode}")
            .WithSummary("Get product by short code")
            .Produces<string>(200)
            .Produces(400);
    }

    private static async Task<IResult> GetProductByShortCode(string shortCode, ISender sender)
    {
        return Results.Ok("Products endpoint is working!");
    }
}
