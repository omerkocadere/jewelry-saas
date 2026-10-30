using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.Sales.CancelSale;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Application.Sales.Export;
using KuyumSmart.Application.Sales.GetSaleById;
using KuyumSmart.Application.Sales.GetSales;
using KuyumSmart.Application.Sales.GetSalesSummary;
using KuyumSmart.Application.Sales.GetVaultRailTakings;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Application.Sales.Invoicing.GetSaleInvoice;
using KuyumSmart.Application.Sales.Invoicing.GetSaleInvoiceFile;
using KuyumSmart.Application.Sales.Invoicing.IssueSaleInvoice;
using KuyumSmart.Application.Sales.Invoicing.PreviewSaleInvoice;
using KuyumSmart.Application.Sales.Invoicing.RefreshSaleInvoice;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Counter documents — what the customer took away, what they handed over, and what is left between.
/// </summary>
/// <remarks>
/// <para><b>Every seller may write one.</b> Ringing up a sale is the job, and the tenant's own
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

        counter
            .MapGet(GetSales, string.Empty)
            .Produces<PaginatedList<SaleDocumentListItemDto>>(StatusCodes.Status200OK);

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
            // Not enough in the drawer, a piece already sold, another seller moved the drawer first, or
            // the basket's rate lock ran out (RateLock.Expired). All of them are retryable states, not
            // bad requests.
            .ProducesProblem(StatusCodes.Status409Conflict);

        supervisor
            .MapPost(CancelSale, "{id:int}/cancel")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // The fiş's invoice. All five are the supervisor's, the reads included: the PDF carries the buyer's identity
        // number and address, and the preview is the first step of issuing. A seller is told whether a fiş was
        // invoiced by the fiş itself (SaleDocumentDto.Invoice). Which fişler a stock officer may ask about is the
        // drawer's question, answered in the handlers.
        //
        // The three that hand an invoice back hand the fiş's badge back with it (SaleInvoiceDto): the dialog that asks
        // sits over a list, and the list redraws its chip from the server's word rather than one of its own making.
        supervisor
            .MapGet(GetSaleInvoice, "{id:int}/invoice")
            .Produces<SaleInvoiceDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        supervisor
            .MapGet(PreviewSaleInvoice, "{id:int}/invoice/preview")
            .Produces<SaleInvoicePreviewDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        supervisor
            .MapPost(IssueSaleInvoice, "{id:int}/invoice")
            .Produces<SaleInvoiceDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        supervisor
            .MapPost(RefreshSaleInvoice, "{id:int}/invoice/refresh")
            .Produces<SaleInvoiceDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        // Drawn (the demo) or fetched from PayFlex on request, never stored.
        supervisor
            .MapGet(DownloadSaleInvoice, "{id:int}/invoice/file")
            .Produces<Stream>(StatusCodes.Status200OK, ExportContentTypes.Pdf)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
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
    /// <remarks>
    /// Sealed on the rate copy rateLockId names, the one the basket was priced on, so the rate on the fiş is the rate
    /// its prices came from. 409 RateLock.Expired when that lock is unknown or has run out: open a new one, price the
    /// basket again and resend.
    /// </remarks>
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

    /// <summary>The invoice a fiş has, in the tenant's invoicing mode</summary>
    /// <remarks>With the badge the fiş's lists now read for it. Not found when the fiş has no invoice in that mode.</remarks>
    internal static async Task<IResult> GetSaleInvoice(int id, ISender sender)
    {
        var result = await sender.Send(new GetSaleInvoiceQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Preview the invoice a sale fiş would get</summary>
    /// <remarks>
    /// Figured from the fiş at the workmanship share and the VAT rate given, or at the tenant's own when they are left out.
    /// Names the buyer and carries nothing that identifies them. Refused with the reason when the fiş gets no invoice.
    /// </remarks>
    internal static async Task<IResult> PreviewSaleInvoice(
        int id,
        decimal? laborSharePercent,
        decimal? vatPercent,
        ISender sender
    )
    {
        var result = await sender.Send(new PreviewSaleInvoiceQuery(id, laborSharePercent, vatPercent));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Issue the invoice of a sale fiş</summary>
    /// <remarks>
    /// To the customer on the fiş, in the tenant's invoicing mode — refused unless it is still the mode the request names.
    /// A fiş gets one invoice per mode; a second request is refused. Answers with the invoice and the badge the fiş's
    /// lists now read for it.
    /// </remarks>
    internal static async Task<IResult> IssueSaleInvoice(int id, IssueSaleInvoiceCommand command, ISender sender)
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Ask PayFlex what became of a fiş's invoice</summary>
    /// <remarks>Answers with the invoice as it now stands and the badge the fiş's lists now read for it.</remarks>
    internal static async Task<IResult> RefreshSaleInvoice(int id, ISender sender)
    {
        var result = await sender.Send(new RefreshSaleInvoiceCommand(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Download the invoice of a sale fiş</summary>
    /// <remarks>Returns the invoice as application/pdf.</remarks>
    internal static async Task<IResult> DownloadSaleInvoice(int id, ISender sender)
    {
        var result = await sender.Send(new GetSaleInvoiceFileQuery(id));
        return result.Match(
            file => Results.File(file.Content, ExportContentTypes.Pdf, file.FileName),
            CustomResults.Problem
        );
    }
}
