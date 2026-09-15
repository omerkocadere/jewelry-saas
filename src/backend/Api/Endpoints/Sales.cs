using KuyumSmart.Application.Sales.CancelSale;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Application.Sales.Export;
using KuyumSmart.Application.Sales.GetSaleById;
using KuyumSmart.Application.Sales.GetSales;
using KuyumSmart.Application.Sales.GetSalesSummary;
using KuyumSmart.Application.Sales.GetVaultRailTakings;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Counter documents — what the customer took away, what they handed over, and what is left between.
/// </summary>
/// <remarks>
/// <para><b>Every seller may write one.</b> Ringing up a sale is the job, and the shop's own
/// authorisation is which drawer the document may move: <c>VaultAccess</c>, in the handler, off the
/// <c>VaultUser</c> table. The policy here only says a tenant role is required.</para>
///
/// <para>Cancelling is <c>CanManageStore</c>: it reverses drawer movements and a customer's debt, and
/// a seller who mistyped a fiş asks someone rather than un-writing it themselves.</para>
/// </remarks>
public sealed class Sales : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var counter = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        var supervisor = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.CanManageStorePolicy);

        counter.MapGet(GetSales, string.Empty).Produces<PaginatedList<SaleDocumentListItemDto>>(StatusCodes.Status200OK);

        counter.MapGet(GetSummary, "summary").Produces<SalesSummaryDto>(StatusCodes.Status200OK);

        // One answer for the whole drawer list, which is the point of it: the same question asked per
        // card was one request each, and each of those ran three aggregates.
        counter
            .MapGet(GetVaultRailTakings, "rail-takings")
            .Produces<IReadOnlyList<VaultRailTakingsDto>>(StatusCodes.Status200OK);

        // Same policy as the list, and the same drawer filter inside the handler: a seller may take
        // away exactly the rows they can already read on screen.
        counter
            .MapGet(ExportSales, "export")
            .Produces<Stream>(StatusCodes.Status200OK, ExportContentTypes.OctetStream);

        counter
            .MapGet(GetSaleById, "{id:int}")
            .Produces<SaleDocumentDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        counter
            .MapPost(CompleteSale, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // Not enough in the drawer, a piece already sold, or another seller moved the drawer
            // first. All three are retryable states, not bad requests.
            .ProducesProblem(StatusCodes.Status409Conflict);

        supervisor
            .MapPost(CancelSale, "{id:int}/cancel")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>The fiş list, newest first</summary>
    internal static async Task<IResult> GetSales([AsParameters] GetSalesQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>A period's takings, split by how they were paid</summary>
    internal static async Task<IResult> GetSummary([AsParameters] GetSalesSummaryQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Today's card and havale for every drawer, split by the account each landed in</summary>
    internal static async Task<IResult> GetVaultRailTakings(ISender sender)
    {
        var result = await sender.Send(new GetVaultRailTakingsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>The fiş list as a spreadsheet — one row per document</summary>
    internal static async Task<IResult> ExportSales(ISender sender, [AsParameters] GetSalesExportQuery query)
    {
        var result = await sender.Send(query);
        var today = DateOnly.FromDateTime(DateTime.Today);

        return result.Match(
            bytes => ExportContentTypes.File(bytes, query.Format, $"sales-{today}"),
            CustomResults.Problem
        );
    }

    /// <summary>One fiş in full</summary>
    internal static async Task<IResult> GetSaleById(int id, ISender sender)
    {
        var result = await sender.Send(new GetSaleByIdQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Close a fiş — items out, tenders in, the rest on account</summary>
    internal static async Task<IResult> CompleteSale(CompleteSaleDocumentCommand command, ISender sender)
    {
        var result = await sender.Send(command);

        return result.Match(id => Results.Created($"/api/Sales/{id}", id), CustomResults.Problem);
    }

    /// <summary>Reverse a fiş — every movement it wrote gets an opposite</summary>
    internal static async Task<IResult> CancelSale(int id, CancelSaleDocumentCommand command, ISender sender)
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
