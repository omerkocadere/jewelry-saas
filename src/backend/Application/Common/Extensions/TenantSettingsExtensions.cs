namespace KuyumSmart.Application.Common.Extensions;

/// <summary>One owner for the single-value settings reads: the tenant's currency, and whether MASAK applies to it.</summary>
public static class TenantSettingsExtensions
{
    /// <summary>
    /// The tenant's preferred display currency, read fresh from the DB so a currency change takes
    /// effect on the next request. Lira when nothing says otherwise: a tenant with no settings row
    /// yet, and SuperAdmin — who has no tenant, and for whom the unfiltered <c>TenantSettings</c>
    /// set would otherwise hand back an arbitrary tenant's row.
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
        ICurrentUser currentUser,
        CancellationToken cancellationToken
    )
    {
        if (!currentUser.TenantId.HasValue)
            return DisplayCurrency.TRY;

        return await context
                .TenantSettings.AsNoTracking()
                .Select(s => (DisplayCurrency?)s.PreferredCurrency)
                .FirstOrDefaultAsync(cancellationToken)
            ?? DisplayCurrency.TRY;
    }

    /// <summary>
    /// Whether the software enforces MASAK for <paramref name="tenantId"/> (<see cref="TenantSettings.ComplianceEnabled"/>):
    /// on unless the platform turned it off, a shop with no settings row included. The shop is named, not read from the
    /// session — the daily rescan has none — so the tenant filter is lifted.
    /// </summary>
    public static async Task<bool> IsComplianceEnabledAsync(
        this IApplicationDbContext context,
        int tenantId,
        CancellationToken cancellationToken
    ) =>
        !await context
            .TenantSettings.IgnoreQueryFilters([QueryFilters.Tenant])
            .AnyAsync(s => s.TenantId == tenantId && !s.ComplianceEnabled, cancellationToken);
}
