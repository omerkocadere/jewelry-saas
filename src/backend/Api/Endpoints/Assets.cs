using KuyumSmart.Application.Assets.Common;
using KuyumSmart.Application.Assets.GetAssets;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// What the shop physically holds — the drawers and the shelves, on one screen.
/// </summary>
/// <remarks>
/// <para><b>Its own group rather than a route under Vaults or Products</b>, because it is neither: it
/// is the one question that spans both, and hanging it off either would leave that group's handler
/// querying the other's table.</para>
///
/// <para><b>Every tenant role, no admin policy.</b> A seller already sees the drawers they work and
/// the products on their shelves; this only adds them up. The figures that <i>are</i> withheld — what
/// the stock cost, what it is worth today — live on the position endpoint, behind the admin policy, and
/// deliberately never appear here.</para>
/// </remarks>
public class Assets : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetAssets)
            .WithSummary("Everything the shop physically holds")
            .WithDescription(
                "Returns the fine gold and fine silver in the drawers and on the shelves, plus the "
                    + "cash in each currency, and the per-valuable and per-hallmark rows behind them. "
                    + "Physical stock only: no cost and no market value. Optionally filter by StoreId; "
                    + "a seller sees only the drawers they are assigned to."
            )
            .Produces<AssetsDto>(StatusCodes.Status200OK)
            .RequireAuthorization();
    }

    private static async Task<IResult> GetAssets([AsParameters] GetAssetsQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
