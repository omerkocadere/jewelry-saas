using KuyumSmart.Application.VaultTransfers.Cancel;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Application.VaultTransfers.Create;
using KuyumSmart.Application.VaultTransfers.GetDetail;
using KuyumSmart.Application.VaultTransfers.GetList;
using KuyumSmart.Application.VaultTransfers.Review;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Value moving between the shop's own drawers.
/// </summary>
/// <remarks>
/// <b>The policy here does not decide which drawer a caller reaches</b> — that is <c>VaultAccess</c>,
/// in the handler, from the <c>VaultUser</c> table. Nor does it decide who may <i>start</i> a transfer:
/// that is the tenant's <c>VaultTransferApprovalMode</c>, a setting rather than a route, so it is
/// enforced in the handler too. A policy compiled into the route would apply the strictest shop's rule
/// to every shop.
/// </remarks>
public sealed class VaultTransfers : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var group = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        group.MapGet(GetTransfers, string.Empty).Produces<PaginatedList<VaultTransferDto>>(StatusCodes.Status200OK);

        group
            .MapGet(GetTransfer, "{transferId:int}")
            .Produces<VaultTransferDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPost(CreateTransfer, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // Not enough in the source drawer, or another seller moved it first.
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPost(ReviewTransfer, "{transferId:int}/review")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPost(CancelTransfer, "{transferId:int}/cancel")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    [EndpointSummary("Transfers touching the drawers this user may work")]
    private static async Task<IResult> GetTransfers([AsParameters] GetVaultTransfersQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("One transfer and every line on it")]
    private static async Task<IResult> GetTransfer(int transferId, ISender sender)
    {
        var result = await sender.Send(new GetVaultTransferQuery(transferId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Move value from one drawer to another")]
    private static async Task<IResult> CreateTransfer(CreateVaultTransferCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/VaultTransfers/{id}", id), CustomResults.Problem);
    }

    [EndpointSummary("Accept a pending transfer, or refuse it and send the value back")]
    private static async Task<IResult> ReviewTransfer(
        int transferId,
        ReviewVaultTransferCommand command,
        ISender sender
    )
    {
        if (transferId != command.TransferId)
            return Results.BadRequest("Route ID does not match command ID.");

        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Take back a pending transfer you started")]
    private static async Task<IResult> CancelTransfer(
        int transferId,
        CancelVaultTransferCommand command,
        ISender sender
    )
    {
        if (transferId != command.TransferId)
            return Results.BadRequest("Route ID does not match command ID.");

        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
