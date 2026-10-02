namespace KuyumSmart.Application.Common.Interfaces.Invoicing;

/// <summary>
/// One conversation with PayFlex about an invoice at a time — the send, the questions after it and the ikas write that
/// follows delivery — whoever is having it: the owner's button, another tab, the automatic run.
/// </summary>
/// <remarks>
/// Held in the database, so it reaches across requests and servers. Without it, the owner asking after an invoice while
/// the run settled it would write the same answer twice — the second refused on the row's version — and two looks at a
/// delivered live invoice could each record it on the order in ikas.
/// </remarks>
public interface IInvoiceLock
{
    /// <summary>
    /// The invoice, held until the result is disposed — or null when another look still holds it after a short wait.
    /// </summary>
    Task<IAsyncDisposable?> TryHoldAsync(int invoiceId, CancellationToken cancellationToken);
}
