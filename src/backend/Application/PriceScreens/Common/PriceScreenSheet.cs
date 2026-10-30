using System.ComponentModel;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.PriceScreens;

namespace KuyumSmart.Application.PriceScreens.Common;

/// <summary>A board's settings — the tenant's, and a screen's own — read once and cached until one changes.</summary>
/// <remarks>
/// <para><b>Cached by tag, not by clock.</b> Every open board re-asks on every rate change (or at worst
/// every 5 s), and none of what this reads changes that often. Each entry lives ten minutes and goes the
/// moment what it holds changes — the commands that change them invalidate these tags — so an admin's
/// edit reaches the board on its next tick.</para>
///
/// <para><b>Two entries, not one.</b> The tenant's half — name, logo, currency, the currency notice — is
/// shared by every TV of the tenant and by the app's own board, which has no screen at all; a screen's
/// half is its own. Kept apart, the tenant's half is read once for all of them.</para>
///
/// <para><b>This tenant's screen, or nothing.</b> The tenant filter narrows the screen to the requesting
/// tenant, so a screen id read out of another tenant's cookie finds no row. A missing screen is cached as
/// missing too, until the same tags clear it.</para>
///
/// <para><b>A deleted tenant has no board.</b> Deleting a tenant soft-deletes it and removes its screens, and
/// clears the unprefixed tenants tag — which both halves carry, so neither outlives the deletion. The
/// tenant's half then reads no tenant, and a board refuses rather than throwing on every tick of every stream
/// the tenant still has open.</para>
///
/// <para><b>And what every board asks before it draws</b> — whether the tenant may show one at all, and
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

    /// <summary>
    /// The cache key of the tenant's half, under the tenant's prefix. A key rather than a tag: the tags it is
    /// cleared by come from <see cref="CacheTags"/>, and nothing clears by the key itself.
    /// </summary>
    internal const string TenantHalfKey = "price-board-tenant";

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

        if (screen is null || await TenantAsync(cancellationToken) is not { } tenant)
            return null;

        return new PriceScreenConfig(screen.StoreName, screen.Theme, screen.Announcement, screen.VisibleAssets, tenant);
    }

    /// <returns>The tenant's half, or <c>null</c> when the tenant has been deleted.</returns>
    public async Task<TenantBoardSettings?> TenantAsync(CancellationToken cancellationToken)
    {
        var tenantId = TenantId();

        // A logo or notice change clears the screens' tag, a currency change the settings', and a rename or a
        // deletion — a platform edit — the unprefixed tenants tag, which clears every tenant's half at once.
        return await cache.GetOrCreateAsync(
            CacheTags.ForTenant(tenantId, TenantHalfKey),
            token => new ValueTask<TenantBoardSettings?>(LoadTenantAsync(tenantId, token)),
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
    /// Whether the tenant's boards are dark. A board's requests never pass SubscriptionStatusMiddleware as
    /// the tenant — a TV has no staff session, and a stream outlives the moment it connected — so the pause
    /// is asked here, on every tick, of the same rule the middleware enforces
    /// (<see cref="SubscriptionStatusDto.MayRead"/>): a suspended tenant can still look, so its boards still
    /// show; a tenant down to its payment page cannot.
    /// </summary>
    public async Task<bool> IsPausedAsync(CancellationToken cancellationToken) =>
        !(await subscriptions.GetStatusAsync(TenantId(), cancellationToken)).MayRead();

    /// <summary>
    /// The tenant's logo, signed at draw time rather than cached with the settings: a signature expires
    /// daily, the settings do not.
    /// </summary>
    public string? LogoUrl(TenantBoardSettings tenant) =>
        tenant.LogoKey is { } key ? urlSigner.GetSignedUrl(key) : null;

    /// <summary>The data scope's tenant: the one whose rows the board reads, so the one its cache key names.</summary>
    private int TenantId() =>
        context.DataScope.TenantId
        ?? throw new InvalidOperationException("A price board is only ever read inside its own tenant.");

    private async Task<ScreenRow?> LoadScreenAsync(int screenId, CancellationToken cancellationToken) =>
        await context
            .PriceScreens.AsNoTracking()
            .Where(s => s.Id == screenId)
            .Select(s => new ScreenRow(s.Store!.Name, s.Theme, s.Announcement, s.VisibleAssets))
            .SingleOrDefaultAsync(cancellationToken);

    private async Task<TenantBoardSettings?> LoadTenantAsync(int tenantId, CancellationToken cancellationToken)
    {
        // Deleted: the soft-delete filter hides the row (class remarks).
        var tenant = await context
            .Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new { t.Name, t.LogoImageKey })
            .SingleOrDefaultAsync(cancellationToken);

        if (tenant is null)
            return null;

        // A tenant that predates its settings row reads the row's defaults: lira, and no notes on a board.
        var settings = await context
            .TenantSettings.AsNoTracking()
            .Select(s => new { s.ShowCurrenciesOnPriceScreens, s.PreferredCurrency })
            .SingleOrDefaultAsync(cancellationToken);

        return new TenantBoardSettings(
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
