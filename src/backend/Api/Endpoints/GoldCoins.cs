using KuyumSmart.Application.Valuables.GetGoldCoins;

namespace KuyumSmart.Api.Endpoints;

/// <summary>The minted-coin catalog every drawer screen and tender picker reads.</summary>
public sealed class GoldCoins : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // Any authenticated user: it is a reference table of weights, and every counter screen that
        // names a coin needs it.
        groupBuilder
            .MapGet(GetGoldCoins, string.Empty)
            .RequireAuthorization()
            .Produces<IReadOnlyList<GoldCoinDto>>(StatusCodes.Status200OK);
    }

    /// <summary>The minted-coin catalog (sarrafiye)</summary>
    internal static async Task<IResult> GetGoldCoins(ISender sender)
    {
        var result = await sender.Send(new GetGoldCoinsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
