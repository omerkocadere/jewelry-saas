namespace KuyumSmart.Application.PriceScreens.Common;

/// <summary>A screen's own settings and the shop around it, read once and cached until one changes.</summary>
/// <remarks>
/// <para><b>Cached by tag, not by clock.</b> Every open screen re-asks on every rate change (or at
/// worst every 5 s), and none of what this reads changes that often. The entry lives ten minutes and
/// goes the moment the screen, the shop's settings or its stores change — the commands that change them
/// invalidate these tags — so an admin's edit reaches the TV on its next tick.</para>
///
/// <para><b>This shop's screen, or nothing.</b> The tenant filter narrows the screen to the requesting
/// shop, so a screen id read out of another shop's cookie finds no row. A missing screen is cached as
/// missing too, until the same tags clear it.</para>
/// </remarks>
internal sealed class PriceScreenSheet(IApplicationDbContext context, ICacheService cache, ICurrentUser currentUser)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    public async Task<PriceScreenConfig?> ForAsync(int screenId, CancellationToken cancellationToken)
    {
        var tenantId =
            currentUser.TenantId
            ?? throw new InvalidOperationException("A price screen is only ever read inside its own shop.");

        return await cache.GetOrCreateAsync(
            CacheTags.ForTenant(tenantId, $"price-screen:{screenId}"),
            token => new ValueTask<PriceScreenConfig?>(LoadAsync(screenId, tenantId, token)),
            [
                CacheTags.All,
                CacheTags.ForTenant(tenantId, CacheTags.PriceScreens),
                CacheTags.ForTenant(tenantId, CacheTags.TenantSettings),
                CacheTags.ForTenant(tenantId, CacheTags.Stores),
            ],
            Lifetime,
            cancellationToken
        );
    }

    private async Task<PriceScreenConfig?> LoadAsync(int screenId, int tenantId, CancellationToken cancellationToken)
    {
        var screen = await context
            .PriceScreens.AsNoTracking()
            .Where(s => s.Id == screenId)
            .Select(s => new
            {
                s.Id,
                StoreName = s.Store!.Name,
                s.Theme,
                s.Announcement,
                s.VisibleAssets,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (screen is null)
            return null;

        var tenant = await context
            .Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new { t.Name, t.LogoImageKey })
            .SingleAsync(cancellationToken);

        // A shop that predates its settings row reads the row's defaults: lira, and no notes on screen.
        var settings = await context
            .TenantSettings.AsNoTracking()
            .Select(s => new { s.ShowCurrenciesOnPriceScreens, s.PreferredCurrency })
            .SingleOrDefaultAsync(cancellationToken);

        return new PriceScreenConfig(
            screen.Id,
            tenant.Name,
            screen.StoreName,
            tenant.LogoImageKey,
            screen.Theme,
            screen.Announcement,
            screen.VisibleAssets,
            settings?.ShowCurrenciesOnPriceScreens ?? false,
            settings?.PreferredCurrency ?? DisplayCurrency.TRY
        );
    }
}
