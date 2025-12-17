using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Application.Tenants.Create;
using KuyumSmart.Application.Tenants.Delete;
using KuyumSmart.Application.Tenants.GetAll;
using KuyumSmart.Application.Tenants.GetById;
using KuyumSmart.Application.Tenants.ToggleStatus;
using KuyumSmart.Application.Tenants.Update;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// Admin endpoints for tenant management (SuperAdmin only).
/// </summary>
public class Tenants : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        // Apply SuperAdmin authorization to all endpoints in this group
        groupBuilder.RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapGet(GetAllTenants)
            .WithName("GetAllTenants")
            .WithSummary("Get all tenants with pagination and filtering")
            .WithDescription("Retrieves tenants with pagination, filtering, and sorting. SuperAdmin only.")
            .Produces<PaginatedList<TenantDto>>(200);

        groupBuilder
            .MapGet(GetTenantById, "{id:int}")
            .WithName("GetTenantById")
            .WithSummary("Get tenant by ID")
            .WithDescription("Retrieves a specific tenant by ID. SuperAdmin only.")
            .Produces<TenantDto>(200)
            .Produces<ProblemDetails>(404);

        groupBuilder
            .MapPost(CreateTenant)
            .WithName("CreateTenant")
            .WithSummary("Create a new tenant")
            .WithDescription("Creates a new tenant in the system. SuperAdmin only.")
            .Produces<int>(201)
            .Produces<ProblemDetails>(400)
            .Produces<ProblemDetails>(409);

        groupBuilder
            .MapPut(UpdateTenant, "{id:int}")
            .WithName("UpdateTenant")
            .WithSummary("Update tenant")
            .WithDescription("Updates an existing tenant. SuperAdmin only.")
            .Produces(204)
            .Produces<ProblemDetails>(400)
            .Produces<ProblemDetails>(404);

        groupBuilder
            .MapPut(ToggleTenantStatus, "{id:int}/status")
            .WithName("ToggleTenantStatus")
            .WithSummary("Activate or deactivate tenant")
            .WithDescription("Toggles the active status of a tenant. SuperAdmin only.")
            .Produces(204)
            .Produces<ProblemDetails>(404);

        groupBuilder
            .MapDelete(DeleteTenant, "{id:int}")
            .WithName("DeleteTenant")
            .WithSummary("Delete tenant")
            .WithDescription("Soft-deletes a tenant and all related data (users, stores, products). SuperAdmin only.")
            .Produces(204)
            .Produces<ProblemDetails>(404);
    }

    private static async Task<IResult> GetAllTenants(ISender sender, [AsParameters] GetAllTenantsQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> GetTenantById(ISender sender, int id)
    {
        var result = await sender.Send(new GetTenantByIdQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> CreateTenant(ISender sender, CreateTenantCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/platform/tenants/{id}", id), CustomResults.Problem);
    }

    private static async Task<IResult> UpdateTenant(ISender sender, int id, UpdateTenantCommand command)
    {
        // Ensure route ID matches command ID (override command ID with route ID)
        var commandWithId = command with
        {
            Id = id,
        };
        var result = await sender.Send(commandWithId);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    private static async Task<IResult> ToggleTenantStatus(ISender sender, int id, ToggleTenantStatusCommand command)
    {
        // Ensure route ID matches command ID
        var commandWithId = command with
        {
            Id = id,
        };
        var result = await sender.Send(commandWithId);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    private static async Task<IResult> DeleteTenant(ISender sender, int id)
    {
        var result = await sender.Send(new DeleteTenantCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
