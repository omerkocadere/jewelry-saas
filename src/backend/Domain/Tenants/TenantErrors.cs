namespace KuyumSmart.Domain.Tenants;

/// <summary>
/// Domain errors related to Tenant operations.
/// Error codes follow hierarchical naming: Tenant.{Feature}.{ErrorType}
/// </summary>
public static class TenantErrors
{
    // ============================================================
    // Get/Read Errors
    // ============================================================

    public static readonly Error NotFound = Error.NotFound(
        "Tenant.Get.NotFound",
        "The specified tenant was not found."
    );

    // ============================================================
    // Create Errors
    // ============================================================

    public static readonly Error NameRequired = Error.Validation(
        "Tenant.Create.NameRequired",
        "Tenant name is required."
    );

    public static readonly Error NameAlreadyExists = Error.Conflict(
        "Tenant.Create.NameAlreadyExists",
        "A tenant with this name already exists."
    );

    // ============================================================
    // Update Errors
    // ============================================================

    public static readonly Error CannotDeactivateWithActiveUsers = Error.Problem(
        "Tenant.Update.CannotDeactivateWithActiveUsers",
        "Cannot deactivate a tenant with active users. Please deactivate or remove all users first."
    );

    // ============================================================
    // Delete Errors
    // ============================================================

    public static readonly Error CannotDeleteWithActiveStores = Error.Problem(
        "Tenant.Delete.CannotDeleteWithActiveStores",
        "Cannot delete a tenant with active stores. Please delete all stores first."
    );

    // ============================================================
    // Authorization Errors
    // ============================================================

    public static readonly Error AccessDenied = Error.Forbidden(
        "Tenant.Auth.AccessDenied",
        "You do not have permission to access this tenant's resources."
    );

    public static readonly Error TenantContextRequired = Error.Unauthorized(
        "Tenant.Auth.ContextRequired",
        "Tenant context is required for this operation."
    );
}
