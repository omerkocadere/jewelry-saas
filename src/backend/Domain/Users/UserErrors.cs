namespace KuyumSmart.Domain.Users;

/// <summary>
/// Domain errors related to user operations.
/// Following the hierarchical naming convention: {Entity}.{Feature}.{ErrorType}
/// </summary>
public static class UserErrors
{
    // Registration errors
    public static readonly Error EmailAlreadyExists = Error.Conflict(
        "User.Register.EmailAlreadyExists",
        "A user with this email address already exists."
    );

    public static readonly Error UsernameAlreadyExists = Error.Conflict(
        "User.Register.UsernameAlreadyExists",
        "A user with this username already exists."
    );

    public static readonly Error RegistrationFailed = Error.Problem(
        "User.Register.Failed",
        "User registration failed. Please check your information and try again."
    );

    // Authentication errors
    public static readonly Error InvalidCredentials = Error.Unauthorized(
        "User.Login.InvalidCredentials",
        "Invalid email or password."
    );

    public static readonly Error Unauthorized = Error.Unauthorized(
        "User.Auth.Unauthorized",
        "User is not authenticated or session is invalid."
    );

    public static readonly Error Forbidden = Error.Forbidden(
        "User.Auth.Forbidden",
        "You do not have permission to access this resource."
    );

    public static readonly Error AccountLocked = Error.Forbidden(
        "User.Login.AccountLocked",
        "Account is locked. Please try again later or contact support."
    );

    public static readonly Error AccountInactive = Error.Forbidden(
        "User.Login.AccountInactive",
        "Account is not active. Please contact support."
    );

    public static readonly Error EmailNotConfirmed = Error.Forbidden(
        "User.Login.EmailNotConfirmed",
        "Email address is not confirmed. Please check your email for the confirmation link."
    );

    public static readonly Error TwoFactorRequired = Error.Unauthorized(
        "User.Login.TwoFactorRequired",
        "Two-factor authentication code is required."
    );

    // Token errors
    public static readonly Error InvalidToken = Error.Unauthorized(
        "User.Token.Invalid",
        "The provided token is invalid or expired."
    );

    public static readonly Error RefreshTokenExpired = Error.Unauthorized(
        "User.Token.RefreshExpired",
        "Refresh token has expired. Please log in again."
    );

    public static readonly Error TokenGenerationFailed = Error.Problem(
        "User.Token.GenerationFailed",
        "Authentication token could not be generated."
    );

    // User lookup errors
    public static readonly Error NotFound = Error.NotFound("User.Get.NotFound", "User not found.");

    public static Error NotFoundWithId(int userId) =>
        Error.NotFound("User.Get.NotFoundById", "User with ID {0} was not found.", userId);

    public static readonly Error NotFoundById = Error.NotFound(
        "User.Get.NotFoundById",
        "User with the specified ID was not found."
    );

    public static readonly Error NotFoundByEmail = Error.NotFound(
        "User.Get.NotFoundByEmail",
        "User with the specified email was not found."
    );

    // Password errors
    public static readonly Error PasswordResetFailed = Error.Problem(
        "User.Password.ResetFailed",
        "Password reset failed. Please try again."
    );

    public static readonly Error AdminPasswordResetFailed = Error.Problem(
        "User.AdminPasswordReset.Failed",
        "Password reset by admin failed."
    );

    public static readonly Error PasswordChangeFailed = Error.Problem(
        "User.Password.ChangeFailed",
        "Password change failed. Please make sure your current password is correct."
    );

    public static readonly Error InvalidCurrentPassword = Error.Validation(
        "User.Password.InvalidCurrent",
        "Current password is incorrect."
    );

    // Profile update errors
    public static readonly Error UpdateFailed = Error.Problem(
        "User.Update.Failed",
        "User profile could not be updated."
    );

    public static readonly Error EmailAlreadyInUse = Error.Conflict(
        "User.Update.EmailAlreadyInUse",
        "This email address is already used by another user."
    );

    public static readonly Error InvalidUserType = Error.Validation(
        "User.Update.InvalidUserType",
        "User type mismatch."
    );

    // Role errors
    public static readonly Error RoleNotFound = Error.NotFound(
        "User.Role.NotFound",
        "The specified role was not found."
    );

    public static readonly Error RoleAssignmentFailed = Error.Problem(
        "User.Role.AssignmentFailed",
        "Role could not be assigned to the user."
    );

    public static readonly Error RoleRemovalFailed = Error.Problem(
        "User.Role.RemovalFailed",
        "Role could not be removed from the user."
    );

    public static readonly Error UpdateRoleRemovalFailed = Error.Problem(
        "User.UpdateRole.RemovalFailed",
        "Existing roles could not be removed while updating user role."
    );

    public static readonly Error UpdateRoleAdditionFailed = Error.Problem(
        "User.UpdateRole.AdditionFailed",
        "An error occurred while assigning a new role to the user."
    );

    // Email confirmation errors
    public static readonly Error EmailConfirmationFailed = Error.Problem(
        "User.Email.ConfirmationFailed",
        "Email confirmation failed. The link may have expired."
    );

    public static readonly Error EmailAlreadyConfirmed = Error.Conflict(
        "User.Email.AlreadyConfirmed",
        "Email address is already confirmed."
    );

    // User management errors
    public static readonly Error TenantIdRequired = Error.Validation(
        "User.Create.TenantIdRequired",
        "TenantId is required to create a user."
    );

    public static readonly Error InvalidRole = Error.Validation(
        "User.Create.InvalidRole",
        "Role must be 'User' or 'Admin'."
    );

    public static readonly Error CannotDeleteLastAdmin = Error.Conflict(
        "User.Delete.LastAdmin",
        "The last admin user of the tenant cannot be deleted."
    );

    public static readonly Error CannotDeleteSelf = Error.Forbidden(
        "User.Delete.CannotDeleteSelf",
        "You cannot delete your own account."
    );

    public static readonly Error CannotDeleteLastSuperAdmin = Error.Conflict(
        "User.Delete.LastSuperAdmin",
        "The last SuperAdmin account cannot be deleted."
    );
}
