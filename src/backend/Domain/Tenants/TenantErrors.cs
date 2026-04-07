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

    public static readonly Error MissingContext = Error.Forbidden(
        "Tenant.Access.MissingContext",
        "Tenant context is required for this operation."
    );

    // ============================================================
    // Create Errors
    // ============================================================

    public static readonly Error NameAlreadyExists = Error.Conflict(
        "Tenant.Create.NameAlreadyExists",
        "A tenant with this name already exists."
    );

    // ============================================================
    // Authorization Errors
    // ============================================================

    public static readonly Error TenantContextRequired = Error.Unauthorized(
        "Tenant.Auth.ContextRequired",
        "Tenant context is required for this operation."
    );
}
