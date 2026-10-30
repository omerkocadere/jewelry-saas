using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Application.Tenants.Create;
using KuyumSmart.Application.Tenants.Delete;
using KuyumSmart.Application.Tenants.GetAll;
using KuyumSmart.Application.Tenants.Search;
using KuyumSmart.Application.Tenants.SetCompliance;
using KuyumSmart.Application.Tenants.SetVip;
using KuyumSmart.Application.Tenants.Update;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// Admin endpoints for tenant management (SuperAdmin only).
/// </summary>
public class Tenants : IEndpointGroup
{
    /// <summary>The platform's own screens: a platform admin has no tenant and no plan.</summary>
    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder.MapGet(GetAllTenants).Produces<PaginatedList<TenantDto>>(StatusCodes.Status200OK);

        groupBuilder.MapGet(SearchTenants, "search").Produces<List<TenantSearchDto>>(StatusCodes.Status200OK);

        groupBuilder
            .MapPost(CreateTenant)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        groupBuilder
            .MapPut(UpdateTenant, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        groupBuilder
            .MapDelete(DeleteTenant, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        groupBuilder
            .MapPut(SetTenantVip, "{id:int}/vip")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        groupBuilder
            .MapPut(SetTenantCompliance, "{id:int}/compliance")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>Get all tenants with pagination and filtering</summary>
    /// <remarks>Retrieves tenants with pagination, filtering, and sorting. SuperAdmin only.</remarks>
    internal static async Task<IResult> GetAllTenants(ISender sender, [AsParameters] GetAllTenantsQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Search tenants by name</summary>
    /// <remarks>Lightweight tenant search for autocomplete. Returns id and name only. SuperAdmin only.</remarks>
    internal static async Task<IResult> SearchTenants(ISender sender, [AsParameters] SearchTenantsQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Create a new tenant</summary>
    /// <remarks>
    /// Provisions a new tenant with its settings, initial admin user, first store, and a subscription (trial or paid)
    /// in one atomic operation. SuperAdmin only.
    /// </remarks>
    internal static async Task<IResult> CreateTenant(ISender sender, CreateTenantCommand command)
    {
        var result = await sender.Send(command);
        // 201 with the new tenant id in the body; no Location header — this group exposes no
        // GET /api/Tenants/{id} to point at, so a per-item Location would 404.
        return result.Match(id => Results.Created((string?)null, id), CustomResults.Problem);
    }

    /// <summary>Update tenant</summary>
    /// <remarks>Updates an existing tenant. SuperAdmin only.</remarks>
    internal static async Task<IResult> UpdateTenant(ISender sender, int id, UpdateTenantCommand command)
    {
        // Ensure route ID matches command ID (override command ID with route ID)
        var commandWithId = command with
        {
            Id = id,
        };
        var result = await sender.Send(commandWithId);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Delete tenant</summary>
    /// <remarks>Soft-deletes a tenant and all related data (users, stores, products). SuperAdmin only.</remarks>
    internal static async Task<IResult> DeleteTenant(ISender sender, int id)
    {
        var result = await sender.Send(new DeleteTenantCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Set tenant VIP status</summary>
    /// <remarks>
    /// Grants or revokes VIP status for a tenant. VIP tenants bypass all subscription enforcement and receive full
    /// access regardless of their subscription state. SuperAdmin only.
    /// </remarks>
    internal static async Task<IResult> SetTenantVip(ISender sender, int id, [FromBody] SetTenantVipCommand command)
    {
        var result = await sender.Send(command with { TenantId = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Turn MASAK enforcement on or off for a tenant</summary>
    /// <remarks>
    /// Off, the tenant's sales and account entries no longer ask for identification at the threshold and its cards are
    /// no longer screened against the freeze list. The legal obligations stay the tenant's. SuperAdmin only.
    /// </remarks>
    internal static async Task<IResult> SetTenantCompliance(
        ISender sender,
        int id,
        [FromBody] SetTenantComplianceCommand command
    )
    {
        var result = await sender.Send(command with { TenantId = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
