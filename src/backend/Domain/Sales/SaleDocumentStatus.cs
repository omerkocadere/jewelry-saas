namespace KuyumSmart.Domain.Sales;

/// <summary>
/// Where a fiş stands.
/// </summary>
/// <remarks>
/// <para><b>Two states, not four.</b> There is no <c>Draft</c>: the basket lives on the seller's
/// phone until they hit "fişi tamamla", and a half-written document on the server would be a drawer
/// movement nobody can explain if the tab is closed. There is no <c>Returned</c> either — a return is
/// its own document, with its own date, its own drawer and its own metal; folding it into a status
/// would restate the original's totals and lose what actually came back.</para>
/// </remarks>
public enum SaleDocumentStatus
{
    /// <summary>Written and settled. Its movements are in the drawer and on the ledger.</summary>
    Completed = 1,

    /// <summary>Reversed. Every movement it wrote has an opposite; nothing was deleted.</summary>
    Cancelled = 2,
}
