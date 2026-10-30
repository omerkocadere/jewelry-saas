namespace KuyumSmart.Domain.Invoicing;

/// <summary>
/// Domain errors for invoicing the tenant's sales — online orders and counter fişler (e-Arşiv / e-Fatura through PayFlex).
/// Pattern: {Entity}.{Feature}.{ErrorType}. DeveloperMessage is English (localized via AppTranslations by Code).
/// </summary>
/// <remarks>
/// None of these is a 401: the frontend reads any 401 as "your session ended" and signs the user out. PayFlex refusing
/// the tenant's account is a 409 the screen explains.
/// </remarks>
public static class InvoicingErrors
{
    // ─── Settings ─────────────────────────────────────────────────────────────
    public static readonly Error SettingsIncomplete = Error.Conflict(
        "Invoicing.Settings.Incomplete",
        "Complete the invoicing settings before issuing invoices."
    );

    /// <summary>Live invoicing is switched off on this server — the one switch no tenant can turn.</summary>
    public static readonly Error LiveLocked = Error.Conflict(
        "Invoicing.Settings.LiveLocked",
        "Live invoicing is not enabled on this server."
    );

    /// <summary>The tenant's mode is not the one the owner confirmed the invoice in — another tab or admin moved it.</summary>
    public static readonly Error ModeChanged = Error.Conflict(
        "Invoicing.Settings.ModeChanged",
        "The tenant's invoicing mode has changed since this was opened. Look at it again before issuing."
    );

    // ─── PayFlex account ──────────────────────────────────────────────────────
    /// <summary>The mode asks PayFlex, and no account for its environment is saved.</summary>
    public static readonly Error PayFlexAccountMissing = Error.Conflict(
        "Invoicing.PayFlex.AccountMissing",
        "Save a PayFlex account for this environment first."
    );

    /// <summary>PayFlex refused the account typed on the form — nothing was saved.</summary>
    public static readonly Error PayFlexInvalidCredentials = Error.Problem(
        "Invoicing.PayFlex.InvalidCredentials",
        "PayFlex did not accept this institution code, user name and password."
    );

    /// <summary>A prefix typed on the form is not one PayFlex has for the institution — nothing was saved.</summary>
    public static Error PayFlexUnknownPrefix(string prefix) =>
        Error.Problem(
            "Invoicing.PayFlex.UnknownPrefix",
            "PayFlex has no invoice prefix '{0}' for this institution.",
            prefix
        );

    /// <summary>
    /// The e-Arşiv prefix PayFlex has, but not for internet sales: PayFlex keeps e-Arşiv prefixes apart for normal and
    /// internet sales, and an online order is an internet sale.
    /// </summary>
    public static Error PayFlexPrefixNotForInternetSales(string prefix) =>
        Error.Problem(
            "Invoicing.PayFlex.PrefixNotForInternetSales",
            "PayFlex has the prefix '{0}', but not as an e-Arşiv internet-sale prefix.",
            prefix
        );

    /// <summary>
    /// The e-Arşiv prefix PayFlex has, but for internet sales: a sale rung up at the counter is a normal sale, and PayFlex
    /// refuses one numbered from an internet-sale prefix.
    /// </summary>
    public static Error PayFlexPrefixNotForCounterSales(string prefix) =>
        Error.Problem(
            "Invoicing.PayFlex.PrefixNotForCounterSales",
            "PayFlex has the prefix '{0}', but not as an e-Arşiv normal-sale prefix.",
            prefix
        );

    /// <summary>The account has no e-Arşiv prefix to number a counter sale's invoice from.</summary>
    public static readonly Error PayFlexCounterPrefixMissing = Error.Conflict(
        "Invoicing.PayFlex.CounterPrefixMissing",
        "The PayFlex account has no e-Arşiv prefix for counter sales. Add one to the account."
    );

    /// <summary>The account has no e-Arşiv prefix to number an online order's invoice from.</summary>
    public static readonly Error PayFlexOnlinePrefixMissing = Error.Conflict(
        "Invoicing.PayFlex.OnlinePrefixMissing",
        "The PayFlex account has no e-Arşiv prefix for internet sales. Add one to the account."
    );

    /// <summary>The e-Fatura prefix PayFlex has, but as an e-Arşiv one.</summary>
    public static Error PayFlexPrefixNotEInvoice(string prefix) =>
        Error.Problem(
            "Invoicing.PayFlex.PrefixNotEInvoice",
            "PayFlex has the prefix '{0}', but not as an e-Fatura prefix.",
            prefix
        );

    /// <summary>The saved account stopped working — its password changed at PayFlex.</summary>
    public static readonly Error PayFlexCredentialsRejected = Error.Conflict(
        "Invoicing.PayFlex.CredentialsRejected",
        "PayFlex no longer accepts the saved account. Save it again."
    );

    /// <summary>PayFlex refused the account's sender unit for this kind of invoice — the account's fault, not the sale's.</summary>
    public static Error PayFlexSenderUnitRejected(string senderUnit) =>
        Error.Conflict(
            "Invoicing.PayFlex.SenderUnitRejected",
            "PayFlex does not accept the sender unit '{0}' for this kind of invoice.",
            senderUnit
        );

    /// <summary>The saved password will not open under this server's key — a database restored from elsewhere.</summary>
    public static readonly Error PayFlexCredentialsUnreadable = Error.Conflict(
        "Invoicing.PayFlex.CredentialsUnreadable",
        "The saved PayFlex password cannot be read on this server. Save the account again."
    );

    /// <summary>
    /// The invoice went out through another PayFlex account than the one saved now: only that one can say what became of
    /// it, and another's "never heard of it" would open the sale to a second invoice.
    /// </summary>
    public static readonly Error PayFlexAccountChanged = Error.Conflict(
        "Invoicing.PayFlex.AccountChanged",
        "This invoice was sent through another PayFlex account. Only that account can tell what became of it."
    );

    public static readonly Error PayFlexUnavailable = Error.ServiceUnavailable(
        "Invoicing.PayFlex.Unavailable",
        "PayFlex could not be reached. Try again shortly."
    );

    /// <summary>PayFlex refused the invoice itself. Its reason is passed on, any identity number in it masked.</summary>
    public static Error PayFlexRejected(string reason) =>
        Error.Conflict("Invoicing.PayFlex.Rejected", "PayFlex rejected the invoice: {0}", reason);

    // ─── Any invoice ──────────────────────────────────────────────────────────
    public static readonly Error AlreadyInvoiced = Error.Conflict(
        "Invoicing.Invoice.AlreadyIssued",
        "Its invoice has already been issued."
    );

    /// <summary>An attempt is under way, or its outcome is not known yet: it is settled before anything is sent again.</summary>
    public static readonly Error InProgress = Error.Conflict(
        "Invoicing.Invoice.InProgress",
        "Its invoice is being issued. Check its status shortly."
    );

    public static Error UnsupportedCurrency(string currencyCode) =>
        Error.Conflict(
            "Invoicing.Invoice.UnsupportedCurrency",
            "Only sales in Turkish lira are invoiced; this one is in {0}.",
            currencyCode
        );

    public static readonly Error NothingToInvoice = Error.Conflict(
        "Invoicing.Invoice.NothingToInvoice",
        "There is nothing to invoice: the total is zero."
    );

    public static readonly Error NotInvoiced = Error.NotFound(
        "Invoicing.Invoice.NotFound",
        "It has no invoice from KuyumSmart."
    );

    // ─── Online orders ────────────────────────────────────────────────────────
    /// <summary>ikas records an invoice on the order — cut elsewhere, so ours would be a second one.</summary>
    public static readonly Error InvoicedInIkas = Error.Conflict(
        "Invoicing.Order.InvoicedInIkas",
        "ikas already records an invoice on this order."
    );

    /// <summary>ikas cancelled or refunded the whole order, or is asked to: there is nothing to invoice.</summary>
    public static readonly Error OrderCancelled = Error.Conflict(
        "Invoicing.Order.Cancelled",
        "A cancelled or refunded order is not invoiced."
    );

    /// <summary>
    /// ikas cancelled or refunded part of the order. The rest still needs its invoice, but not from here: ikas leaves the
    /// total as it was, and how its shipping and discounts fall on the lines that stand is not ours to guess.
    /// </summary>
    public static readonly Error OrderPartlyClosed = Error.Conflict(
        "Invoicing.Order.PartlyClosed",
        "Part of this order was cancelled or refunded; the rest is not invoiced from here. Invoice it elsewhere and mark it so."
    );

    /// <summary>"Invoiced elsewhere" is for an order still without an invoice — refused, unissuable or held — and no other.</summary>
    public static readonly Error NotUnresolved = Error.Conflict(
        "Invoicing.Order.NotUnresolved",
        "Only an order left without an invoice can be marked as invoiced elsewhere."
    );

    /// <summary>"Şimdilik kesme" is for an order left without an invoice and on the list — refused, or unissuable — and no other.</summary>
    public static readonly Error NotDeferrable = Error.Conflict(
        "Invoicing.Order.NotDeferrable",
        "Only an order left without an invoice can be held."
    );

    /// <summary>"Hallettim" is for an order ikas cancelled or refunded whose sent invoice is still to be answered for, and no other.</summary>
    public static readonly Error NoClosureToHandle = Error.Conflict(
        "Invoicing.Order.NoClosureToHandle",
        "This order has no cancellation or refund warning to close."
    );

    /// <summary>Only an order marked as invoiced elsewhere has that mark to take back.</summary>
    public static readonly Error NotInvoicedElsewhere = Error.Conflict(
        "Invoicing.Order.NotInvoicedElsewhere",
        "Only an order marked as invoiced elsewhere can have that mark taken back."
    );

    // ─── Counter sales ────────────────────────────────────────────────────────
    public static readonly Error SaleCancelled = Error.Conflict(
        "Invoicing.Sale.Cancelled",
        "A cancelled fiş is not invoiced."
    );

    /// <summary>An invoice is issued to someone, and a fiş rung up for nobody names nobody.</summary>
    public static readonly Error SaleCounterpartyRequired = Error.Conflict(
        "Invoicing.Sale.CounterpartyRequired",
        "A fiş with no customer on it is not invoiced."
    );

    /// <summary>
    /// The customer handed goods over as well — an exchange, or a purchase. Only a plain sale is invoiced from here: what
    /// is bought from a customer is another document's business.
    /// </summary>
    public static readonly Error SaleNotASale = Error.Conflict(
        "Invoicing.Sale.NotASale",
        "Only a plain sale is invoiced here: on this fiş the customer handed goods over as well."
    );

    /// <summary>Money both ways and nothing else — dollars changed for lira.</summary>
    public static readonly Error SaleNothingSold = Error.Conflict(
        "Invoicing.Sale.NothingSold",
        "Nothing was sold on this fiş."
    );

    /// <summary>A company is billed to a tax number, and the customer's card carries none an invoice can name.</summary>
    public static readonly Error SaleCounterpartyTaxNumberInvalid = Error.Conflict(
        "Invoicing.Sale.CounterpartyTaxNumberInvalid",
        "The customer's card has no valid tax number: a 10-digit VKN, or the 11-digit TCKN it is taxed under."
    );

    /// <summary>A gold or silver sale is figured by a workmanship share, and neither the tenant nor the request gave one.</summary>
    public static readonly Error SaleLaborShareRequired = Error.Conflict(
        "Invoicing.Sale.LaborShareRequired",
        "Enter the workmanship share for this invoice."
    );

    // ─── Files ────────────────────────────────────────────────────────────────
    public static readonly Error FileUnavailable = Error.NotFound(
        "Invoicing.File.Unavailable",
        "This invoice has no file yet."
    );
}
