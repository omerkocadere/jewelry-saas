using KuyumSmart.Application.Vaults.CancelEntry;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.Vaults.CreateVault;
using KuyumSmart.Application.Vaults.DeleteVault;
using KuyumSmart.Application.Vaults.GetMyVaults;
using KuyumSmart.Application.Vaults.GetVaultActors;
using KuyumSmart.Application.Vaults.GetVaultAssets;
using KuyumSmart.Application.Vaults.GetVaultOptions;
using KuyumSmart.Application.Vaults.GetVaults;
using KuyumSmart.Application.Vaults.GetVaultSummary;
using KuyumSmart.Application.Vaults.GetVaultTransactions;
using KuyumSmart.Application.Vaults.GetVaultUsers;
using KuyumSmart.Application.Vaults.RecordMovement;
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

        // The history screen's three reads share one scope — a vault, a store's drawers, or every drawer
        // this user may work — settled in the handler (VaultScope). A vault by id that is not theirs is
        // a 403, one that does not exist a 404; a store they work nothing in is an empty list.
        //
        // What the drawers have ever held, for the valuable picker. Zero-balance valuables are in it on
        // purpose — "nereye gitti" is what sends a jeweler to that screen, and the answer is usually
        // the row that emptied.
        counter
            .MapGet(GetVaultAssets, "assets")
            .Produces<IReadOnlyList<VaultAssetOptionDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Everyone who ever recorded a movement there, for the person picker — the ledger's own people,
        // so one who has left is still in it.
        counter
            .MapGet(GetVaultActors, "actors")
            .Produces<IReadOnlyList<VaultActorOptionDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // The history, a transaction at a time. Open to the counter like the drawer itself; what a
        // seller may read of each fiş is withheld in the handler.
        counter
            .MapGet(GetTransactions, "transactions")
            .Produces<PaginatedList<VaultTransactionDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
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

        // Taking back a hand-typed entry is open to whoever may type one — see CancelVaultEntryCommand.
        counter
            .MapPost(CancelEntry, "{vaultId:int}/transactions/{transactionId:int}/cancel")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // Already taken back, not a hand-typed entry, or the drawer has since spent what it put in.
            .ProducesProblem(StatusCodes.Status409Conflict);

        admin.MapGet(GetVaults, string.Empty).Produces<PaginatedList<VaultDto>>(StatusCodes.Status200OK);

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

        admin
            .MapDelete(DeleteVault, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // Something refers to it, or it is a store's own kasa, or it is a bank account.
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

    /// <summary>Every valuable the drawers have ever held, with what is in them now</summary>
    internal static async Task<IResult> GetVaultAssets([AsParameters] GetVaultAssetsQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Everyone who ever recorded a movement on the drawers</summary>
    internal static async Task<IResult> GetVaultActors([AsParameters] GetVaultActorsQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>The history of one vault, one store's drawers or every drawer this user may work, a transaction at a time</summary>
    internal static async Task<IResult> GetTransactions([AsParameters] GetVaultTransactionsQuery query, ISender sender)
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

        // The body is the transaction the history now lists. No Location: a transaction is read as a
        // row of its drawer's history, not at an address of its own.
        return result.Match(id => Results.Created((string?)null, id), CustomResults.Problem);
    }

    /// <summary>Cancel a hand-typed entry, reversing every line it wrote</summary>
    internal static async Task<IResult> CancelEntry(
        int vaultId,
        int transactionId,
        CancelVaultEntryCommand command,
        ISender sender
    )
    {
        var result = await sender.Send(command with { VaultId = vaultId, TransactionId = transactionId });
        return result.Match(Results.NoContent, CustomResults.Problem);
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

    /// <summary>Delete a drawer nothing refers to</summary>
    internal static async Task<IResult> DeleteVault(int id, ISender sender)
    {
        var result = await sender.Send(new DeleteVaultCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
