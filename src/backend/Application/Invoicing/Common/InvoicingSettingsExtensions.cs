using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>What the invoicing settings are asked, beyond what the domain row can answer on its own.</summary>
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

    /// <summary>
    /// An invoice for a sale made at <paramref name="source"/> could be issued under these settings now: what the settings
    /// themselves allow, and what this server and the saved account add to it — a live mode only where live invoices are
    /// issued, and, in a PayFlex mode, a password that opens and an e-Arşiv prefix for where the sale is made. A person's
    /// invoice is always an e-Arşiv one, so without that prefix nothing goes out.
    /// </summary>
    public static bool CanIssueNow(this InvoicingSettings settings, InvoiceSourceKind source, bool liveAllowed, bool passwordOpens) =>
        settings.CanIssue(source).IsSuccess
        && (settings.Mode != InvoicingMode.PayFlexLive || liveAllowed)
        && (
            InvoicingSettings.EnvironmentOf(settings.Mode) is null
            || (passwordOpens && settings.PayFlexAccount?.PrefixFor(InvoiceKind.EArchive, source) is not null)
        );
}
