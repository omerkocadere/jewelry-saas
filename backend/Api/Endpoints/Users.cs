using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Users.Common;
using KuyumSmart.Application.Users.GetProfile;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Identity endpoints for user authentication and registration.
/// Uses ASP.NET Core Identity's MapIdentityApi for SPA-friendly JSON endpoints.
/// Custom /profile endpoint provides extended user info with roles.
/// </summary>
public class Users : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        // MapIdentityApi provides the following endpoints:
        // POST /register - Register a new user
        // POST /login - Login with email/password, returns bearer token
        // POST /refresh - Refresh the bearer token
        // GET /confirmEmail - Confirm email address
        // POST /resendConfirmationEmail - Resend confirmation email
        // POST /forgotPassword - Send password reset email
        // POST /resetPassword - Reset password with token
        // POST /manage/2fa - Enable/disable 2FA
        // GET /manage/info - Get user info (email only)
        // POST /manage/info - Update user info
        groupBuilder.MapIdentityApi<ApplicationUser>();

        // Custom profile endpoint with extended user info
        groupBuilder
            .MapGet(GetProfile, "profile")
            .WithName("GetUserProfile")
            .WithSummary("Get current user profile")
            .WithDescription("Returns the authenticated user's profile including name and roles. Uses JWT claims.")
            .Produces<UserProfileDto>(200)
            .Produces<ProblemDetails>(401)
            .RequireAuthorization();
    }

    /// <summary>
    /// Get current user's profile from JWT claims.
    /// This endpoint provides extended user info for frontend session management.
    /// Unlike /manage/info which only returns email, this includes FirstName, LastName, Roles.
    /// </summary>
    private static async Task<IResult> GetProfile(ISender sender)
    {
        var result = await sender.Send(new GetUserProfileQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
