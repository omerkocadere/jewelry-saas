using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Users.Common;

public sealed record UserProfileDto
{
    public required int Id { get; init; }
    public required string Email { get; init; }
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public required string FullName { get; init; }
    public string? PhoneNumber { get; init; }
    public IReadOnlyList<string> Roles { get; init; } = [];
    public DateTimeOffset? LastLoginAt { get; init; }

    /// <summary>
    /// The account has been soft-deleted. Only ever true on the "filter by user" pickers, which ask
    /// for deleted accounts on purpose so a leaver who entered half the catalogue stays selectable.
    /// Always false everywhere else — the management grids and the caller's own profile list live
    /// accounts only.
    /// </summary>
    public bool IsDeleted { get; init; }

    // Tenant context
    public int? TenantId { get; init; }
    public string? TenantName { get; init; }

    /// <summary>
    /// True when the current session is an impersonation (SuperAdmin acting as this user).
    /// Frontend uses this to show the impersonation banner without sessionStorage.
    /// </summary>
    public bool IsImpersonating { get; init; }

    /// <summary>
    /// Full name of the SuperAdmin who initiated the impersonation.
    /// Null when the session is not an impersonation.
    /// </summary>
    public string? ImpersonatorName { get; init; }

    /// <summary>
    /// User's explicitly chosen display language. <c>null</c> means no preference saved
    /// — frontend falls back to browser language, then to English.
    /// </summary>
    public string? PreferredLanguage { get; init; }

    /// <summary>
    /// Store assignment for store-scoped roles (StoreStaff, StockOfficer).
    /// Null for TenantAdmin and SuperAdmin.
    /// </summary>
    public int? StoreId { get; init; }

    /// <summary>
    /// Modules enabled by the tenant's plan, decomposed from the <see cref="TenantModules"/> flags into
    /// individual values (a flags combination has no clean representation in a generated client). Sourced from the same
    /// cached snapshot the endpoint-group module gate enforces against, so the frontend menu can never
    /// disagree with the backend gate. Empty for SuperAdmin (no tenant) and tenants without a plan.
    /// </summary>
    public IReadOnlyList<TenantModules> EnabledModules { get; init; } = [];

    /// <summary>
    /// Whether the software enforces MASAK for the user's tenant (the "Uyum" screens and the identification step).
    /// False for SuperAdmin, who has no tenant.
    /// </summary>
    public bool ComplianceEnabled { get; init; }

    /// <summary>
    /// Whether the owner has DHL's export on for the user's tenant, which the side menu's "Kargolar" row waits for. False
    /// without the order panel in the plan, and for SuperAdmin, who has no tenant.
    /// </summary>
    public bool DhlExportOn { get; init; }
}
