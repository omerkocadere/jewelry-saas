using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Application.Tenants.Create;
using KuyumSmart.Application.Tenants.Delete;
using KuyumSmart.Application.Tenants.GetAll;
using KuyumSmart.Application.Tenants.Search;
using KuyumSmart.Application.Tenants.SetVip;
using KuyumSmart.Application.Tenants.Update;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// Admin endpoints for tenant management (SuperAdmin only).
/// </summary>
public class Tenants : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // Apply SuperAdmin authorization to all endpoints in this group
        groupBuilder.RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapGet(GetAllTenants)
            .WithSummary("Get all tenants with pagination and filtering")
            .WithDescription("Retrieves tenants with pagination, filtering, and sorting. SuperAdmin only.")
            .Produces<PaginatedList<TenantDto>>(StatusCodes.Status200OK);

        groupBuilder
            .MapGet(SearchTenants, "search")
            .WithSummary("Search tenants by name")
            .WithDescription("Lightweight tenant search for autocomplete. Returns id and name only. SuperAdmin only.")
            .Produces<List<TenantSearchDto>>(StatusCodes.Status200OK);

        groupBuilder
            .MapPost(CreateTenant)
            .WithSummary("Create a new tenant")
            .WithDescription(
                "Provisions a new tenant with its settings, initial admin user, first store, and a subscription "
                    + "(trial or paid) in one atomic operation. SuperAdmin only."
            )
            .Produces<int>(StatusCodes.Status201Created)
            .Produces<ProblemDetails>(StatusCodes.Status404NotFound)
            .Produces<ProblemDetails>(StatusCodes.Status409Conflict);

        groupBuilder
            .MapPut(UpdateTenant, "{id:int}")
            .WithSummary("Update tenant")
            .WithDescription("Updates an existing tenant. SuperAdmin only.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ProblemDetails>(StatusCodes.Status404NotFound);

        groupBuilder
            .MapDelete(DeleteTenant, "{id:int}")
            .WithSummary("Delete tenant")
            .WithDescription("Soft-deletes a tenant and all related data (users, stores, products). SuperAdmin only.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ProblemDetails>(StatusCodes.Status404NotFound);

        groupBuilder
            .MapPut(SetTenantVip, "{id:int}/vip")
            .WithSummary("Set tenant VIP status")
            .WithDescription(
                "Grants or revokes VIP status for a tenant. VIP tenants bypass all subscription enforcement "
                    + "and receive full access regardless of their subscription state. SuperAdmin only."
            )
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ProblemDetails>(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> GetAllTenants(ISender sender, [AsParameters] GetAllTenantsQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> SearchTenants(ISender sender, [AsParameters] SearchTenantsQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> CreateTenant(ISender sender, CreateTenantCommand command)
    {
        var result = await sender.Send(command);
        // 201 with the new tenant id in the body; no Location header — this group exposes no
        // GET /api/Tenants/{id} to point at, so a per-item Location would 404.
        return result.Match(id => Results.Created((string?)null, id), CustomResults.Problem);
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

    private static async Task<IResult> DeleteTenant(ISender sender, int id)
    {
        var result = await sender.Send(new DeleteTenantCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    private static async Task<IResult> SetTenantVip(ISender sender, int id, [FromBody] SetTenantVipCommand command)
    {
        var result = await sender.Send(command with { TenantId = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
