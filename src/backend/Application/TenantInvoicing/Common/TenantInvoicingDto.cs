using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.TenantInvoicing.Common;

/// <summary>
/// A shop's invoicing as the platform admin manages it: where its invoices go, and the PayFlex account behind them.
/// Never carries the PayFlex password.
/// </summary>
/// <remarks>
/// The shop's owner sets the rule, the seller and the carrier, and switches the automatic run (<c>InvoicingSettingsDto</c>).
/// The mode and the account are the platform's: the account is the shop's own at PayFlex, opened through Innova, and
/// whether its invoices are real is not for the shop to decide.
/// </remarks>
/// <param name="SelectableModes">
/// The modes the shop's invoices may be moved to as things stand — the answer a mode change would give, asked ahead of it
/// for each: the demo always, a PayFlex mode with an account for its environment, live only where this server issues real
/// invoices. The shop's own mode is among them only while it could be chosen afresh.
/// </param>
/// <param name="LiveAllowed">This server issues real invoices. When false the live mode and a live account are refused.</param>
/// <param name="SellsAtCounter">The shop's plan has the counter: its fişler are numbered from a normal-sale e-Arşiv prefix.</param>
/// <param name="SellsOnline">The shop's plan has the online orders: its invoices are numbered from an internet-sale e-Arşiv prefix.</param>
/// <param name="CanIssueCounter">A fiş's invoice could be issued under the shop's settings now, in its mode, with its account.</param>
/// <param name="CanIssueOnline">An online order's invoice could be issued under the shop's settings now, in its mode, with its account.</param>
/// <param name="AutoIssueEnabled">The owner has the automatic run on — changing the mode switches it off.</param>
public sealed record TenantInvoicingDto(
    InvoicingMode Mode,
    IReadOnlyList<InvoicingMode> SelectableModes,
    PayFlexAccountDto? PayFlexAccount,
    bool LiveAllowed,
    bool SellsAtCounter,
    bool SellsOnline,
    bool CanIssueCounter,
    bool CanIssueOnline,
    bool AutoIssueEnabled
);

/// <summary>The PayFlex account saved for the shop, without its password.</summary>
/// <param name="OnlineEArchivePrefix">The e-Arşiv prefix of its online orders' invoices — an internet-sale prefix. Null when it has none.</param>
/// <param name="CounterEArchivePrefix">The e-Arşiv prefix of its counter sales' invoices — a normal-sale prefix. Null when it has none.</param>
/// <param name="RequiresResave">The saved password will not open on this server — it has to be saved again.</param>
public sealed record PayFlexAccountDto(
    PayFlexEnvironment Environment,
    long InstitutionId,
    string Username,
    string? OnlineEArchivePrefix,
    string? CounterEArchivePrefix,
    string EInvoicePrefix,
    string EInvoiceSenderAlias,
    string EArchiveSenderAlias,
    DateTimeOffset? VerifiedAt,
    bool RequiresResave
);
