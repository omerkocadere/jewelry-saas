using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.Vaults.CreateVault;
using KuyumSmart.Application.Vaults.GetMyVaults;
using KuyumSmart.Application.Vaults.GetVaultAssets;
using KuyumSmart.Application.Vaults.GetVaultMovements;
using KuyumSmart.Application.Vaults.GetVaultPosition;
using KuyumSmart.Application.Vaults.GetVaultOptions;
using KuyumSmart.Application.Vaults.GetVaults;
using KuyumSmart.Application.Vaults.GetVaultSummary;
using KuyumSmart.Application.Vaults.GetVaultUsers;
using KuyumSmart.Application.Vaults.RecordMovement;
using KuyumSmart.Application.Vaults.ResetCostBasis;
using KuyumSmart.Application.Vaults.UpdateVault;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Drawers and what is in them.
/// </summary>
/// <remarks>
/// <b>None of these policies decides which drawer a caller reaches.</b> That is
/// <c>VaultAccess</c>, in the handler, from the <c>VaultUser</c> table — a user belongs to one store
/// at most and <c>store_id</c> carries a single value, so a many-to-many assignment cannot ride in a
/// claim. The policies here decide only which <i>kind</i> of operation is open to a role.
/// </remarks>
public sealed class Vaults : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // A seller works their own drawer — reading it and recording what goes in and out is the job.
        // Which drawer is theirs is settled in the handler, not here.
        var counter = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        // Opening a drawer, closing one, and deciding who may work it are the shop's own decisions.
        var admin = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        counter.MapGet(GetMyVaults, "mine").Produces<IReadOnlyList<VaultSummaryDto>>(StatusCodes.Status200OK);

        // Names only, for a picker. Not behind the admin policy: a seller starting a transfer has to
        // name the drawer at the other end, which is by definition one they are not assigned to.
        counter.MapGet(GetVaultOptions, "options").Produces<IReadOnlyList<VaultOptionDto>>(StatusCodes.Status200OK);

        counter
            .MapGet(GetVaultSummary, "{vaultId:int}")
            .Produces<VaultSummaryDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // What this drawer has ever held, for the history screen's picker. Zero-balance valuables are
        // in it on purpose — "nereye gitti" is what sends a jeweler to that screen, and the answer is
        // usually the row that emptied.
        counter
            .MapGet(GetVaultAssets, "{vaultId:int}/assets")
            .Produces<IReadOnlyList<VaultAssetOptionDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        counter
            .MapGet(GetMovements, "{vaultId:int}/movements")
            .Produces<PaginatedList<VaultMovementDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        counter
            .MapPost(RecordMovement, "{vaultId:int}/movements")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // Not enough in the drawer, or another seller moved it first. Both are retryable states,
            // not bad requests.
            .ProducesProblem(StatusCodes.Status409Conflict);

        admin.MapGet(GetVaults, string.Empty).Produces<PaginatedList<VaultDto>>(StatusCodes.Status200OK);

        // The shop's position, across every drawer — cost belongs to the tenant, not to a çekmece.
        // Admin-only for the same reason ProfitMargin is: what the shop paid is its own margin seen
        // from the other end.
        admin.MapGet(GetPosition, "position").Produces<VaultPositionDto>(StatusCodes.Status200OK);

        admin
            .MapPost(ResetCostBasis, "position/cost-basis")
            .Produces<VaultCostResetDto>(StatusCodes.Status200OK)
            // Nothing held to give a cost to. A state conflict, not a bad request: the same figure
            // is accepted the moment any of the valuable is in a drawer.
            .ProducesProblem(StatusCodes.Status409Conflict);

        admin
            .MapGet(GetVaultUsers, "{vaultId:int}/users")
            .Produces<IReadOnlyList<VaultUserDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        admin
            .MapPost(CreateVault, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        admin
            .MapPut(UpdateVault, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>Every drawer this user may work, with what is in each</summary>
    internal static async Task<IResult> GetMyVaults(ISender sender)
    {
        var result = await sender.Send(new GetMyVaultsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Every open drawer this user could address, names only</summary>
    internal static async Task<IResult> GetVaultOptions(ISender sender)
    {
        var result = await sender.Send(new GetVaultOptionsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>One drawer and its contents</summary>
    internal static async Task<IResult> GetVaultSummary(int vaultId, ISender sender)
    {
        var result = await sender.Send(new GetVaultSummaryQuery(vaultId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Every valuable this drawer has ever held, with what is in it now</summary>
    internal static async Task<IResult> GetVaultAssets(int vaultId, ISender sender)
    {
        var result = await sender.Send(new GetVaultAssetsQuery(vaultId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>One drawer's movement history</summary>
    internal static async Task<IResult> GetMovements([AsParameters] GetVaultMovementsQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Record an opening balance, deposit, withdrawal or expense</summary>
    internal static async Task<IResult> RecordMovement(
        int vaultId,
        RecordVaultMovementCommand command,
        ISender sender
    )
    {
        var result = await sender.Send(command with { VaultId = vaultId });

        return result.Match(
            id => Results.Created($"/api/Vaults/{vaultId}/movements/{id}", id),
            CustomResults.Problem
        );
    }

    /// <summary>What every drawer holds, what it cost, and what it is worth today</summary>
    internal static async Task<IResult> GetPosition(ISender sender)
    {
        var result = await sender.Send(new GetVaultPositionQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Declare what one valuable is held at, booking the difference as earned</summary>
    internal static async Task<IResult> ResetCostBasis(ResetVaultCostBasisCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Every drawer in the tenant</summary>
    internal static async Task<IResult> GetVaults([AsParameters] GetVaultsQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Who is assigned to a drawer</summary>
    internal static async Task<IResult> GetVaultUsers(int vaultId, ISender sender)
    {
        var result = await sender.Send(new GetVaultUsersQuery(vaultId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Open a drawer</summary>
    internal static async Task<IResult> CreateVault(CreateVaultCommand command, ISender sender)
    {
        var result = await sender.Send(command);

        return result.Match(id => Results.Created($"/api/Vaults/{id}", id), CustomResults.Problem);
    }

    /// <summary>Rename, move, close or reassign a drawer</summary>
    internal static async Task<IResult> UpdateVault(int id, UpdateVaultCommand command, ISender sender)
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
