using KuyumSmart.Application.Compliance.Reviews;
using KuyumSmart.Application.Compliance.Reviews.DecideFreezeListMatch;
using KuyumSmart.Application.Compliance.Reviews.GetFreezeListMatch;
using KuyumSmart.Application.Compliance.Reviews.GetFreezeListMatches;
using KuyumSmart.Application.Compliance.Reviews.GetFreezeListState;
using KuyumSmart.Application.Compliance.Reviews.RefreshFreezeList;

namespace KuyumSmart.Api.Endpoints;

/// <summary>The owner's compliance reviews: cards that matched MASAK's freeze list, and the list's state.</summary>
public sealed class Compliance : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var owner = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy)
            .AddEndpointFilter<NotWhileImpersonatingEndpointFilter>();

        owner
            .MapGet(GetFreezeListMatches, "matches")
            .Produces<PaginatedList<FreezeListMatchListItemDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        owner
            .MapGet(GetFreezeListMatch, "matches/{id:int}")
            .Produces<FreezeListMatchDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        owner
            .MapPost(DecideFreezeListMatch, "matches/{id:int}/decision")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        owner
            .MapGet(GetFreezeListState, "freeze-list")
            .Produces<FreezeListStateDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        owner
            .MapPost(RefreshFreezeList, "freeze-list/refresh")
            .Produces<FreezeListStateDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    /// <summary>List the shop's freeze-list reviews</summary>
    internal static async Task<IResult> GetFreezeListMatches(
        [AsParameters] GetFreezeListMatchesQuery query,
        ISender sender
    )
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get one freeze-list review</summary>
    internal static async Task<IResult> GetFreezeListMatch(int id, ISender sender)
    {
        var result = await sender.Send(new GetFreezeListMatchQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Decide a freeze-list review</summary>
    internal static async Task<IResult> DecideFreezeListMatch(
        int id,
        DecideFreezeListMatchCommand command,
        ISender sender
    )
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Get the freeze list's state</summary>
    internal static async Task<IResult> GetFreezeListState(ISender sender)
    {
        var result = await sender.Send(new GetFreezeListStateQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Refresh the freeze list now</summary>
    internal static async Task<IResult> RefreshFreezeList(ISender sender)
    {
        var result = await sender.Send(new RefreshFreezeListCommand());
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
