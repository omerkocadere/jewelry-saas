using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>What the invoicing settings are asked, beyond what the domain row can answer on its own.</summary>
public static class InvoicingSettingsExtensions
{
    /// <summary>The one tenant's row, as the caller's scope reads it.</summary>
    /// <remarks>
    /// <b>Every read of one tenant's settings starts here</b>: the whole row (<see cref="InvoicingSettingsService"/>)
    /// and its mode alone (<see cref="GetInvoicingModeAsync"/>). A tenant — its owner's request, or the automatic run's
    /// turn for it — reads through the tenant filter, so another tenant's row is never found. The platform admin, who
    /// manages other tenants' settings and stands in none, reads across tenants narrowed to the one named.
    /// </remarks>
    public static IQueryable<InvoicingSettings> InvoicingSettingsOf(this IApplicationDbContext context, int tenantId) =>
        context.InvoicingSettings.WithinScope().Where(s => s.TenantId == tenantId);

    /// <summary>
    /// The tenant's invoicing mode — the demo when it never saved any settings (<see cref="InvoicingSettingsOf"/>).
    /// </summary>
    /// <remarks>
    /// One column, for a list or a badge that asks nothing else of the settings — as
    /// <c>TenantSettingsExtensions.GetPreferredCurrencyAsync</c> reads a tenant's currency. Whoever needs the row
    /// itself, or anything asked of it, asks <see cref="InvoicingSettingsService"/>.
    /// </remarks>
    public static async Task<InvoicingMode> GetInvoicingModeAsync(
        this IApplicationDbContext context,
        int tenantId,
        CancellationToken cancellationToken
    ) =>
        await context
            .InvoicingSettingsOf(tenantId)
            .Select(s => (InvoicingMode?)s.Mode)
            .FirstOrDefaultAsync(cancellationToken)
        ?? InvoicingMode.Simulation;

    /// <summary>
    /// An invoice for a sale made at <paramref name="source"/> could be issued under these settings now: what the settings
    /// themselves allow, and what this server and the saved account add to it — a live mode only where live invoices are
    /// issued, and, in a PayFlex mode, a password that opens and an e-Arşiv prefix for where the sale is made. Whoever is
    /// not registered for e-Fatura — nearly every buyer — is billed an e-Arşiv, so without that prefix nothing goes out.
    /// </summary>
    public static bool CanIssueNow(
        this InvoicingSettings settings,
        InvoiceSourceKind source,
        bool liveAllowed,
        bool passwordOpens
    ) =>
        settings.CanIssue(source).IsSuccess
        && (settings.Mode != InvoicingMode.PayFlexLive || liveAllowed)
        && (
            InvoicingSettings.EnvironmentOf(settings.Mode) is null
            || (passwordOpens && settings.PayFlexAccount?.PrefixFor(InvoiceKind.EArchive, source) is not null)
        );
}
