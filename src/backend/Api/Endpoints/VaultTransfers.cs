using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.VaultTransfers.Cancel;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Application.VaultTransfers.Create;
using KuyumSmart.Application.VaultTransfers.GetDetail;
using KuyumSmart.Application.VaultTransfers.GetList;
using KuyumSmart.Application.VaultTransfers.GetVaults;
using KuyumSmart.Application.VaultTransfers.Review;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Value moving between the tenant's drawers and accounts, in one store or across stores.
/// </summary>
/// <remarks>
/// <b>The policy here does not decide which drawer a caller reaches</b> — that is <c>VaultAccess</c>,
/// in the handler, from the <c>VaultUser</c> table. Whoever works the source may start a transfer and
/// whoever works the target (or an admin) accepts it, so both are enforced in the handlers: a policy
/// compiled into the route cannot know which drawer a request names.
/// </remarks>
public sealed class VaultTransfers : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var group = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        group.MapGet(GetTransfers, string.Empty).Produces<PaginatedList<VaultTransferDto>>(StatusCodes.Status200OK);

        group.MapGet(GetTransferVaults, "vaults").Produces<IReadOnlyList<VaultOptionDto>>(StatusCodes.Status200OK);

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

    /// <summary>Transfers touching the drawers this user may work</summary>
    /// <remarks>Each says what this user may do with it now: accept or refuse it (canReview), take it back (canCancel).</remarks>
    internal static async Task<IResult> GetTransfers([AsParameters] GetVaultTransfersQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Every drawer and account a transfer may name, as either end</summary>
    internal static async Task<IResult> GetTransferVaults(ISender sender)
    {
        var result = await sender.Send(new GetTransferVaultsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>One transfer and every line on it</summary>
    /// <remarks>Says what this user may do with it now, by the rules the review and the cancel refuse on.</remarks>
    internal static async Task<IResult> GetTransfer(int transferId, ISender sender)
    {
        var result = await sender.Send(new GetVaultTransferQuery(transferId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Move value from one drawer to another</summary>
    internal static async Task<IResult> CreateTransfer(CreateVaultTransferCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/VaultTransfers/{id}", id), CustomResults.Problem);
    }

    /// <summary>Accept a pending transfer, or refuse it and send the value back</summary>
    internal static async Task<IResult> ReviewTransfer(
        int transferId,
        ReviewVaultTransferCommand command,
        ISender sender
    )
    {
        var result = await sender.Send(command with { TransferId = transferId });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Take back a pending transfer you started</summary>
    internal static async Task<IResult> CancelTransfer(
        int transferId,
        CancelVaultTransferCommand command,
        ISender sender
    )
    {
        var result = await sender.Send(command with { TransferId = transferId });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
