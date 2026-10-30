namespace KuyumSmart.Application.Common.Extensions;

/// <summary>One owner for the single-value settings reads: the tenant's currency, and whether MASAK applies to it.</summary>
public static class TenantSettingsExtensions
{
    /// <summary>
    /// The preferred display currency of the shop the context reads, read fresh from the DB so a currency
    /// change takes effect on the next request. Lira when nothing says otherwise: a shop with no settings row
    /// yet, and a scope with no shop — the platform's — whose tenant filter reads no settings row at all.
    /// </summary>
    /// <remarks>
    /// This read used to be hand-rolled at three call sites in two shapes — two of them a
    /// <c>SingleAsync</c> that threw on a missing settings row. One spelling for the single-value
    /// read now, the defensive one. <c>GetTenantSettingsQuery</c> still reads the column itself,
    /// deliberately: it materialises the whole settings row in one query, and going through this
    /// helper there would buy a second round-trip for nothing.
    /// </remarks>
    public static async Task<DisplayCurrency> GetPreferredCurrencyAsync(
        this IApplicationDbContext context,
        CancellationToken cancellationToken
    ) =>
        await context
            .TenantSettings.AsNoTracking()
            .Select(s => (DisplayCurrency?)s.PreferredCurrency)
            .FirstOrDefaultAsync(cancellationToken)
        ?? DisplayCurrency.TRY;

    /// <summary>
    /// Whether the software enforces MASAK for the shop the context reads
    /// (<see cref="TenantSettings.ComplianceEnabled"/>): on unless the platform turned it off, a shop with no settings
    /// row included. That shop is the caller's scope — its own request, or the scope the daily rescan opens for each
    /// card's shop.
    /// </summary>
    public static async Task<bool> IsComplianceEnabledAsync(
        this IApplicationDbContext context,
        CancellationToken cancellationToken
    ) => !await context.TenantSettings.AnyAsync(s => !s.ComplianceEnabled, cancellationToken);
}
