using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetInvoicePulse;
using KuyumSmart.Application.Reports.GetProfitReport;
using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Application.Reports.GetSoldItems;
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
            .MapGet(GetSoldItems, "sold-items")
            .Produces<PaginatedList<SoldItemDto>>(200)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapGet(GetProfitReport, "profit")
            .Produces<ProfitReportDto>(200)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapGet(GetInvoicePulse, "invoices")
            .Produces<InvoicePulseDto>(200)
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
    /// Returns a 24-month sales trend plus month-by-dimension breakdowns for purity, category, store and seller. A sale
    /// is a goods line of a completed sale document - a barcoded piece off the shelf or a valuable out of the drawer
    /// such as a coin, bullion or scrap - so every figure counts both. The last 12 months are meant to be plotted and
    /// the 12 before them exist for the year-over-year comparison.
    /// Optionally filter by StoreId. Optionally read as of a past day with AsOf: every window then ends on that
    /// day and nothing sold after it is counted; today or a future day reads the report live. Requires
    /// TenantAdmin or SuperAdmin role.
    /// </remarks>
    /// <returns>A 24-month trend plus month-by-dimension sales breakdowns.</returns>
    internal static async Task<IResult> GetSalesReport([AsParameters] GetSalesReportQuery query, IMediator mediator)
    {
        var result = await mediator.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>List what sold over a period, line by line</summary>
    /// <remarks>
    /// Returns the goods lines of the completed sale documents in a period - a barcoded piece off the shelf or a
    /// valuable out of the drawer such as a coin, bullion or scrap - newest first, paged and sorted by the server. These
    /// are exactly the sales the sales analytics counts; a line is one row whatever it holds, so two coins rung up
    /// together are one row of two pieces. From and To are UTC calendar dates, both inclusive, and default to today.
    /// Optionally filter by StoreId. Requires TenantAdmin or SuperAdmin role.
    /// </remarks>
    /// <returns>A page of sold lines.</returns>
    internal static async Task<IResult> GetSoldItems([AsParameters] GetSoldItemsQuery query, IMediator mediator)
    {
        var result = await mediator.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get the period's transaction profit, per unit</summary>
    /// <remarks>
    /// Returns what completed sale documents earned over a period - each document's has in less its has out - summed
    /// per unit (fine gold, fine silver, or a fixed-cost piece's own currency) and never across units: totals with the
    /// number of documents whose profit could not be computed, and breakdowns by seller and store. From/To default
    /// to today. Optionally filter by VaultId - a drawer belongs to exactly one store, so it narrows further than a
    /// store filter would - or by StoreId, for a reader narrowed to a branch rather than a drawer. Requires
    /// TenantAdmin or SuperAdmin role.
    /// </remarks>
    /// <returns>Period totals plus breakdowns by seller and store, each per unit.</returns>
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

    /// <summary>Get the invoices issued today, this week and this month</summary>
    /// <remarks>
    /// Returns how many invoices the tenant issued and what they came to (VAT included) over the same three periods the
    /// sales analytics cuts, with the invoicing mode they were issued in. Only issued invoices are counted - one still
    /// on its way, a refused one and one that could not be made are not. Optionally filter by StoreId, which keeps a
    /// store's counter invoices and leaves online orders out. Optionally count as of a past day with AsOf, read
    /// exactly as the sales analytics reads it. Requires TenantAdmin or SuperAdmin role.
    /// </remarks>
    /// <returns>Issued invoice count and total for today, this week and this month.</returns>
    internal static async Task<IResult> GetInvoicePulse([AsParameters] GetInvoicePulseQuery query, IMediator mediator)
    {
        var result = await mediator.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
