using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>What the invoicing settings are asked, beyond what the domain row can answer on its own.</summary>
public static class InvoicingSettingsExtensions
{
    /// <summary>The one shop's row, whoever is asking — the tenant filter set aside, the shop named instead.</summary>
    /// <remarks>
    /// <b>Every read of one shop's settings starts here</b>: the whole row (<see cref="InvoicingSettingsService"/>),
    /// its mode alone (<see cref="GetInvoicingModeAsync"/>), the automatic run's own change. A platform admin has no
    /// shop and the run no session, so the tenant filter narrows neither; a read that named the shop without setting
    /// the filter aside — or the other way round — would be right for an owner and wrong for both of them, and it was
    /// spelled once at each of the three.
    /// </remarks>
    public static IQueryable<InvoicingSettings> OfShop(this IQueryable<InvoicingSettings> settings, int tenantId) =>
        settings.IgnoreQueryFilters([QueryFilters.Tenant]).Where(s => s.TenantId == tenantId);

    /// <summary>
    /// The shop's invoicing mode — the demo when it never saved any settings. The shop is named, not read from a session:
    /// the automatic run has none, and the tenant filter does not narrow a request without one.
    /// </summary>
    /// <remarks>
    /// One column, for a list or a badge that asks nothing else of the settings — as
    /// <c>TenantSettingsExtensions.GetPreferredCurrencyAsync</c> reads a shop's currency. Whoever needs the row itself,
    /// or anything asked of it, asks <see cref="InvoicingSettingsService"/>.
    /// </remarks>
    public static async Task<InvoicingMode> GetInvoicingModeAsync(
        this IApplicationDbContext context,
        int tenantId,
        CancellationToken cancellationToken
    ) =>
        await context
            .InvoicingSettings.OfShop(tenantId)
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
