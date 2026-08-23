using KuyumSmart.Application.VaultCounts.AddLine;
using KuyumSmart.Application.VaultCounts.Cancel;
using KuyumSmart.Application.VaultCounts.Close;
using KuyumSmart.Application.VaultCounts.Common;
using KuyumSmart.Application.VaultCounts.GetDetail;
using KuyumSmart.Application.VaultCounts.GetList;
using KuyumSmart.Application.VaultCounts.Record;
using KuyumSmart.Application.VaultCounts.Start;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Counting a drawer — the morning check and the evening close, which are the same operation.
/// </summary>
/// <remarks>
/// Every route is open to any tenant role: counting a drawer is the job of whoever works it, and which
/// drawers those are is <c>VaultAccess</c> in the handler, never a policy.
/// </remarks>
public sealed class VaultCounts : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var group = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        group.MapGet(GetCounts, string.Empty).Produces<PaginatedList<VaultCountSummaryDto>>(StatusCodes.Status200OK);

        group
            .MapGet(GetCount, "{countId:int}")
            .Produces<VaultCountDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPost(StartCount, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // The drawer already has a sheet open. The client's move is to load that one.
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPut(RecordLines, "{countId:int}/lines")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPost(AddLine, "{countId:int}/lines")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPost(CloseCount, "{countId:int}/close")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPost(CancelCount, "{countId:int}/cancel")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    [EndpointSummary("Counts on the drawers this user may work")]
    private static async Task<IResult> GetCounts([AsParameters] GetVaultCountsQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("One count sheet and every line on it")]
    private static async Task<IResult> GetCount(int countId, ISender sender)
    {
        var result = await sender.Send(new GetVaultCountQuery(countId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Open a count sheet, pre-filled with what the book says the drawer holds")]
    private static async Task<IResult> StartCount(StartVaultCountCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/VaultCounts/{id}", id), CustomResults.Problem);
    }

    [EndpointSummary("Write what was found onto one or more lines")]
    private static async Task<IResult> RecordLines(
        int countId,
        RecordVaultCountLinesCommand command,
        ISender sender
    )
    {
        if (countId != command.CountId)
            return Results.BadRequest("Route ID does not match command ID.");

        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Add a line for something found that the book has no row for")]
    private static async Task<IResult> AddLine(int countId, AddVaultCountLineCommand command, ISender sender)
    {
        if (countId != command.CountId)
            return Results.BadRequest("Route ID does not match command ID.");

        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/VaultCounts/{countId}/lines/{id}", id), CustomResults.Problem);
    }

    [EndpointSummary("Settle the sheet: write an adjustment for every counted line that disagrees")]
    private static async Task<IResult> CloseCount(int countId, CloseVaultCountCommand command, ISender sender)
    {
        if (countId != command.CountId)
            return Results.BadRequest("Route ID does not match command ID.");

        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Abandon the sheet — nothing is written")]
    private static async Task<IResult> CancelCount(int countId, ISender sender)
    {
        var result = await sender.Send(new CancelVaultCountCommand(countId));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
