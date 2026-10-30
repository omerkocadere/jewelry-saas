using KuyumSmart.Application.Admin.Dashboard;
using KuyumSmart.Application.Platform.Dashboard;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// SuperAdmin dashboard endpoint.
/// </summary>
public class Dashboard : IEndpointGroup
{
    /// <summary>The platform's own screens: a platform admin has no tenant and no plan.</summary>
    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder.MapGet(GetDashboardStatistics).Produces<DashboardStatisticsDto>(200);
    }

    /// <summary>Get dashboard statistics</summary>
    internal static async Task<IResult> GetDashboardStatistics(ISender sender)
    {
        var result = await sender.Send(new GetDashboardStatisticsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
