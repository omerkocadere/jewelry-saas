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
/// <para><b>Admin policy, and it belongs here rather than on the route.</b> The question is "how much
/// does the shop hold" — an owner's, not a counter's: a seller reads the drawers they work under
/// Kasalarım and the products on their shelves under Ürünler, and needs no total across branches. The
/// route guard and the hidden menu row are honest UI and neither is a boundary; this line is.</para>
///
/// <para>It used to be open, on the argument that the screen carried no money. That was half true at
/// best — the has total times the gram rate the counter already reads is one multiplication — and it
/// stopped being true at all when stock priced by the piece began carrying its cost. What stays true is
/// the other half: <i>metal</i> cost is still absent, still on the position endpoint, and still the
/// figure that must never sit beside a metal weight.</para>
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
                    + "cash in each currency, and the per-valuable and per-hallmark rows behind them, "
                    + "plus stock priced by the piece with what it cost. No metal cost and no market "
                    + "value. TenantAdmin only. Optionally filter by StoreId."
            )
            .Produces<AssetsDto>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);
    }

    private static async Task<IResult> GetAssets([AsParameters] GetAssetsQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
