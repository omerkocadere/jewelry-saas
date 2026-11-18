using KuyumSmart.Application.TenantInvoicing.ChangeMode;
using KuyumSmart.Application.TenantInvoicing.Common;
using KuyumSmart.Application.TenantInvoicing.Get;
using KuyumSmart.Application.TenantInvoicing.RemovePayFlexAccount;
using KuyumSmart.Application.TenantInvoicing.SavePayFlexAccount;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// A tenant's invoicing as the platform manages it: where its invoices go, and its PayFlex account (SuperAdmin only).
/// </summary>
/// <remarks>
/// The account is the tenant's own at PayFlex, opened through Innova and handed to us, and whether its invoices are
/// real is not the tenant's to decide — so neither is the owner's. The owner keeps the rule, the seller, the carrier
/// and the automatic run (<see cref="Invoicing"/>).
/// </remarks>
public sealed class TenantInvoicing : IEndpointGroup
{
    public static string? RoutePrefix => "/api/tenants/{tenantId:int}/invoicing";

    /// <summary>The platform's own screens: a platform admin has no tenant and no plan.</summary>
    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapGet(GetTenantInvoicing, string.Empty)
            .Produces<TenantInvoicingDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        groupBuilder
            .MapPut(ChangeTenantInvoicingMode, "mode")
            .Produces<TenantInvoicingDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // Every attempt logs in at PayFlex with what was typed, so it is budgeted per admin: a password tried over and
        // over would probe through us and could get the institution, or this server, locked out at PayFlex.
        groupBuilder
            .MapPut(SaveTenantPayFlexAccount, "payflex")
            .Produces<TenantInvoicingDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .RequireRateLimiting(RateLimitPolicies.PlatformCredentials);

        groupBuilder
            .MapDelete(RemoveTenantPayFlexAccount, "payflex")
            .Produces<TenantInvoicingDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>Get a tenant's invoicing</summary>
    /// <remarks>Never carries the PayFlex password. A tenant that never saved any reads the defaults: the demo, no account.</remarks>
    internal static async Task<IResult> GetTenantInvoicing(ISender sender, int tenantId)
    {
        var result = await sender.Send(new GetTenantInvoicingQuery(tenantId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Change where a tenant's invoices go</summary>
    /// <remarks>The demo, PayFlex's test environment, or live invoicing. Always switches the tenant's automatic invoicing off.</remarks>
    internal static async Task<IResult> ChangeTenantInvoicingMode(
        ISender sender,
        int tenantId,
        [FromBody] ChangeTenantInvoicingModeCommand command
    )
    {
        var result = await sender.Send(command with { TenantId = tenantId });
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Save a tenant's PayFlex account</summary>
    /// <remarks>Checked against PayFlex first, prefixes included, and saved only if PayFlex accepts it.</remarks>
    internal static async Task<IResult> SaveTenantPayFlexAccount(
        ISender sender,
        int tenantId,
        [FromBody] SaveTenantPayFlexAccountCommand command
    )
    {
        var result = await sender.Send(command with { TenantId = tenantId });
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Remove a tenant's PayFlex account</summary>
    /// <remarks>A tenant invoicing through it goes back to the demo.</remarks>
    internal static async Task<IResult> RemoveTenantPayFlexAccount(ISender sender, int tenantId)
    {
        var result = await sender.Send(new RemoveTenantPayFlexAccountCommand(tenantId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
