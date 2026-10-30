using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.GetClosedOrderInvoices;
using KuyumSmart.Application.Marketplace.Invoicing.GetUnresolved;
using KuyumSmart.Application.Marketplace.Invoicing.SetAutoIssue;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// What invoicing has that only the online orders use: the automatic run, and the orders it left without an invoice.
/// The owner's alone. Route prefix: /api/marketplace/invoicing
/// </summary>
/// <remarks>
/// The settings every invoice goes by — the share, the seller, the mode, the PayFlex account — are no one module's and
/// live in <see cref="Invoicing"/>.
/// </remarks>
public class MarketplaceInvoicing : IEndpointGroup
{
    /// <summary>Invoicing the online orders by themselves — part of the online orders.</summary>
    public static TenantModules RequiredModule => TenantModules.Marketplace;

    public static string? RoutePrefix => "/api/marketplace/invoicing";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var owner = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        owner
            .MapGet(GetUnresolvedOrderInvoices, "unresolved")
            .Produces<PaginatedList<UnresolvedOrderInvoiceDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        owner
            .MapGet(GetClosedOrderInvoices, "closed")
            .Produces<PaginatedList<ClosedOrderInvoiceDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        owner
            .MapPut(SetInvoiceAutoIssue, "auto-issue")
            .Produces<InvoicingSettingsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>Switch automatic invoicing on or off</summary>
    /// <remarks>On, paid orders placed from this moment on — or from the start of a day chosen up to five days back — are invoiced by the system.</remarks>
    internal static async Task<IResult> SetInvoiceAutoIssue(ISender sender, SetInvoiceAutoIssueCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>List the online orders ikas cancelled or refunded after their invoice was sent</summary>
    /// <remarks>The "İptal / İade" list: invoices still to be answered for, in the tenant's current mode — newest closure first, until the owner presses "Hallettim".</remarks>
    internal static async Task<IResult> GetClosedOrderInvoices(
        ISender sender,
        [AsParameters] GetClosedOrderInvoicesQuery query
    )
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>List the online orders left without an invoice</summary>
    /// <remarks>Refused by PayFlex, or not invoiceable here, in the tenant's current mode — newest first.</remarks>
    internal static async Task<IResult> GetUnresolvedOrderInvoices(
        ISender sender,
        [AsParameters] GetUnresolvedOrderInvoicesQuery query
    )
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
