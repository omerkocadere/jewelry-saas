using KuyumSmart.Infrastructure.Identity;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Identity endpoints for user authentication and registration.
/// Uses ASP.NET Core Identity's MapIdentityApi for SPA-friendly JSON endpoints.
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
        // GET /manage/info - Get user info
        // POST /manage/info - Update user info
        groupBuilder.MapIdentityApi<ApplicationUser>();
    }
}
