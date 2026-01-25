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
    public DateTimeOffset? LastModified { get; init; }
    public int StoreCount { get; init; }
    public int UserCount { get; init; }

    /// <summary>
    /// Current active subscription (null if no subscription exists)
    /// </summary>
    public SubscriptionStatusDto? Subscription { get; init; }
}
