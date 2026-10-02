using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>One owner for "which mode does this shop invoice in".</summary>
public static class InvoicingSettingsExtensions
{
    /// <summary>
    /// The shop's invoicing mode — the demo when it never saved any settings. The shop is named, not read from a session:
    /// the automatic run has none, and the tenant filter does not narrow a request without one.
    /// </summary>
    public static async Task<InvoicingMode> GetInvoicingModeAsync(
        this IApplicationDbContext context,
        int tenantId,
        CancellationToken cancellationToken
    ) =>
        await context
            .InvoicingSettings.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(s => s.TenantId == tenantId)
            .Select(s => (InvoicingMode?)s.Mode)
            .FirstOrDefaultAsync(cancellationToken)
        ?? InvoicingMode.Simulation;
}
