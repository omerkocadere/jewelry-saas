using System.Security.Claims;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.PriceScreens.CompletePairing;
using KuyumSmart.Application.PriceScreens.Delete;
using KuyumSmart.Application.PriceScreens.GetLivePrices;
using KuyumSmart.Application.PriceScreens.GetScreen;
using KuyumSmart.Application.PriceScreens.GetScreens;
using KuyumSmart.Application.PriceScreens.OpenPairing;
using KuyumSmart.Application.PriceScreens.Pair;
using KuyumSmart.Application.PriceScreens.Update;
using KuyumSmart.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Price screens: the TV's own door under <c>screen/</c>, the tenant's own people's board under <c>live/</c>,
/// and the tenant admin's management routes.
/// </summary>
public sealed class PriceScreens : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // A TV with no cookie yet: anonymous, touching no tenant's data. Opening a code holds memory and is
        // budgeted per address; asking after it is left to the global limit.
        var pairing = groupBuilder.MapGroup("screen/pairing").AllowAnonymous();

        pairing
            .MapPost(OpenPriceScreenPairing, string.Empty)
            .RequireRateLimiting(RateLimitPolicies.PriceScreenCode)
            .Produces<PairingTicket>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        pairing
            .MapPost(CompletePriceScreenPairing, "complete")
            .Produces<PriceScreenPairingStatusDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        // A paired TV, under its screen cookie and nothing else.
        var screen = groupBuilder.MapGroup("screen").RequireAuthorization(SecurityExtensions.PriceScreenPolicy);

        screen
            .MapGet(GetPriceScreen, string.Empty)
            .Produces<PriceScreenDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Read by EventSource, never by the generated client: out of the OpenAPI document, so Orval does not
        // generate a method nobody can call.
        screen.MapGet(StreamPriceScreen, "stream").ExcludeFromDescription();

        // The tenant's own people, in the app: the same board with no TV behind it, under their own session.
        var live = groupBuilder.MapGroup("live").RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        live.MapGet(GetLivePrices, string.Empty).Produces<PriceScreenDto>(StatusCodes.Status200OK);

        // Read by EventSource, like the TV's stream.
        live.MapGet(StreamLivePrices, "stream").ExcludeFromDescription();

        // The tenant admin's side.
        var admin = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        admin.MapGet(GetPriceScreens, string.Empty).Produces<PriceScreenListDto>(StatusCodes.Status200OK);

        admin
            .MapPost(PairPriceScreen, string.Empty)
            .RequireRateLimiting(RateLimitPolicies.PriceScreenClaim)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        admin
            .MapPut(UpdatePriceScreen, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        admin
            .MapDelete(DeletePriceScreen, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>List the tenant's price screens</summary>
    /// <remarks>
    /// With each screen's store, look and chosen items, when its TV last connected, everything a screen can
    /// show (for the edit checklist), and the tenant's logo. Requires TenantAdmin.
    /// </remarks>
    internal static async Task<IResult> GetPriceScreens(ISender sender)
    {
        var result = await sender.Send(new GetPriceScreensQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Pair a TV by the code it shows</summary>
    /// <remarks>
    /// Creates the screen in the given store with a typical board and hands it to the waiting TV, which
    /// switches to its prices within seconds. 404 when the code is unknown or expired. Requires TenantAdmin.
    /// </remarks>
    internal static async Task<IResult> PairPriceScreen(PairPriceScreenCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/PriceScreens/{id}", id), CustomResults.Problem);
    }

    /// <summary>Change a price screen's name, store, look, running line and items</summary>
    /// <remarks>The TV shows the change on its next tick. Requires TenantAdmin.</remarks>
    internal static async Task<IResult> UpdatePriceScreen(int id, UpdatePriceScreenCommand command, ISender sender)
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Remove a price screen</summary>
    /// <remarks>Its TV goes back to its pairing code on its next tick. Requires TenantAdmin.</remarks>
    internal static async Task<IResult> DeletePriceScreen(int id, ISender sender)
    {
        var result = await sender.Send(new DeletePriceScreenCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Give an unpaired TV a code to show</summary>
    /// <remarks>
    /// Returns a six-digit code, shown on the TV and typed on a phone, and a secret only the TV keeps.
    /// The code is valid for ten minutes. Anonymous and rate-limited per address.
    /// </remarks>
    internal static async Task<IResult> OpenPriceScreenPairing(ISender sender)
    {
        var result = await sender.Send(new OpenPriceScreenPairingCommand());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Ask whether a phone has claimed the TV's code</summary>
    /// <remarks>
    /// While the code waits, answers paired: false. Once claimed, answers paired: true and sets the
    /// screen's cookie. The same code answers paired again for one minute (a lost answer can be resent);
    /// after that, or if unknown, expired, or the secret is wrong, it is 404, which the TV turns into a fresh code.
    /// </remarks>
    internal static async Task<IResult> CompletePriceScreenPairing(
        CompletePriceScreenPairingCommand command,
        ISender sender,
        HttpContext httpContext,
        CancellationToken ct
    )
    {
        var result = await sender.Send(command, ct);
        if (result.IsFailure)
            return CustomResults.Problem(result);

        if (result.Value.Screen is { } paired)
            await httpContext.SignInAsync(
                PriceScreenAuthentication.Scheme,
                PriceScreenAuthentication.CreatePrincipal(paired),
                new AuthenticationProperties { IsPersistent = true }
            );

        return Results.Ok(new PriceScreenPairingStatusDto(result.Value.Paired));
    }

    /// <summary>What this TV shows right now</summary>
    /// <remarks>
    /// The screen's cookie decides which screen. 401 means the TV is not paired; 404 means its screen was
    /// removed, and clears the cookie; 403 means the tenant's subscription is paused.
    /// </remarks>
    internal static Task<IResult> GetPriceScreen(
        ClaimsPrincipal user,
        IDataScopeRunner scopes,
        HttpContext httpContext,
        ILogger<PriceScreens> logger,
        CancellationToken ct
    )
    {
        var screenId = user.GetPriceScreenId()!.Value;

        // In the TV's tenant, named here: the screen's cookie is authenticated only at authorization, after the
        // request's data scope was set from the staff session a TV does not have.
        return scopes.InTenantAsync(
            user.GetTenantId()!.Value,
            async services =>
            {
                var sender = services.GetRequiredService<ISender>();

                var result = await sender.Send(new GetPriceScreenQuery(screenId), ct);
                if (result.IsFailure)
                    return await RefuseAsync(httpContext, result);

                // Best-effort: a failing stamp must not turn a readable board into a 500 the TV cannot even
                // connect over. A cancelled request still cancels — PriceScreenTouch does not catch that.
                await PriceScreenTouch.BestEffortAsync(sender, screenId, alreadyFailing: false, logger, ct);
                return Results.Ok(result.Value);
            }
        );
    }

    /// <summary>Stream this TV's board (SSE)</summary>
    /// <remarks>
    /// Sends board on connect and whenever the board changes, ping every 30 seconds otherwise, and
    /// screen-closed — then ends — when the screen is removed or the tenant paused.
    /// </remarks>
    internal static async Task<IResult> StreamPriceScreen(
        ClaimsPrincipal user,
        IDataScopeRunner scopes,
        IRateFeed feed,
        TimeProvider time,
        IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> jsonOptions,
        ILogger<PriceScreens> logger,
        HttpContext httpContext,
        CancellationToken ct
    )
    {
        var screenId = user.GetPriceScreenId()!.Value;
        // Every question in the TV's tenant, named here: see GetPriceScreen.
        var source = PriceScreenStream.Source.Screen(user.GetTenantId()!.Value, screenId);

        var (first, changed) = await PriceScreenStream.AskFirstAsync(scopes, feed, source, ct);
        if (first.IsFailure)
            return await RefuseAsync(httpContext, first);

        // Best-effort, same as GetPriceScreen: a failing stamp must not stop the TV from opening its
        // stream. A cancelled request still cancels — PriceScreenTouch does not catch that.
        await PriceScreenStream.TouchAsync(scopes, source.TenantId, screenId, alreadyFailing: false, logger, ct);

        return TypedResults.ServerSentEvents(
            PriceScreenStream.Run(
                first.Value,
                changed,
                source,
                scopes,
                feed,
                time,
                jsonOptions.Value.SerializerOptions,
                logger,
                ct
            )
        );
    }

    /// <summary>The tenant's live prices</summary>
    /// <remarks>
    /// Every line the counter prices, buy and sell, as the tenant's TVs show them — foreign notes once the
    /// owner has accepted the currency notice. Any tenant role.
    /// </remarks>
    internal static async Task<IResult> GetLivePrices(ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new GetLivePricesQuery(), ct);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Stream the tenant's live prices (SSE)</summary>
    /// <remarks>
    /// Sends board on connect and whenever a price changes, and ping every 30 seconds otherwise. Unlike a
    /// TV's stream it never marks a screen as present. Any tenant role.
    /// </remarks>
    internal static async Task<IResult> StreamLivePrices(
        ICurrentUser currentUser,
        IDataScopeRunner scopes,
        IRateFeed feed,
        TimeProvider time,
        IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> jsonOptions,
        ILogger<PriceScreens> logger,
        CancellationToken ct
    )
    {
        if (currentUser.UserId is not { } userId || currentUser.TenantId is not { } tenantId)
            return Results.Forbid();

        var source = PriceScreenStream.Source.Tenant(tenantId, userId);

        var (first, changed) = await PriceScreenStream.AskFirstAsync(scopes, feed, source, ct);
        if (first.IsFailure)
            return CustomResults.Problem(first);

        return TypedResults.ServerSentEvents(
            PriceScreenStream.Run(
                first.Value,
                changed,
                source,
                scopes,
                feed,
                time,
                jsonOptions.Value.SerializerOptions,
                logger,
                ct
            )
        );
    }

    /// <summary>
    /// A removed screen's cookie is cleared as it is refused, so the TV's next question is answered 401
    /// — "not paired" — and it shows its pairing code.
    /// </summary>
    private static async Task<IResult> RefuseAsync(HttpContext httpContext, Result result)
    {
        if (result.Error.Type == ErrorType.NotFound)
            await httpContext.SignOutAsync(PriceScreenAuthentication.Scheme);

        return CustomResults.Problem(result);
    }
}
