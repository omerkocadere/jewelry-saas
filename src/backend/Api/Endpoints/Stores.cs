using KuyumSmart.Application.Stores.Common;
using KuyumSmart.Application.Stores.CreateStore;
using KuyumSmart.Application.Stores.DeleteStore;
using KuyumSmart.Application.Stores.GetStoreById;
using KuyumSmart.Application.Stores.GetStores;
using KuyumSmart.Application.Stores.UpdateStore;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Endpoints;

public class Stores : IEndpointGroup
{
    /// <summary>
    /// Reading the branches is the account's: every plan assigns users to one, and a store keeper or a seller cannot be
    /// created without it. Managing them is the counter's — see <see cref="Map"/>.
    /// </summary>
    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var reads = groupBuilder.MapGroup(string.Empty).RequireAuthorization();

        // A branch holds stock and opens a kasa, so adding, renaming or closing one is the counter's work. A tenant
        // that bought only the online orders keeps the branch it was opened with and has no counter to put another on.
        var writes = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy)
            .AddEndpointFilter(new ModuleGateEndpointFilter(TenantModules.Core));

        reads.MapGet(GetStores, string.Empty).Produces<List<StoreDto>>(200);
        reads.MapGet(GetStoreById, "{id:int}").Produces<StoreDto>(200).ProducesProblem(StatusCodes.Status404NotFound);

        writes.MapPost(CreateStore, string.Empty).Produces<int>(201).ProducesProblem(StatusCodes.Status409Conflict);
        writes
            .MapPut(UpdateStore, "{id:int}")
            .Produces(204)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        writes
            .MapDelete(DeleteStore, "{id:int}")
            .Produces(204)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>Get stores for current tenant</summary>
    internal static async Task<IResult> GetStores(ISender sender)
    {
        var result = await sender.Send(new GetStoresQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get store details by ID</summary>
    internal static async Task<IResult> GetStoreById(int id, ISender sender)
    {
        var result = await sender.Send(new GetStoreByIdQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Create a new store</summary>
    internal static async Task<IResult> CreateStore(CreateStoreCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/stores/{id}", id), CustomResults.Problem);
    }

    /// <summary>Update an existing store</summary>
    internal static async Task<IResult> UpdateStore(int id, UpdateStoreCommand command, ISender sender)
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Delete a store (soft delete)</summary>
    internal static async Task<IResult> DeleteStore(int id, ISender sender)
    {
        var result = await sender.Send(new DeleteStoreCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
