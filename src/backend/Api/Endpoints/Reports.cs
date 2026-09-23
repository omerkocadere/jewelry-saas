using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetProfitReport;
using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Application.Reports.GetTenantReport;

namespace KuyumSmart.Api.Endpoints;

public class Reports : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetTenantReport)
            .Produces<TenantReportDto>(200)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapGet(GetSalesReport, "sales")
            .Produces<SalesReportDto>(200)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapGet(GetProfitReport, "profit")
            .Produces<ProfitReportDto>(200)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);
    }

    /// <summary>Get tenant report dashboard statistics</summary>
    /// <remarks>
    /// Returns aggregated product statistics by purity, category, and store. Optionally filter by StoreId. Requires
    /// TenantAdmin or SuperAdmin role.
    /// </remarks>
    /// <returns>Report dashboard data with distributions by purity, category, and store.</returns>
    internal static async Task<IResult> GetTenantReport([AsParameters] GetTenantReportQuery query, IMediator mediator)
    {
        var result = await mediator.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get tenant sales analytics</summary>
    /// <remarks>
    /// Returns a 24-month sales trend plus month-by-dimension breakdowns for purity, category, store and seller. The
    /// last 12 months are meant to be plotted and the 12 before them exist for the year-over-year comparison.
    /// Optionally filter by StoreId. Requires TenantAdmin or SuperAdmin role.
    /// </remarks>
    /// <returns>A 24-month trend plus month-by-dimension sales breakdowns.</returns>
    internal static async Task<IResult> GetSalesReport([AsParameters] GetSalesReportQuery query, IMediator mediator)
    {
        var result = await mediator.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get the period's transaction profit, per unit</summary>
    /// <remarks>
    /// Returns what completed sale documents earned over a period - each document's has in less its has out - summed
    /// per unit (fine gold, fine silver, or a fixed-cost piece's own currency) and never across units: totals with the
    /// number of documents whose profit could not be computed, and breakdowns by day, seller and store. From/To default
    /// to today. Optionally filter by VaultId - a drawer belongs to exactly one store, so it narrows further than a
    /// store filter would. Requires TenantAdmin or SuperAdmin role.
    /// </remarks>
    /// <returns>Period totals plus breakdowns by day, seller and store, each per unit.</returns>
    internal static async Task<IResult> GetProfitReport(
        [AsParameters] GetProfitReportQuery query,
        IMediator mediator,
        TimeProvider timeProvider
    )
    {
        // Resolved here rather than in the handler: the caching behaviour builds its key from the
        // request it is handed, and "no dates" is not a day. See GetProfitReportQuery.ForDay.
        var result = await mediator.Send(query.ForDay(timeProvider.GetUtcToday()));
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
