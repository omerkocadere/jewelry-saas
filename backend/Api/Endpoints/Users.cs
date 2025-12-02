using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Users.Common;
using KuyumSmart.Application.Users.GetProfile;
using KuyumSmart.Application.Users.Register;
using KuyumSmart.Infrastructure.Identity;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Identity endpoints for user authentication and registration.
/// Uses ASP.NET Core Identity's MapIdentityApi for login/token endpoints.
/// Custom /register endpoint includes store creation.
/// Custom /profile endpoint provides extended user info with roles.
/// </summary>
public class Users : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        // Map Identity API endpoints to a sub-group to avoid conflicts
        // This gives us: POST /api/Users/identity/login, /refresh, etc.
        // We exclude /register since we have our own custom implementation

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
        var identityGroup = groupBuilder.MapGroup("identity");
        identityGroup.MapIdentityApi<ApplicationUser>();

        // Custom register endpoint - creates both a user and their first store.
        // This is mapped at /api/Users/register (not /api/Users/identity/register).
        //
        // Clients should use this endpoint for user registration, as it handles both
        // user creation and initial store setup in a single request.
        // The Identity API's /api/Users/identity/register endpoint only creates a user
        // (no store), and is not intended for frontend registration flows.
        //
        // In summary:
        //   - Use /api/Users/register for new user + store registration (recommended for clients)
        //   - /api/Users/identity/register is for Identity-only scenarios (not used by frontend)
        groupBuilder
            .MapPost(Register, "register")
            .WithName("RegisterUser") // Unique OpenAPI operationId
            .WithSummary("Register a new user with store")
            .Produces(StatusCodes.Status201Created)
            .AllowAnonymous();

        // Custom profile endpoint with extended user info
        groupBuilder
            .MapGet(GetProfile, "profile")
            .WithName("GetUserProfile") // Unique OpenAPI operationId
            .WithSummary("Get current user profile")
            .Produces<UserProfileDto>(StatusCodes.Status200OK)
            .RequireAuthorization();
    }

    /// <summary>
    /// Register a new user with their first store.
    /// After registration, client should call /login to obtain tokens.
    /// </summary>
    private static async Task<IResult> Register(RegisterUserCommand command, ISender sender)
    {
        var result = await sender.Send(command);

        return result.Match(Results.Created, CustomResults.Problem);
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
