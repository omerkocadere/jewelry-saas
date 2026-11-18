using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Application.Common.Options;

/// <summary>
/// The server's say over the tenants' invoicing: whether real invoices may be issued at all, where PayFlex is, and the
/// automatic run.
/// </summary>
/// <remarks>
/// <para><b><see cref="AllowLive"/> is the one switch no tenant can turn.</b> Off, no live invoice is issued and
/// nothing is written back to ikas, whatever a tenant's settings say — the test database is restored from production
/// and would otherwise carry a tenant's live mode with it. A startup check refuses it outside Production.</para>
/// <para>PayFlex's addresses are here and never in a tenant's settings: a tenant chooses test or live, not where its
/// password is sent.</para>
/// </remarks>
public sealed class InvoicingOptions
{
    public const string SectionName = "Invoicing";

    /// <summary>Real invoices may be issued, and recorded on the orders in ikas. Production only.</summary>
    public bool AllowLive { get; init; }

    /// <summary>PayFlex's test environment — invoices that never reach GİB.</summary>
    [Required, Url]
    public string PayFlexTestUrl { get; init; } = "https://efaturatest.innova.com.tr/ClientInterfaceService";

    [Required, Url]
    public string PayFlexLiveUrl { get; init; } = "https://efatura.innova.com.tr/ClientInterfaceService";

    /// <summary>How long one PayFlex call may take. A send that runs out is an invoice whose outcome is unknown.</summary>
    [Range(typeof(TimeSpan), "00:00:05", "00:05:00")]
    public TimeSpan PayFlexTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>The automatic run, for every tenant at once. Off stops it without touching a tenant's own
    /// switch.</summary>
    public bool AutoIssueEnabled { get; init; } = true;

    /// <summary>
    /// How many tenants are invoiced at once — the workers of the Hangfire server that serves only the invoicing queue.
    /// A tenant's own invoices go one at a time whatever this is (PayFlex numbers them in turn); more workers only let
    /// more tenants run side by side, and each tenant's account, its own at PayFlex, is served by the same PayFlex
    /// service, whose limits are Innova's to name (docs/marketplace/PAYFLEX-EINVOICE-NOTES.md §9.1). Read at startup.
    /// </summary>
    [Range(1, 20)]
    public int AutoIssueWorkers { get; init; } = 4;
}
