using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>A shop's order-tracking settings row — made the first time anything asks for it.</summary>
/// <remarks>
/// Asked in the shop's own scope — its owner's request, or the sync's turn for it: the tenant filter finds the shop's
/// row, and the save stamps a new one with the shop.
/// </remarks>
public static class OrderTrackingSettingsStore
{
    /// <summary>How far back web orders are taken when a shop starts: its last month, not its whole history.</summary>
    public static readonly TimeSpan DefaultImportWindow = TimeSpan.FromDays(30);

    public static async Task<OrderTrackingSettings> GetOrCreateAsync(
        IApplicationDbContext context,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var settings = await context.OrderTrackingSettings.FirstOrDefaultAsync(cancellationToken);
        if (settings is not null)
            return settings;

        settings = OrderTrackingSettings.Start(now - DefaultImportWindow);
        context.OrderTrackingSettings.Add(settings);
        return settings;
    }
}
