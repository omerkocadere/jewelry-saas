using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Admin.Dashboard;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// SuperAdmin dashboard endpoint.
/// </summary>
public class Dashboard : EndpointGroupBase
{
    public override string GroupName => "admin/dashboard";

    public override void Map(RouteGroupBuilder groupBuilder)
    {
        // Apply SuperAdmin authorization
        groupBuilder.RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapGet(GetDashboardStatistics)
            .WithName("GetDashboardStatistics")
            .WithSummary("Get dashboard statistics")
            .WithDescription(
                "Retrieves comprehensive statistics for the SuperAdmin dashboard including tenant, user, store counts and growth charts."
            )
            .Produces<DashboardStatisticsDto>(200);
    }

    private static async Task<IResult> GetDashboardStatistics(ISender sender)
    {
        var result = await sender.Send(new GetDashboardStatisticsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
