using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Admin.Impersonate;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// Admin endpoints for user impersonation (SuperAdmin only).
/// Allows SuperAdmin to login as any tenant user for support and debugging.
/// </summary>
public class Impersonation : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        // Apply SuperAdmin authorization to all endpoints in this group
        groupBuilder.RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapPost(ImpersonateUser, "{userId:int}")
            .WithSummary("Login as another user")
            .WithDescription(
                "Generates bearer tokens for the specified user, allowing SuperAdmin to login as that user. "
                    + "The generated tokens include an impersonator_id claim for audit purposes."
            )
            .Produces<ImpersonationResponse>(StatusCodes.Status200OK)
            .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
            .Produces<ProblemDetails>(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> ImpersonateUser(ISender sender, int userId)
    {
        var result = await sender.Send(new ImpersonateUserCommand(userId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
