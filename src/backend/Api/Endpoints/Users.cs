using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Users.Common;
using KuyumSmart.Application.Users.Create;
using KuyumSmart.Application.Users.Delete;
using KuyumSmart.Application.Users.GetByTenant;
using KuyumSmart.Application.Users.GetProfile;
using KuyumSmart.Application.Users.Register;
using KuyumSmart.Application.Users.ResetPassword;
using KuyumSmart.Application.Users.Update;
using KuyumSmart.Application.Users.UpdateProfile;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace KuyumSmart.Api.Endpoints;

public class Users : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        // Map Identity API endpoints to a sub-group to avoid conflicts
        // This gives us: POST /api/Users/identity/login, /refresh, etc.
        // We exclude /register since we have our own custom implementation

        // MapIdentityApi provides the following endpoints under the '/identity' subgroup:
        // POST /identity/register - Register a new user
        // POST /identity/login - Login with email/password
        //   → Default (no params):    returns bearer token
        //   → ?useCookies=true:       sets HttpOnly auth cookie  ← browser client uses this
        //   → ?useSessionCookies=true sets non-persistent cookie (clears on browser close)
        // POST /identity/refresh - Refresh the bearer token (not needed with cookie sliding expiration)
        // GET  /identity/confirmEmail - Confirm email address
        // POST /identity/resendConfirmationEmail - Resend confirmation email
        // POST /identity/forgotPassword - Send password reset email
        // POST /identity/resetPassword - Reset password with token
        // POST /identity/manage/2fa - Enable/disable 2FA
        // GET  /identity/manage/info - Get user info (email only)
        // POST /identity/manage/info - Update user info
        var identityGroup = groupBuilder.MapGroup("identity");
        identityGroup.MapIdentityApi<ApplicationUser>();

        // Custom register endpoint - creates user + store in single request
        // Use this instead of /identity/register for client registration
        groupBuilder
            .MapPost(Register, "register")
            .WithName("RegisterUser") // Unique OpenAPI operationId
            .WithSummary("Register a new user with store")
            .Produces(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict) // Email already exists
            .AllowAnonymous();

        // Custom profile endpoint with extended user info
        groupBuilder
            .MapGet(GetProfile, "profile")
            .WithSummary("Get current user profile")
            .Produces<UserProfileDto>(StatusCodes.Status200OK)
            .RequireAuthorization();

        // Logout — clears the auth cookie server-side.
        // MapIdentityApi does not provide a logout endpoint, so this is custom.
        // Fire-and-forget pattern: frontend clears local state first, then calls this.
        // Even if this fails, the cookie will expire via sliding expiration (7 days).
        // AllowAnonymous: cookie does not need to be valid — SignOutAsync works even with an invalid cookie.
        // Adding RequireAuthorization would return 401 → interceptor calls logout() → infinite loop.
        groupBuilder
            .MapPost(Logout, "logout")
            .WithSummary("Logout current user — clears auth cookie")
            .AllowAnonymous();

        // Update profile endpoint
        groupBuilder
            .MapPut(UpdateProfile, "profile")
            .WithSummary("Update current user profile")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .RequireAuthorization();

        // ===== USER MANAGEMENT ENDPOINTS (Admin/SuperAdmin) =====

        groupBuilder
            .MapGet(GetUsersByTenant, "tenant/{tenantId}")
            .WithSummary("Get users for specific tenant (SuperAdmin)")
            .Produces<List<UserProfileDto>>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        // Create user
        groupBuilder
            .MapPost(CreateUser, string.Empty)
            .WithSummary("Create new user (SuperAdmin: any tenant, Admin: own tenant)")
            .Produces<string>(StatusCodes.Status201Created)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        // Update user
        groupBuilder
            .MapPut(UpdateUser, "{id}")
            .WithName("UpdateUser")
            .WithSummary("Update user details")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        // Delete user
        groupBuilder
            .MapDelete(DeleteUser, "{id}")
            .WithName("DeleteUser")
            .WithSummary("Delete user (prevents deleting last admin)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        // Reset user password
        groupBuilder
            .MapPost(ResetUserPassword, "{id}/reset-password")
            .WithName("ResetUserPassword")
            .WithSummary("Reset user password (logs user out from all devices)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);
    }

    /// <summary>
    /// Register a new user with their first store.
    /// After registration, client should call /identity/login?useCookies=true to establish a session.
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

    private static async Task<IResult> UpdateProfile(UpdateUserProfileCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    // ===== USER MANAGEMENT HANDLERS =====

    private static async Task<IResult> GetUsersByTenant(int tenantId, ISender sender)
    {
        var result = await sender.Send(new GetUsersByTenantQuery(tenantId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> CreateUser(CreateUserCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(userId => Results.Created($"/api/users/{userId}", userId), CustomResults.Problem);
    }

    private static async Task<IResult> UpdateUser(string id, UpdateUserCommand command, ISender sender)
    {
        // Bind route parameter
        var updatedCommand = command with
        {
            UserId = id,
        };
        var result = await sender.Send(updatedCommand);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    private static async Task<IResult> DeleteUser(string id, ISender sender)
    {
        var result = await sender.Send(new DeleteUserCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    private static async Task<IResult> ResetUserPassword(string id, ResetUserPasswordCommand command, ISender sender)
    {
        // Bind route parameter
        var updatedCommand = command with
        {
            UserId = id,
        };
        var result = await sender.Send(updatedCommand);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>
    /// Sign out the current user and clear the auth cookie.
    /// Uses SignInManager.SignOutAsync() which calls HttpContext.SignOutAsync(ApplicationScheme)
    /// internally, removing the .KuyumSmart.Auth cookie from the response.
    /// </summary>
    private static async Task<Ok> Logout(SignInManager<ApplicationUser> signInManager)
    {
        await signInManager.SignOutAsync();
        return TypedResults.Ok();
    }
}
