using KuyumSmart.Application.Valuables.GetPriceBoard;
using KuyumSmart.Application.Valuables.ValueValuable;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// What the counter is quoted for a valuable.
/// </summary>
/// <remarks>
/// Feeds the POS line before the seller argues with it. A <c>null</c> rate in the response is the
/// screen's cue that no quote exists and the operator has to type a price — sterling, or a metal the
/// rate feed cannot reach. That is deliberately not an error: refusing the tender would be wrong, and
/// quoting sterling as if it were lira would be worse.
/// </remarks>
public sealed class Valuations : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(ValueValuable, string.Empty)
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy)
            .Produces<ValuationDto>(StatusCodes.Status200OK)
            // The rate feed is down and this valuable cannot be priced without it.
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        groupBuilder
            .MapGet(GetPriceBoard, "board")
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy)
            .Produces<IReadOnlyList<BoardPriceDto>>(StatusCodes.Status200OK);
    }

    /// <summary>Price one valuable at the counter's live rates</summary>
    internal static async Task<IResult> ValueValuable([AsParameters] ValueValuableQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Price one unit of every valuable the counter's tiles show</summary>
    internal static async Task<IResult> GetPriceBoard([AsParameters] GetPriceBoardQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
