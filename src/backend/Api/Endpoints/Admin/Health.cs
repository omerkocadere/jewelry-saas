using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Admin.Health;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// Health check endpoint for system monitoring.
/// Only accessible to SuperAdmin users.
/// </summary>
public class Health : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        // Apply SuperAdmin authorization
        groupBuilder
            .WithDescription("Health check endpoints for system monitoring.")
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapGet(GetHealth)
            .WithName("GetHealth")
            .WithSummary("Get system health status")
            .WithDescription(
                "Returns health status including database connectivity and exchange rate provider status. Only accessible to SuperAdmin users."
            )
            .Produces<HealthDto>(200)
            .Produces<HealthDto>(503)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> GetHealth(ISender sender)
    {
        var result = await sender.Send(new GetHealthQuery());

        return result.Match(
            onSuccess: response =>
            {
                // Return 503 Service Unavailable if system is degraded
                return response.Status == "Healthy" ? Results.Ok(response) : Results.Json(response, statusCode: 503);
            },
            onFailure: CustomResults.Problem
        );
    }
}
