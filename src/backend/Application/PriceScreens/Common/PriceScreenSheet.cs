using System.ComponentModel;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.PriceScreens;

namespace KuyumSmart.Application.PriceScreens.Common;

/// <summary>A board's settings — the shop's, and a screen's own — read once and cached until one changes.</summary>
/// <remarks>
/// <para><b>Cached by tag, not by clock.</b> Every open board re-asks on every rate change (or at worst
/// every 5 s), and none of what this reads changes that often. Each entry lives ten minutes and goes the
/// moment what it holds changes — the commands that change them invalidate these tags — so an admin's
/// edit reaches the board on its next tick.</para>
///
/// <para><b>Two entries, not one.</b> The shop's half — name, logo, currency, the currency notice — is
/// shared by every TV of the shop and by the app's own board, which has no screen at all; a screen's
/// half is its own. Kept apart, the shop's half is read once for all of them.</para>
///
/// <para><b>This shop's screen, or nothing.</b> The tenant filter narrows the screen to the requesting
/// shop, so a screen id read out of another shop's cookie finds no row. A missing screen is cached as
/// missing too, until the same tags clear it.</para>
///
/// <para><b>A deleted shop has no board.</b> Deleting a shop soft-deletes it and removes its screens, and
/// clears the unprefixed tenants tag — which both halves carry, so neither outlives the deletion. The
/// shop's half then reads no shop, and a board refuses rather than throwing on every tick of every stream
/// the shop still has open.</para>
///
/// <para><b>And what every board asks before it draws</b> — whether the shop may show one at all, and
/// its logo's link — so a TV and the app's own board cannot answer those two differently.</para>
/// </remarks>
internal sealed class PriceScreenSheet(
    IApplicationDbContext context,
    ICacheService cache,
    ISubscriptionStatusService subscriptions,
    ICloudFrontSigningService urlSigner
)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    public async Task<PriceScreenConfig?> ForAsync(int screenId, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();

        var screen = await cache.GetOrCreateAsync(
            CacheTags.ForTenant(tenantId, $"price-screen:{screenId}"),
            token => new ValueTask<ScreenRow?>(LoadScreenAsync(screenId, token)),
            [
                CacheTags.All,
                CacheTags.Tenants,
                CacheTags.ForTenant(tenantId, CacheTags.PriceScreens),
                CacheTags.ForTenant(tenantId, CacheTags.Stores),
            ],
            Lifetime,
            cancellationToken
        );

        if (screen is null || await ShopAsync(cancellationToken) is not { } shop)
            return null;

        return new PriceScreenConfig(screen.StoreName, screen.Theme, screen.Announcement, screen.VisibleAssets, shop);
    }

    /// <returns>The shop's half, or <c>null</c> when the shop has been deleted.</returns>
    public async Task<ShopBoardSettings?> ShopAsync(CancellationToken cancellationToken)
    {
        var tenantId = TenantId();

        // A logo or notice change clears the screens' tag, a currency change the settings', and a rename or a
        // deletion — a platform edit — the unprefixed tenants tag, which clears every shop's half at once.
        return await cache.GetOrCreateAsync(
            CacheTags.ForTenant(tenantId, "price-board-shop"),
            token => new ValueTask<ShopBoardSettings?>(LoadShopAsync(tenantId, token)),
            [
                CacheTags.All,
                CacheTags.Tenants,
                CacheTags.ForTenant(tenantId, CacheTags.PriceScreens),
                CacheTags.ForTenant(tenantId, CacheTags.TenantSettings),
            ],
            Lifetime,
            cancellationToken
        );
    }

    /// <summary>
    /// Whether the shop's boards are dark. A board's requests never pass SubscriptionStatusMiddleware as
    /// the shop — a TV has no staff session, and a stream outlives the moment it connected — so the pause
    /// is asked here, on every tick, of the same rule the middleware enforces
    /// (<see cref="SubscriptionStatusDto.MayRead"/>): a suspended shop can still look, so its boards still
    /// show; a shop down to its payment page cannot.
    /// </summary>
    public async Task<bool> IsPausedAsync(CancellationToken cancellationToken) =>
        !(await subscriptions.GetStatusAsync(TenantId(), cancellationToken)).MayRead();

    /// <summary>
    /// The shop's logo, signed at draw time rather than cached with the settings: a signature expires
    /// daily, the settings do not.
    /// </summary>
    public string? LogoUrl(ShopBoardSettings shop) => shop.LogoKey is { } key ? urlSigner.GetSignedUrl(key) : null;

    /// <summary>The data scope's shop: the one whose rows the board reads, so the one its cache key names.</summary>
    private int TenantId() =>
        context.DataScope.ShopId
        ?? throw new InvalidOperationException("A price board is only ever read inside its own shop.");

    private async Task<ScreenRow?> LoadScreenAsync(int screenId, CancellationToken cancellationToken) =>
        await context
            .PriceScreens.AsNoTracking()
            .Where(s => s.Id == screenId)
            .Select(s => new ScreenRow(s.Store!.Name, s.Theme, s.Announcement, s.VisibleAssets))
            .SingleOrDefaultAsync(cancellationToken);

    private async Task<ShopBoardSettings?> LoadShopAsync(int tenantId, CancellationToken cancellationToken)
    {
        // Deleted: the soft-delete filter hides the row (class remarks).
        var tenant = await context
            .Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new { t.Name, t.LogoImageKey })
            .SingleOrDefaultAsync(cancellationToken);

        if (tenant is null)
            return null;

        // A shop that predates its settings row reads the row's defaults: lira, and no notes on a board.
        var settings = await context
            .TenantSettings.AsNoTracking()
            .Select(s => new { s.ShowCurrenciesOnPriceScreens, s.PreferredCurrency })
            .SingleOrDefaultAsync(cancellationToken);

        return new ShopBoardSettings(
            tenant.Name,
            tenant.LogoImageKey,
            settings?.ShowCurrenciesOnPriceScreens ?? false,
            settings?.PreferredCurrency ?? DisplayCurrency.TRY
        );
    }

    /// <summary>A screen's own half, flattened so it caches as plain data — and immutable, so every tick reads the one copy.</summary>
    [ImmutableObject(true)]
    internal sealed record ScreenRow(
        string StoreName,
        PriceScreenTheme Theme,
        string? Announcement,
        List<string> VisibleAssets
    );
}
