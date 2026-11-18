using KuyumSmart.Application.Valuables.GetCounterRate;
using KuyumSmart.Application.Valuables.GetPriceBoard;
using KuyumSmart.Application.Valuables.OpenRateLock;
using KuyumSmart.Application.Valuables.ValueValuable;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// What the counter is quoted for a valuable.
/// </summary>
/// <remarks>
/// <para>Feeds the POS line before the seller argues with it. A <c>null</c> rate in the response is the
/// screen's cue that no quote exists and the operator has to type a price — sterling, or a metal the
/// rate feed cannot reach. That is deliberately not an error: refusing the tender would be wrong, and
/// quoting sterling as if it were lira would be worse.</para>
///
/// <para><b>And the lock a basket is quoted under.</b> <c>rate-locks</c> opens one; every read here
/// takes it as an optional <c>RateLockId</c> and then answers off the rate copy it holds. A lock that
/// is unknown or has run out is a 409 the counter answers by opening another.</para>
/// </remarks>
public sealed class Valuations : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(ValueValuable, string.Empty)
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy)
            .Produces<ValuationDto>(StatusCodes.Status200OK)
            // The rate lock the request named is unknown or has run out.
            .ProducesProblem(StatusCodes.Status409Conflict)
            // The rate feed is down and this valuable cannot be priced without it.
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        groupBuilder
            .MapGet(GetPriceBoard, "board")
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy)
            .Produces<IReadOnlyList<BoardPriceDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict);

        groupBuilder
            .MapGet(GetCounterRate, "counter-rate")
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy)
            .Produces<CounterRateDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // Every seller prices a basket, so every tenant role may lock its rates. Nothing of the tenant's is
        // held: the lock is a copy of rates that are the same for everyone.
        groupBuilder
            .MapPost(OpenRateLock, "rate-locks")
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy)
            .Produces<RateLockDto>(StatusCodes.Status200OK);
    }

    /// <summary>Price one valuable at the counter's rates</summary>
    /// <remarks>
    /// Live, or with RateLockId on the rate copy that lock holds. 409 RateLock.Expired when the lock is unknown or has
    /// run out.
    /// </remarks>
    internal static async Task<IResult> ValueValuable([AsParameters] ValueValuableQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Price one unit of every valuable the counter's tiles show</summary>
    /// <remarks>
    /// Live, or with RateLockId on the rate copy that lock holds. 409 RateLock.Expired when the lock is unknown or has
    /// run out.
    /// </remarks>
    internal static async Task<IResult> GetPriceBoard([AsParameters] GetPriceBoardQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get the has gram rate a fiş rung up now would be sealed at</summary>
    /// <remarks>
    /// The market's has rate, which is what the completing handler seals from. The tenant's own has fiyatı counts its
    /// stock and never a fiş, so it is not this rate. A null rate means the feed is silent and the counter types one;
    /// the feed's last-known reading comes with it as a suggestion. With RateLockId the rate is the one the lock
    /// holds, which is the rate the basket's fiş will be sealed at; 409 RateLock.Expired when the lock is unknown or
    /// has run out.
    /// </remarks>
    internal static async Task<IResult> GetCounterRate([AsParameters] GetCounterRateQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Lock the rates a basket is priced on</summary>
    /// <remarks>
    /// Holds the current rate copy for a fixed time and answers with its id. Send the id with every price the basket
    /// asks for and with the fiş itself, and all of them read that one copy. lifetimeSeconds is how long the lock has
    /// left as the answer leaves: count it down on the device's own clock rather than comparing expiresAt with it.
    /// </remarks>
    internal static async Task<IResult> OpenRateLock(ISender sender)
    {
        var result = await sender.Send(new OpenRateLockCommand());
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
