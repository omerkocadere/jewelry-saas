using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Stores.Common;
using KuyumSmart.Application.Stores.CreateStore;
using KuyumSmart.Application.Stores.DeleteStore;
using KuyumSmart.Application.Stores.GetStoreById;
using KuyumSmart.Application.Stores.GetStores;
using KuyumSmart.Application.Stores.UpdateStore;

namespace KuyumSmart.Api.Endpoints;

public class Stores : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetStores, "stores")
            .WithName("GetStores")
            .WithSummary("Get stores for current tenant")
            .Produces<List<StoreDto>>(200)
            .RequireAuthorization();

        groupBuilder
            .MapGet(GetStoreById, "stores/{id:int}")
            .WithSummary("Get store details by ID")
            .Produces<StoreDto>(200)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization();

        groupBuilder
            .MapPost(CreateStore, "stores")
            .WithSummary("Create a new store")
            .Produces<int>(201)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UpdateStore, "stores/{id:int}")
            .WithSummary("Update an existing store")
            .Produces(204)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapDelete(DeleteStore, "stores/{id:int}")
            .WithSummary("Delete a store (soft delete)")
            .Produces(204)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);
    }

    private static async Task<IResult> GetStores(ISender sender)
    {
        var result = await sender.Send(new GetStoresQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> GetStoreById(int id, ISender sender)
    {
        var result = await sender.Send(new GetStoreByIdQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> CreateStore(CreateStoreCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/stores/{id}", id), CustomResults.Problem);
    }

    private static async Task<IResult> UpdateStore(int id, UpdateStoreCommand command, ISender sender)
    {
        // Ensure ID from route matches command
        if (id != command.Id)
        {
            return Results.BadRequest("Route ID does not match command ID.");
        }

        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    private static async Task<IResult> DeleteStore(int id, ISender sender)
    {
        var result = await sender.Send(new DeleteStoreCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
