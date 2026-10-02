using KuyumSmart.Application.Marketplace.Invoicing.ChangeMode;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.GetSettings;
using KuyumSmart.Application.Marketplace.Invoicing.GetUnresolved;
using KuyumSmart.Application.Marketplace.Invoicing.RemovePayFlexAccount;
using KuyumSmart.Application.Marketplace.Invoicing.SavePayFlexAccount;
using KuyumSmart.Application.Marketplace.Invoicing.SetAutoIssue;
using KuyumSmart.Application.Marketplace.Invoicing.UpdateSettings;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Fatura Ayarları — how the shop invoices its online orders: the workmanship share, the seller, where invoices go
/// (demo, PayFlex test, live), the PayFlex account, and automatic invoicing. The owner's alone.
/// Route prefix: /api/marketplace/invoicing
/// </summary>
/// <remarks>
/// Under <c>/api/marketplace</c> on purpose: a suspended shop still reads its settings there, and every change is refused
/// to it with the rest of the marketplace's writes.
/// </remarks>
public class MarketplaceInvoicing : IEndpointGroup
{
    /// <summary>Invoicing the online orders — part of the online orders.</summary>
    public static TenantModules RequiredModule => TenantModules.Marketplace;

    public static string? RoutePrefix => "/api/marketplace/invoicing";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var owner = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        owner.MapGet(GetInvoicingSettings, "settings").Produces<InvoicingSettingsDto>(StatusCodes.Status200OK);

        owner
            .MapGet(GetUnresolvedOrderInvoices, "unresolved")
            .Produces<PaginatedList<UnresolvedOrderInvoiceDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        owner
            .MapPut(UpdateInvoicingSettings, "settings")
            .Produces<InvoicingSettingsDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        owner
            .MapPut(ChangeInvoicingMode, "mode")
            .Produces<InvoicingSettingsDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        owner
            .MapPut(SetInvoiceAutoIssue, "auto-issue")
            .Produces<InvoicingSettingsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // Every attempt is a live call to PayFlex with what was typed, so it is budgeted per shop: a password tried over
        // and over would probe PayFlex through us.
        owner
            .MapPut(SavePayFlexAccount, "payflex")
            .Produces<InvoicingSettingsDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .RequireRateLimiting(RateLimitPolicies.IntegrationCredentials);

        owner.MapDelete(RemovePayFlexAccount, "payflex").Produces<InvoicingSettingsDto>(StatusCodes.Status200OK);
    }

    /// <summary>Get the shop's invoicing settings</summary>
    /// <remarks>Never carries the PayFlex password. A shop that never saved any reads the defaults: the demo, nothing set.</remarks>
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

    /// <summary>Change where the shop's invoices go</summary>
    /// <remarks>The demo, PayFlex's test environment, or live invoicing. Always switches automatic invoicing off.</remarks>
    internal static async Task<IResult> ChangeInvoicingMode(ISender sender, ChangeInvoicingModeCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Switch automatic invoicing on or off</summary>
    /// <remarks>On, paid orders placed from this moment on are invoiced by the system.</remarks>
    internal static async Task<IResult> SetInvoiceAutoIssue(ISender sender, SetInvoiceAutoIssueCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Save the shop's PayFlex account</summary>
    /// <remarks>Checked against PayFlex first, prefixes included, and saved only if PayFlex accepts it.</remarks>
    internal static async Task<IResult> SavePayFlexAccount(ISender sender, SavePayFlexAccountCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>List the online orders left without an invoice</summary>
    /// <remarks>Refused by PayFlex, or not invoiceable here, in the shop's current mode — newest first.</remarks>
    internal static async Task<IResult> GetUnresolvedOrderInvoices(ISender sender, [AsParameters] GetUnresolvedOrderInvoicesQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Remove the shop's PayFlex account</summary>
    /// <remarks>A shop invoicing through it goes back to the demo.</remarks>
    internal static async Task<IResult> RemovePayFlexAccount(ISender sender)
    {
        var result = await sender.Send(new RemovePayFlexAccountCommand());
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
