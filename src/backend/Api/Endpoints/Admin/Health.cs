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
                "Returns health status including database connectivity and exchange rate provider status. "
                    + "Returns 200 OK when system is healthy or degraded (with warning details), "
                    + "or 503 Service Unavailable when unhealthy (critical failure). "
                    + "Only accessible to SuperAdmin users."
            )
            .Produces<HealthDto>(StatusCodes.Status200OK)
            .Produces<HealthDto>(StatusCodes.Status503ServiceUnavailable)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> GetHealth(ISender sender)
    {
        var result = await sender.Send(new GetHealthQuery());

        return result.Match(
            onSuccess: response =>
            {
                // Degraded: System is operational but suboptimal (200 OK)
                // Unhealthy: System is unavailable or critical failure (503 Service Unavailable)
                return response.Status == HealthStatus.Unhealthy
                    ? Results.Json(response, statusCode: 503)
                    : Results.Ok(response);
            },
            onFailure: CustomResults.Problem
        );
    }
}
