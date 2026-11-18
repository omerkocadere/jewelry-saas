using KuyumSmart.Application.Subscriptions.Common;

namespace KuyumSmart.Application.Tenants.Common;

/// <summary>
/// Data transfer object for tenant information.
/// </summary>
public record TenantDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string? ContactEmail { get; init; }
    public string? ContactPhone { get; init; }
    public DateTimeOffset Created { get; init; }
    public int StoreCount { get; init; }
    public int UserCount { get; init; }
    public bool IsVip { get; init; }

    /// <summary>Whether the software enforces MASAK for the tenant. Only the platform turns it off.</summary>
    public bool ComplianceEnabled { get; init; } = true;

    /// <summary>
    /// Subscription status snapshot: inactive, with no plan, for a tenant with no subscription on file.
    /// </summary>
    public required SubscriptionStatusDto Subscription { get; init; }
}
