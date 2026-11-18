using KuyumSmart.Application.OrderTracking.Reports;
using KuyumSmart.Application.OrderTracking.Reports.GetOrderTrackingReport;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Sipariş Takip's report — the owner's: how the orders came, went and what they were made of. Route prefix:
/// /api/order-tracking/reports
/// </summary>
public class OrderTrackingReports : IEndpointGroup
{
    public static TenantModules RequiredModule => TenantModules.OrderTracking;

    public static string? RoutePrefix => "/api/order-tracking/reports";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // Not kept in the browser's cache: it names the tenant's customers, and the counter's phone is shared.
        groupBuilder.AddEndpointFilter<NoStoreEndpointFilter>();

        // The owner's, like the counter's reports: it shows the tenant's turnover.
        var owner = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        owner
            .MapGet(GetOrderTrackingReport, string.Empty)
            .Produces<OrderTrackingReportDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem();
    }

    /// <summary>The order panel's report for a period.</summary>
    /// <remarks>
    /// A preset ends today in the tenant's days; Custom takes From and To, at most 400 days apart. Today's figures,
    /// the records and the weekly days to the carrier read every stored order, whatever the period.
    /// </remarks>
    internal static async Task<IResult> GetOrderTrackingReport(
        ISender sender,
        ReportPeriod period,
        DateOnly? from = null,
        DateOnly? to = null
    )
    {
        var result = await sender.Send(new GetOrderTrackingReportQuery(period, from, to));
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
