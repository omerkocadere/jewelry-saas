using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetTenantReport;

namespace KuyumSmart.Api.Endpoints;

public class Reports : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetTenantReport)
            .WithSummary("Get tenant report dashboard statistics")
            .WithDescription(
                "Returns aggregated product statistics by purity, category, and store. "
                    + "Optionally filter by StoreId. Requires TenantAdmin or SuperAdmin role."
            )
            .Produces<TenantReportDto>(200)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);
    }

    /// <summary>
    /// Retrieves tenant report dashboard statistics.
    /// </summary>
    /// <param name="query">Query parameters including optional StoreId filter.</param>
    /// <param name="mediator">Mediator instance.</param>
    /// <returns>Report dashboard data with distributions by purity, category, and store.</returns>
    static async Task<IResult> GetTenantReport([AsParameters] GetTenantReportQuery query, IMediator mediator)
    {
        var result = await mediator.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
