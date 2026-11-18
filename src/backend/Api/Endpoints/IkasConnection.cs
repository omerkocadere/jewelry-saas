using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Ikas.Connect;
using KuyumSmart.Application.Marketplace.Ikas.Disconnect;
using KuyumSmart.Application.Marketplace.Ikas.GetConnection;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// The tenant's ikas store connection — one per tenant, read by both the online orders and the order-tracking panel.
/// Route prefix: /api/integrations/ikas
/// </summary>
public class IkasConnection : IEndpointGroup
{
    /// <summary>Open to a plan with either area that reads ikas.</summary>
    public static TenantModules RequiredModule => TenantModules.Marketplace | TenantModules.OrderTracking;

    public static string? RoutePrefix => "/api/integrations/ikas";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetIkasConnection, "connection")
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy)
            .Produces<IkasConnectionDto>(StatusCodes.Status200OK);

        var owner = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        // Every attempt calls ikas with what was typed, so it is budgeted per tenant: a secret tried over and over
        // would both probe through us and trip ikas's error-rate block on the tenant's app.
        owner
            .MapPut(ConnectIkas, "connection")
            .Produces<IkasConnectionDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .RequireRateLimiting(RateLimitPolicies.IntegrationCredentials);

        owner.MapDelete(DisconnectIkas, "connection").Produces(StatusCodes.Status204NoContent);
    }

    /// <summary>Get the tenant's ikas connection</summary>
    /// <remarks>Whether an ikas store is connected and usable on this server. Never carries the secret.</remarks>
    internal static async Task<IResult> GetIkasConnection(ISender sender)
    {
        var result = await sender.Send(new GetIkasConnectionQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Connect the tenant's ikas store</summary>
    /// <remarks>
    /// Checks the client ID and secret against ikas first and saves them only if ikas accepts them. Replaces the
    /// credentials of a store already connected.
    /// </remarks>
    internal static async Task<IResult> ConnectIkas(ISender sender, ConnectIkasCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Disconnect the tenant's ikas store</summary>
    internal static async Task<IResult> DisconnectIkas(ISender sender)
    {
        var result = await sender.Send(new DisconnectIkasCommand());
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
