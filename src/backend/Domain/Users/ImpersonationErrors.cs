namespace KuyumSmart.Domain.Users;

/// <summary>
/// Domain errors related to user impersonation operations.
/// Following the hierarchical naming convention: {Entity}.{Feature}.{ErrorType}
/// </summary>
public static class ImpersonationErrors
{
    public static readonly Error NotSuperAdmin = Error.Forbidden(
        "Impersonation.Auth.NotSuperAdmin",
        "Only SuperAdmin users can impersonate other users."
    );

    public static readonly Error CannotImpersonateSuperAdmin = Error.Forbidden(
        "Impersonation.Target.IsSuperAdmin",
        "SuperAdmin users cannot be impersonated."
    );

    public static readonly Error UserNotFound = Error.NotFound(
        "Impersonation.Target.NotFound",
        "The target user for impersonation was not found."
    );

    public static readonly Error UserDeleted = Error.Forbidden(
        "Impersonation.Target.Deleted",
        "Cannot impersonate a deleted user."
    );

    public static readonly Error UserHasNoTenant = Error.Forbidden(
        "Impersonation.Target.NoTenant",
        "The target user does not belong to a tenant."
    );

    public static readonly Error TokenGenerationFailed = Error.Problem(
        "Impersonation.Token.GenerationFailed",
        "Authentication token could not be generated."
    );

    public static readonly Error PrincipalCreationFailed = Error.Problem(
        "Impersonation.Principal.CreationFailed",
        "User claims principal could not be created."
    );

    public static readonly Error NotImpersonating = Error.Conflict(
        "Impersonation.Exit.NotImpersonating",
        "This session is not an impersonation session."
    );
}
