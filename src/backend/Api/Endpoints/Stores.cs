using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Application.Stores.Common;
using KuyumSmart.Application.Stores.CreateStore;
using KuyumSmart.Application.Stores.DeleteStore;
using KuyumSmart.Application.Stores.GetStoreById;
using KuyumSmart.Application.Stores.GetStores;
using KuyumSmart.Application.Stores.UpdateStore;

namespace KuyumSmart.Api.Endpoints;

public class Stores : IEndpointGroup
{
    /// <summary>A shop's branches are its structure, not the counter: every plan assigns users to one.</summary>
    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var reads = groupBuilder.MapGroup(string.Empty).RequireAuthorization();
        var writes = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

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
