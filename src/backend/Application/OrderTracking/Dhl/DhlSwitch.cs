namespace KuyumSmart.Application.OrderTracking.Dhl;

/// <summary>The tenant's "DHL Excel'i" switch, which every Kargolar read and write asks first.</summary>
internal static class DhlSwitch
{
    /// <summary>Whether the owner has DHL's export on for the tenant; a tenant that never opened the settings has it off.</summary>
    public static async Task<bool> IsOnAsync(IApplicationDbContext context, CancellationToken cancellationToken) =>
        await context.OrderTrackingSettings.AsNoTracking().AnyAsync(s => s.DhlExportOn, cancellationToken);
}
