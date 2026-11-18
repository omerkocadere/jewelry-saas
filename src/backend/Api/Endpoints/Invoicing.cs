using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Invoicing.GetInvoices;
using KuyumSmart.Application.Invoicing.GetSettings;
using KuyumSmart.Application.Invoicing.UpdateSettings;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Fatura Ayarları — how the tenant invoices what it sells, at the counter and online: the workmanship share, the seller and
/// the carrier. The owner's alone.
/// </summary>
/// <remarks>
/// Where the tenant's invoices go (demo, PayFlex test, live) and the PayFlex account behind them are the platform's, set by a
/// SuperAdmin for each tenant (<see cref="Admin.TenantInvoicing"/>). What only the online orders use — the automatic run and
/// the orders it left without an invoice — stays with them, in <see cref="MarketplaceInvoicing"/>.
/// </remarks>
public class Invoicing : IEndpointGroup
{
    /// <summary>
    /// No one module's: a tenant on the counter's plan invoices its fişler, one on the online orders' plan its orders,
    /// and both keep these settings.
    /// </summary>
    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var owner = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        owner
            .MapGet(GetInvoices, string.Empty)
            .Produces<PaginatedList<InvoiceListItemDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        owner.MapGet(GetInvoicingSettings, "settings").Produces<InvoicingSettingsDto>(StatusCodes.Status200OK);

        owner
            .MapPut(UpdateInvoicingSettings, "settings")
            .Produces<InvoicingSettingsDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem();
    }

    /// <summary>List the invoices the tenant issued</summary>
    /// <remarks>A fiş's and an online order's, newest first, one for each sale, in the tenant's current invoicing mode.</remarks>
    internal static async Task<IResult> GetInvoices([AsParameters] GetInvoicesQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get the tenant's invoicing settings</summary>
    /// <remarks>A tenant that never saved any reads the defaults: the demo, nothing set.</remarks>
    internal static async Task<IResult> GetInvoicingSettings(ISender sender)
    {
        var result = await sender.Send(new GetInvoicingSettingsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Set the invoicing rule and the seller</summary>
    internal static async Task<IResult> UpdateInvoicingSettings(ISender sender, UpdateInvoicingSettingsCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
