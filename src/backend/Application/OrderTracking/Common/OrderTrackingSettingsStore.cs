using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>A shop's order-tracking settings row — made the first time anything asks for it.</summary>
/// <remarks>
/// Read by the shop named, not through the tenant filter: the sync runs with no session. The new row's
/// <see cref="ITenantEntity.TenantId"/> is set here for the same reason — no interceptor would stamp it.
/// </remarks>
public static class OrderTrackingSettingsStore
{
    /// <summary>How far back web orders are taken when a shop starts: its last month, not its whole history.</summary>
    public static readonly TimeSpan DefaultImportWindow = TimeSpan.FromDays(30);

    public static async Task<OrderTrackingSettings> GetOrCreateAsync(
        IApplicationDbContext context,
        int tenantId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var settings = await context
            .OrderTrackingSettings.IgnoreQueryFilters([QueryFilters.Tenant])
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);
        if (settings is not null)
            return settings;

        settings = OrderTrackingSettings.Start(now - DefaultImportWindow);
        settings.TenantId = tenantId;
        context.OrderTrackingSettings.Add(settings);
        return settings;
    }
}
