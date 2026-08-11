using KuyumSmart.Application.Users.Common;
using KuyumSmart.Application.Users.Create;
using KuyumSmart.Application.Users.CreateSuperAdmin;
using KuyumSmart.Application.Users.Delete;
using KuyumSmart.Application.Users.GetAll;
using KuyumSmart.Application.Users.GetByTenant;
using KuyumSmart.Application.Users.GetProfile;
using KuyumSmart.Application.Users.Login;
using KuyumSmart.Application.Users.Register;
using KuyumSmart.Application.Users.ResetPassword;
using KuyumSmart.Application.Users.Search;
using KuyumSmart.Application.Users.Update;
using KuyumSmart.Application.Users.UpdateLanguage;
using KuyumSmart.Application.Users.UpdateProfile;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace KuyumSmart.Api.Endpoints;

public class Users : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // ── Identity sub-group ────────────────────────────────────────────────────
        // Provides: forgotPassword, resetPassword, confirmEmail, resendConfirmationEmail,
        // manage/2fa, manage/info, refresh.
        // POST /identity/login and POST /identity/register are blocked — use the
        // custom endpoints below which handle SessionVersion and tenant setup.
        // The rate-limit policy is path-aware (see SecurityExtensions.SensitiveEmailRateLimitPolicy):
        // it only throttles the two email-sending endpoints (forgotPassword, resendConfirmationEmail)
        // against inbox-bombing; all other Identity endpoints pass through unthrottled.
        var identityGroup = groupBuilder
            .MapGroup("identity")
            .RequireRateLimiting(SecurityExtensions.SensitiveEmailRateLimitPolicy);
        identityGroup
            .MapIdentityApi<ApplicationUser>()
            .AddEndpointFilter(
                async (context, next) =>
                {
                    var req = context.HttpContext.Request;
                    if (req.Method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                    {
                        // Trim trailing slash before comparison to prevent bypass via
                        // '/identity/login/' (trailing slash variant).
                        var path = req.Path.Value?.TrimEnd('/');
                        if (path?.EndsWith("/login", StringComparison.OrdinalIgnoreCase) == true)
                            return Results.Problem(
                                title: "Endpoint Disabled",
                                detail: "Use POST /api/Users/login instead.",
                                statusCode: StatusCodes.Status410Gone
                            );
                        if (path?.EndsWith("/register", StringComparison.OrdinalIgnoreCase) == true)
                            return Results.Problem(
                                title: "Endpoint Disabled",
                                detail: "Use POST /api/Users/register instead.",
                                statusCode: StatusCodes.Status410Gone
                            );
                    }
                    return await next(context);
                }
            );

        // ── Anonymous ─────────────────────────────────────────────────────────────
        var anonGroup = groupBuilder.MapGroup(string.Empty).AllowAnonymous();

        anonGroup
            .MapPost(Register, "register")
            .WithName("RegisterUser")
            .Produces(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(SecurityExtensions.RegisterRateLimitPolicy);

        anonGroup.MapPost(Logout, "logout");

        anonGroup
            .MapPost(Login, "login")
            .WithName("LoginUser")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(SecurityExtensions.LoginRateLimitPolicy);

        // ── Authenticated (any role) ──────────────────────────────────────────────
        var authGroup = groupBuilder.MapGroup(string.Empty).RequireAuthorization();

        authGroup.MapGet(GetProfile, "profile").Produces<UserProfileDto>(StatusCodes.Status200OK);

        authGroup.MapPut(UpdateProfile, "profile").Produces(StatusCodes.Status204NoContent);

        authGroup
            .MapPatch(UpdateLanguage, "language")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // ── TenantAdmin only ──────────────────────────────────────────────────────
        var tenantAdminGroup = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        tenantAdminGroup.MapPost(CreateUser, string.Empty).Produces<string>(StatusCodes.Status201Created);

        // ── CanManageStore + SuperAdmin ───────────────────────────────────────────
        var canManageStoreGroup = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.CanManageStoreOrSuperAdminPolicy);

        canManageStoreGroup
            .MapGet(GetUsersByTenant, "tenant/{tenantId}")
            .Produces<List<UserProfileDto>>(StatusCodes.Status200OK);

        // ── TenantAdmin or SuperAdmin ─────────────────────────────────────────────
        var tenantAdminOrSuperGroup = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        tenantAdminOrSuperGroup
            .MapPut(UpdateUser, "{id}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        tenantAdminOrSuperGroup
            .MapDelete(DeleteUser, "{id}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status409Conflict);

        tenantAdminOrSuperGroup
            .MapPost(ResetUserPassword, "{id}/reset-password")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // ── SuperAdmin only ───────────────────────────────────────────────────────
        var superAdminGroup = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        superAdminGroup.MapGet(SearchUsers, "search").Produces<List<UserSearchDto>>(StatusCodes.Status200OK);

        superAdminGroup.MapGet(GetAllUsers).Produces<PaginatedList<UserProfileDto>>(StatusCodes.Status200OK);

        superAdminGroup
            .MapPost(CreateSuperAdmin, "superadmin")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    [EndpointSummary("Register a new user with store")]
    [EndpointDescription(
        "Creates a new user account with their first store. After registration, client should call /identity/login?useCookies=true to establish a session."
    )]
    private static async Task<IResult> Register(RegisterUserCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Created, CustomResults.Problem);
    }

    [EndpointSummary("Search users in the current tenant (autocomplete)")]
    [EndpointDescription(
        "Returns up to 20 users matching the optional search term. "
            + "Scoped to the caller's tenant; SuperAdmins see users across all tenants."
    )]
    private static async Task<IResult> SearchUsers(ISender sender, string? term)
    {
        var result = await sender.Send(new SearchUsersQuery(term));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Get current user profile")]
    [EndpointDescription(
        "Retrieves the current user's profile including FirstName, LastName, and Roles for frontend session management."
    )]
    private static async Task<IResult> GetProfile(ISender sender)
    {
        var result = await sender.Send(new GetUserProfileQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Update current user profile")]
    [EndpointDescription("Updates the current user's profile information.")]
    private static async Task<IResult> UpdateProfile(UpdateUserProfileCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Update current user's preferred language")]
    [EndpointDescription("Updates only the preferred display language without requiring full profile data.")]
    private static async Task<IResult> UpdateLanguage(UpdateUserLanguageCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    // ===== USER MANAGEMENT HANDLERS =====

    [EndpointSummary("Get users for specific tenant")]
    [EndpointDescription(
        "Retrieves all users belonging to a specific tenant. Accessible by roles that can manage store operations. "
            + "Pass includeDeleted=true to also return soft-deleted accounts, flagged with isDeleted — "
            + "the 'filter by user' pickers need them so a departed colleague stays selectable."
    )]
    private static async Task<IResult> GetUsersByTenant(int tenantId, bool? includeDeleted, ISender sender)
    {
        var result = await sender.Send(new GetUsersByTenantQuery(tenantId, includeDeleted ?? false));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Create new user")]
    [EndpointDescription(
        "Creates a new user account. SuperAdmin can create users for any tenant, TenantAdmin can create users for their own tenant."
    )]
    private static async Task<IResult> CreateUser(CreateUserCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(userId => Results.Created($"/api/users/{userId}", userId), CustomResults.Problem);
    }

    [EndpointSummary("Update user details")]
    [EndpointDescription("Updates user information. Accessible by SuperAdmin and TenantAdmin users.")]
    private static async Task<IResult> UpdateUser(string id, UpdateUserCommand command, ISender sender)
    {
        var updatedCommand = command with { UserId = id };
        var result = await sender.Send(updatedCommand);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Delete user")]
    [EndpointDescription(
        "Deletes a user account. Prevents deletion of the last admin user of a tenant. Accessible by SuperAdmin and TenantAdmin users."
    )]
    private static async Task<IResult> DeleteUser(string id, ISender sender)
    {
        var result = await sender.Send(new DeleteUserCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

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

    [EndpointSummary("Logout current user")]
    [EndpointDescription("Clears the authentication cookie server-side to log out the current user.")]
    private static async Task<Ok> Logout(SignInManager<ApplicationUser> signInManager)
    {
        await signInManager.SignOutAsync();
        return TypedResults.Ok();
    }

    [EndpointSummary("Login")]
    [EndpointDescription(
        "Validates credentials, increments SessionVersion (invalidating other active sessions), and sets a persistent auth cookie."
    )]
    private static async Task<IResult> Login(LoginCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Get all users across all tenants")]
    [EndpointDescription("Retrieves paginated list of all users across all tenants. Accessible by SuperAdmin only.")]
    private static async Task<IResult> GetAllUsers(ISender sender, [AsParameters] GetAllUsersQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Create a new SuperAdmin user")]
    [EndpointDescription("Creates a new SuperAdmin user account. Accessible by SuperAdmin only.")]
    private static async Task<IResult> CreateSuperAdmin(CreateSuperAdminCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(userId => Results.Created($"/api/users/{userId}", userId), CustomResults.Problem);
    }
}
