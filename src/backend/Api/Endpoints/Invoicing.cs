using KuyumSmart.Application.Invoicing.ChangeMode;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Invoicing.GetSettings;
using KuyumSmart.Application.Invoicing.RemovePayFlexAccount;
using KuyumSmart.Application.Invoicing.SavePayFlexAccount;
using KuyumSmart.Application.Invoicing.UpdateSettings;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Fatura Ayarları — how the shop invoices what it sells, at the counter and online: the workmanship share, the seller,
/// where invoices go (demo, PayFlex test, live) and the PayFlex account. The owner's alone.
/// </summary>
/// <remarks>
/// What only the online orders use — the automatic run and the orders it left without an invoice — stays with them, in
/// <see cref="MarketplaceInvoicing"/>.
/// </remarks>
public class Invoicing : IEndpointGroup
{
    /// <summary>
    /// No one module's: a shop on the counter's plan invoices its fişler, one on the online orders' plan its orders,
    /// and both keep these settings.
    /// </summary>
    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var owner = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        owner.MapGet(GetInvoicingSettings, "settings").Produces<InvoicingSettingsDto>(StatusCodes.Status200OK);

        owner
            .MapPut(UpdateInvoicingSettings, "settings")
            .Produces<InvoicingSettingsDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        owner
            .MapPut(ChangeInvoicingMode, "mode")
            .Produces<InvoicingSettingsDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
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

    /// <summary>Save the shop's PayFlex account</summary>
    /// <remarks>Checked against PayFlex first, prefixes included, and saved only if PayFlex accepts it.</remarks>
    internal static async Task<IResult> SavePayFlexAccount(ISender sender, SavePayFlexAccountCommand command)
    {
        var result = await sender.Send(command);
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
