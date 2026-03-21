using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Users.Common;
using KuyumSmart.Application.Users.Create;
using KuyumSmart.Application.Users.CreateSuperAdmin;
using KuyumSmart.Application.Users.Delete;
using KuyumSmart.Application.Users.GetAll;
using KuyumSmart.Application.Users.GetByTenant;
using KuyumSmart.Application.Users.GetProfile;
using KuyumSmart.Application.Users.Register;
using KuyumSmart.Application.Users.ResetPassword;
using KuyumSmart.Application.Users.Update;
using KuyumSmart.Application.Users.UpdateLanguage;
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

        groupBuilder
            .MapPost(Register, "register")
            .WithName("RegisterUser")
            .Produces(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .AllowAnonymous();

        groupBuilder
            .MapGet(GetProfile, "profile")
            .Produces<UserProfileDto>(StatusCodes.Status200OK)
            .RequireAuthorization();

        groupBuilder.MapPost(Logout, "logout").AllowAnonymous();

        groupBuilder.MapPut(UpdateProfile, "profile").Produces(StatusCodes.Status204NoContent).RequireAuthorization();

        groupBuilder
            .MapPatch(UpdateLanguage, "language")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization();

        groupBuilder
            .MapGet(GetUsersByTenant, "tenant/{tenantId}")
            .Produces<List<UserProfileDto>>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapPost(CreateUser, string.Empty)
            .Produces<string>(StatusCodes.Status201Created)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UpdateUser, "{id}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapDelete(DeleteUser, "{id}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapPost(ResetUserPassword, "{id}/reset-password")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapGet(GetAllUsers)
            .Produces<PaginatedList<UserProfileDto>>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapPost(CreateSuperAdmin, "superadmin")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);
    }

    [EndpointName(nameof(Register))]
    [EndpointSummary("Register a new user with store")]
    [EndpointDescription(
        "Creates a new user account with their first store. After registration, client should call /identity/login?useCookies=true to establish a session."
    )]
    private static async Task<IResult> Register(RegisterUserCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Created, CustomResults.Problem);
    }

    [EndpointName(nameof(GetProfile))]
    [EndpointSummary("Get current user profile")]
    [EndpointDescription(
        "Retrieves the current user's profile including FirstName, LastName, and Roles for frontend session management."
    )]
    private static async Task<IResult> GetProfile(ISender sender)
    {
        var result = await sender.Send(new GetUserProfileQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointName(nameof(UpdateProfile))]
    [EndpointSummary("Update current user profile")]
    [EndpointDescription("Updates the current user's profile information.")]
    private static async Task<IResult> UpdateProfile(UpdateUserProfileCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointName(nameof(UpdateLanguage))]
    [EndpointSummary("Update current user's preferred language")]
    [EndpointDescription("Updates only the preferred display language without requiring full profile data.")]
    private static async Task<IResult> UpdateLanguage(UpdateUserLanguageCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    // ===== USER MANAGEMENT HANDLERS =====

    [EndpointName(nameof(GetUsersByTenant))]
    [EndpointSummary("Get users for specific tenant")]
    [EndpointDescription(
        "Retrieves all users belonging to a specific tenant. Accessible by SuperAdmin and TenantAdmin users."
    )]
    private static async Task<IResult> GetUsersByTenant(int tenantId, ISender sender)
    {
        var result = await sender.Send(new GetUsersByTenantQuery(tenantId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointName(nameof(CreateUser))]
    [EndpointSummary("Create new user")]
    [EndpointDescription(
        "Creates a new user account. SuperAdmin can create users for any tenant, TenantAdmin can create users for their own tenant."
    )]
    private static async Task<IResult> CreateUser(CreateUserCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(userId => Results.Created($"/api/users/{userId}", userId), CustomResults.Problem);
    }

    [EndpointName(nameof(UpdateUser))]
    [EndpointSummary("Update user details")]
    [EndpointDescription("Updates user information. Accessible by SuperAdmin and TenantAdmin users.")]
    private static async Task<IResult> UpdateUser(string id, UpdateUserCommand command, ISender sender)
    {
        var updatedCommand = command with { UserId = id };
        var result = await sender.Send(updatedCommand);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointName(nameof(DeleteUser))]
    [EndpointSummary("Delete user")]
    [EndpointDescription(
        "Deletes a user account. Prevents deletion of the last admin user of a tenant. Accessible by SuperAdmin and TenantAdmin users."
    )]
    private static async Task<IResult> DeleteUser(string id, ISender sender)
    {
        var result = await sender.Send(new DeleteUserCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointName(nameof(ResetUserPassword))]
    [EndpointSummary("Reset user password")]
    [EndpointDescription(
        "Resets a user's password and logs them out from all devices. Accessible by SuperAdmin and TenantAdmin users."
    )]
    private static async Task<IResult> ResetUserPassword(string id, ResetUserPasswordCommand command, ISender sender)
    {
        var updatedCommand = command with { UserId = id };
        var result = await sender.Send(updatedCommand);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointName(nameof(Logout))]
    [EndpointSummary("Logout current user")]
    [EndpointDescription("Clears the authentication cookie server-side to log out the current user.")]
    private static async Task<Ok> Logout(SignInManager<ApplicationUser> signInManager)
    {
        await signInManager.SignOutAsync();
        return TypedResults.Ok();
    }

    [EndpointName(nameof(GetAllUsers))]
    [EndpointSummary("Get all users across all tenants")]
    [EndpointDescription("Retrieves paginated list of all users across all tenants. Accessible by SuperAdmin only.")]
    private static async Task<IResult> GetAllUsers(ISender sender, [AsParameters] GetAllUsersQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointName(nameof(CreateSuperAdmin))]
    [EndpointSummary("Create a new SuperAdmin user")]
    [EndpointDescription("Creates a new SuperAdmin user account. Accessible by SuperAdmin only.")]
    private static async Task<IResult> CreateSuperAdmin(CreateSuperAdminCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(userId => Results.Created($"/api/users/{userId}", userId), CustomResults.Problem);
    }
}
