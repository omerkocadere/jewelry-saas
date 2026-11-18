namespace KuyumSmart.Domain.Users;

/// <summary>
/// Domain errors related to user operations.
/// Following the hierarchical naming convention: {Entity}.{Feature}.{ErrorType}
/// </summary>
public static class UserErrors
{
    // Registration errors
    public static readonly Error RegistrationDisabled = Error.Forbidden(
        "User.Register.Disabled",
        "Self-registration is currently disabled. Please contact us to get started."
    );

    public static readonly Error EmailAlreadyExists = Error.Conflict(
        "User.Register.EmailAlreadyExists",
        "A user with this email address already exists."
    );

    public static readonly Error CaptchaFailed = Error.Validation(
        "User.Register.CaptchaFailed",
        "Human verification failed. Please try again."
    );

    // Authentication errors
    public static readonly Error Unauthorized = Error.Unauthorized(
        "User.Auth.Unauthorized",
        "User is not authenticated or session is invalid."
    );

    public static readonly Error Forbidden = Error.Forbidden(
        "User.Auth.Forbidden",
        "You do not have permission to access this resource."
    );

    public static readonly Error InvalidCredentials = Error.Unauthorized(
        "User.Auth.InvalidCredentials",
        "Invalid email or password."
    );

    public static readonly Error AccountLockedOut = Error.Unauthorized(
        "User.Auth.AccountLockedOut",
        "Account is locked due to too many failed attempts. Try again later."
    );

    // User lookup errors
    public static Error NotFound(int? id = null) =>
        id.HasValue
            ? Error.NotFound("User.Get.NotFound", "User with ID {0} was not found.", id.Value)
            : Error.NotFound("User.Get.NotFound", "User not found.");

    // Password errors
    public static readonly Error AdminPasswordResetFailed = Error.Failure(
        "User.Password.AdminResetFailed",
        "Password reset by admin failed."
    );

    public static readonly Error CurrentPasswordIncorrect = Error.Validation(
        "User.Password.CurrentPasswordIncorrect",
        "The current password is incorrect."
    );

    public static readonly Error ResetOwnPassword = Error.Forbidden(
        "User.Password.ResetOwn",
        "Your own password is changed from your profile, with your current password."
    );

    public static readonly Error ImpersonatedPasswordChange = Error.Forbidden(
        "User.Password.ImpersonatedChange",
        "A password cannot be changed while acting as its user. Leave the impersonation, then reset it from the platform user list."
    );

    // Profile update errors
    public static readonly Error UpdateFailed = Error.Failure(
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
    public static readonly Error RoleAssignmentFailed = Error.Failure(
        "User.Role.AssignmentFailed",
        "Role could not be assigned to the user."
    );

    public static readonly Error RoleRemovalFailed = Error.Failure(
        "User.Role.RemovalFailed",
        "Role could not be removed from the user."
    );

    // User management errors
    public static readonly Error CannotDeleteLastAdmin = Error.Conflict(
        "User.Delete.LastAdmin",
        "The last admin user of the tenant cannot be deleted."
    );

    public static readonly Error CannotDemoteLastAdmin = Error.Conflict(
        "User.Role.CannotDemoteLastAdmin",
        "The last admin user of the tenant cannot be demoted."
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
