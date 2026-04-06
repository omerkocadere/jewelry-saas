using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Admin.Impersonate;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// Admin endpoints for user impersonation (SuperAdmin only).
/// Delegates all session management (cookie swap, exit) to Application layer commands.
/// </summary>
public class Impersonation : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPost(ImpersonateUser, "{userId:int}")
            .WithSummary("Login as another user — sets impersonated cookie with impersonator_id claim")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
            .Produces<ProblemDetails>(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        // Exit does NOT use SuperAdminPolicy — during impersonation the current identity
        // is the impersonated user (no SuperAdmin role). Authorization is claim-based:
        // ExitImpersonationCommandHandler checks ICurrentUser.ImpersonatorId.
        groupBuilder
            .MapPost(ExitImpersonation, "exit")
            .WithSummary("Exit impersonation — restore SuperAdmin session via impersonator_id claim")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ProblemDetails>(StatusCodes.Status404NotFound)
            .Produces<ProblemDetails>(StatusCodes.Status409Conflict)
            .RequireAuthorization();
    }

    private static async Task<IResult> ImpersonateUser(ISender sender, int userId)
    {
        var result = await sender.Send(new ImpersonateUserCommand(userId));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    private static async Task<IResult> ExitImpersonation(ISender sender)
    {
        var result = await sender.Send(new ExitImpersonationCommand());
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
