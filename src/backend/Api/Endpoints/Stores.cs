using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Stores.Common;
using KuyumSmart.Application.Stores.GetStores;

namespace KuyumSmart.Api.Endpoints;

public class Stores : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetStores, "stores")
            .WithName("GetStores")
            .WithSummary("Get stores for current tenant")
            .Produces<List<StoreDto>>(200)
            .RequireAuthorization(policy => policy.RequireRole(Roles.SuperAdmin, Roles.Admin));
    }

    private static async Task<IResult> GetStores(ISender sender)
    {
        var result = await sender.Send(new GetStoresQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
