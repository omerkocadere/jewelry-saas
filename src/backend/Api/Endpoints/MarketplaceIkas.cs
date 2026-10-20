using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Ikas.Connect;
using KuyumSmart.Application.Marketplace.Ikas.Disconnect;
using KuyumSmart.Application.Marketplace.Ikas.GetConnection;
using KuyumSmart.Application.Marketplace.Ikas.GetInvoiceFile;
using KuyumSmart.Application.Marketplace.Ikas.GetOrder;
using KuyumSmart.Application.Marketplace.Ikas.GetOrderCounts;
using KuyumSmart.Application.Marketplace.Ikas.GetOrders;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.DeferOrderInvoice;
using KuyumSmart.Application.Marketplace.Invoicing.GetOrderInvoiceFile;
using KuyumSmart.Application.Marketplace.Invoicing.HandleOrderClosure;
using KuyumSmart.Application.Marketplace.Invoicing.IssueOrderInvoice;
using KuyumSmart.Application.Marketplace.Invoicing.MarkInvoicedElsewhere;
using KuyumSmart.Application.Marketplace.Invoicing.PreviewOrderInvoice;
using KuyumSmart.Application.Marketplace.Invoicing.PreviewOrderInvoiceFile;
using KuyumSmart.Application.Marketplace.Invoicing.RefreshOrderInvoice;
using KuyumSmart.Application.Marketplace.Invoicing.UndoInvoicedElsewhere;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Pazar Yeri Siparişleri — the shop's ikas store: its connection and its orders, read live from ikas.
/// Route prefix: /api/marketplace/ikas
/// </summary>
public class MarketplaceIkas : IEndpointGroup
{
    /// <summary>The online orders — open on a plan with Marketplace, whether or not it has the counter.</summary>
    public static TenantModules RequiredModule => TenantModules.Marketplace;

    public static string? RoutePrefix => "/api/marketplace/ikas";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // Nothing about an order is kept, the browser's cache included: an order and its invoice carry the buyer's
        // address and identity number, and the counter's phone is shared.
        groupBuilder.AddEndpointFilter<NoStoreEndpointFilter>();

        // ===== Every shop role — the module decides whether the screens exist at all =====
        var marketplace = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        marketplace.MapGet(GetIkasConnection, "connection").Produces<IkasConnectionDto>(StatusCodes.Status200OK);

        marketplace
            .MapGet(GetIkasOrders, "orders")
            .Produces<IkasOrderList>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        // A literal segment outranks a parameter, so "counts" never reaches orders/{orderId}.
        marketplace
            .MapGet(GetIkasOrderCounts, "orders/counts")
            .Produces<IkasOrderCountsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        marketplace
            .MapGet(GetIkasOrder, "orders/{orderId}")
            .Produces<IkasOrderDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        // Stream (not byte[]) → binary OpenAPI schema → the generated client returns the PDF bytes.
        marketplace
            .MapGet(DownloadIkasInvoice, "orders/{orderId}/invoices/{invoiceId}/file")
            .Produces<Stream>(StatusCodes.Status200OK, ExportContentTypes.Pdf)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        // Our invoice's PDF: drawn (the demo) or fetched from PayFlex on request, never stored.
        marketplace
            .MapGet(DownloadIkasOrderInvoice, "orders/{orderId}/invoice/file")
            .Produces<Stream>(StatusCodes.Status200OK, ExportContentTypes.Pdf)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        // ===== The owner only: the credentials, and invoicing an order =====
        var owner = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        owner
            .MapGet(PreviewIkasOrderInvoice, "orders/{orderId}/invoice/preview")
            .Produces<OrderInvoicePreviewDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        // The invoice's PDF as it would go out — PayFlex renders it and takes no number for it; never stored.
        owner
            .MapGet(PreviewIkasOrderInvoiceFile, "orders/{orderId}/invoice/preview/file")
            .Produces<Stream>(StatusCodes.Status200OK, ExportContentTypes.Pdf)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        owner
            .MapPost(IssueIkasOrderInvoice, "orders/{orderId}/invoice")
            .Produces<InvoiceStateDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        owner
            .MapPost(RefreshIkasOrderInvoice, "orders/{orderId}/invoice/refresh")
            .Produces<InvoiceStateDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        owner
            .MapPost(DeferIkasOrderInvoice, "orders/{orderId}/invoice/defer")
            .Produces<InvoiceStateDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        owner
            .MapPost(HandleIkasOrderClosure, "orders/{orderId}/invoice/closure/handled")
            .Produces<InvoiceStateDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        owner
            .MapPost(MarkIkasOrderInvoicedElsewhere, "orders/{orderId}/invoice/elsewhere")
            .Produces<InvoiceStateDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        owner
            .MapDelete(UndoIkasOrderInvoicedElsewhere, "orders/{orderId}/invoice/elsewhere")
            .Produces<InvoiceStateDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        // Every attempt calls ikas with what was typed, so it is budgeted per shop: a secret tried over and over
        // would both probe through us and trip ikas's error-rate block on the shop's app.
        owner
            .MapPut(ConnectIkas, "connection")
            .Produces<IkasConnectionDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .RequireRateLimiting(RateLimitPolicies.IntegrationCredentials);

        owner.MapDelete(DisconnectIkas, "connection").Produces(StatusCodes.Status204NoContent);
    }

    /// <summary>Get the shop's ikas connection</summary>
    /// <remarks>Whether an ikas store is connected and usable on this server. Never carries the secret.</remarks>
    internal static async Task<IResult> GetIkasConnection(ISender sender)
    {
        var result = await sender.Send(new GetIkasConnectionQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Connect the shop's ikas store</summary>
    /// <remarks>
    /// Checks the client ID and secret against ikas first and saves them only if ikas accepts them. Replaces the
    /// credentials of a store already connected.
    /// </remarks>
    internal static async Task<IResult> ConnectIkas(ISender sender, ConnectIkasCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Disconnect the shop's ikas store</summary>
    internal static async Task<IResult> DisconnectIkas(ISender sender)
    {
        var result = await sender.Send(new DisconnectIkasCommand());
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>List the shop's ikas orders</summary>
    /// <remarks>Orders placed in the given days (the shop's calendar, last day included), newest first, read live from ikas.</remarks>
    internal static async Task<IResult> GetIkasOrders(ISender sender, [AsParameters] GetIkasOrdersQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Count the shop's ikas orders per period</summary>
    /// <remarks>
    /// How many orders each period holds under the list's status and search, in the order the periods were given — each
    /// the list that period opens, marked when it holds at least that many. Each period is yyyy-MM-dd/yyyy-MM-dd, both
    /// days included.
    /// </remarks>
    internal static async Task<IResult> GetIkasOrderCounts(ISender sender, [AsParameters] GetIkasOrderCountsQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get one ikas order in full</summary>
    /// <remarks>Billing and shipping addresses, lines, totals and the invoices recorded on the order in ikas.</remarks>
    internal static async Task<IResult> GetIkasOrder(ISender sender, string orderId)
    {
        var result = await sender.Send(new GetIkasOrderQuery(orderId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Preview the invoice an ikas order would get</summary>
    /// <remarks>
    /// The order's total split into gold and workmanship, the workmanship's special base and VAT, line by line — figured
    /// from the order as ikas has it now, at the workmanship share given or the shop's own when it is left out. At a share
    /// of 0 there is no workmanship line. Refused with the reason when the order gets no invoice.
    /// </remarks>
    internal static async Task<IResult> PreviewIkasOrderInvoice(
        ISender sender,
        string orderId,
        decimal? laborSharePercent
    )
    {
        var result = await sender.Send(new PreviewOrderInvoiceQuery(orderId, laborSharePercent));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Preview the PDF of the invoice an ikas order would get</summary>
    /// <remarks>
    /// The invoice as it would go out, rendered by PayFlex without being issued: no invoice number is taken, the number
    /// is left blank and the page is marked as a copy. In the demo it is drawn watermarked. Figured at the workmanship
    /// share given, or the shop's own when it is left out. Refused with the reason the order gets no invoice, or the one
    /// PayFlex would refuse it for.
    /// </remarks>
    internal static async Task<IResult> PreviewIkasOrderInvoiceFile(
        ISender sender,
        string orderId,
        decimal? laborSharePercent
    )
    {
        var result = await sender.Send(new PreviewOrderInvoiceFileQuery(orderId, laborSharePercent));
        return result.Match(
            file => Results.File(file.Content, ExportContentTypes.Pdf, file.FileName),
            CustomResults.Problem
        );
    }

    /// <summary>Issue the invoice for an ikas order</summary>
    /// <remarks>
    /// In the shop's invoicing mode: the demo, PayFlex's test environment, or live — refused unless it is still the mode
    /// the request names, at the workmanship share given or the shop's own. An order gets one invoice per mode; a second
    /// request is refused.
    /// </remarks>
    internal static async Task<IResult> IssueIkasOrderInvoice(
        ISender sender,
        string orderId,
        IssueOrderInvoiceCommand command
    )
    {
        var result = await sender.Send(command with { OrderId = orderId });
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Ask PayFlex what became of an ikas order's invoice</summary>
    internal static async Task<IResult> RefreshIkasOrderInvoice(ISender sender, string orderId)
    {
        var result = await sender.Send(new RefreshOrderInvoiceCommand(orderId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Hold an ikas order left without an invoice</summary>
    /// <remarks>For "Şimdilik kesme": takes the order off the list without settling it. The automatic run does not try it again; the owner can still issue it by hand.</remarks>
    internal static async Task<IResult> DeferIkasOrderInvoice(ISender sender, string orderId)
    {
        var result = await sender.Send(new DeferOrderInvoiceCommand(orderId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Close the cancellation or refund warning of an ikas order</summary>
    /// <remarks>For "Hallettim": the owner answered for the invoice ikas's cancellation or refund left standing — a credit note, or nothing to do. Takes the order off the "İptal / İade" list; the invoice itself is not touched.</remarks>
    internal static async Task<IResult> HandleIkasOrderClosure(ISender sender, string orderId)
    {
        var result = await sender.Send(new HandleOrderClosureCommand(orderId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Mark an ikas order left without an invoice as invoiced elsewhere</summary>
    /// <remarks>For an order PayFlex refused, one that cannot be invoiced here, or one held: takes it off the list until the mark is taken back. An order ikas closed in part that was never tried here is recorded as such first.</remarks>
    internal static async Task<IResult> MarkIkasOrderInvoicedElsewhere(ISender sender, string orderId)
    {
        var result = await sender.Send(new MarkOrderInvoicedElsewhereCommand(orderId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Take back an ikas order's invoiced-elsewhere mark</summary>
    /// <remarks>For a mark made by mistake: the order is back as it was before it — refused or unissuable, on the list again, or held, still off it. Refused while ikas records an invoice on the order.</remarks>
    internal static async Task<IResult> UndoIkasOrderInvoicedElsewhere(ISender sender, string orderId)
    {
        var result = await sender.Send(new UndoOrderInvoicedElsewhereCommand(orderId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Download the invoice KuyumSmart issued for an ikas order</summary>
    /// <remarks>Returns the invoice as application/pdf.</remarks>
    internal static async Task<IResult> DownloadIkasOrderInvoice(ISender sender, string orderId)
    {
        var result = await sender.Send(new GetOrderInvoiceFileQuery(orderId));
        return result.Match(
            file => Results.File(file.Content, ExportContentTypes.Pdf, file.FileName),
            CustomResults.Problem
        );
    }

    /// <summary>Download an invoice recorded on an ikas order</summary>
    /// <remarks>Returns the invoice as application/pdf.</remarks>
    internal static async Task<IResult> DownloadIkasInvoice(ISender sender, string orderId, string invoiceId)
    {
        var result = await sender.Send(new GetIkasInvoiceFileQuery(orderId, invoiceId));
        return result.Match(
            file => Results.File(file.Content, ExportContentTypes.Pdf, file.FileName),
            CustomResults.Problem
        );
    }
}
