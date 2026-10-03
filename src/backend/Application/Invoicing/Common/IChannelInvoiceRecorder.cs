using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>
/// Tells the sales channel an order came from that the order's invoice exists — the issuer's one way out to a channel,
/// so that issuing an invoice needs to know nothing of ikas.
/// </summary>
/// <remarks>
/// Asked while the invoice is held (<c>IInvoiceLock</c>), after the send and after every look at it, and only ever of an
/// order's invoice: a fiş was sold at the counter, and there is nowhere else to record its invoice.
/// </remarks>
public interface IChannelInvoiceRecorder
{
    /// <summary>
    /// Records a delivered live invoice on its order in the channel, once. With nothing to do — an invoice not live, not
    /// delivered, or recorded already — it succeeds; anything that kept it from being recorded comes back as why, and is
    /// left for the next look.
    /// </summary>
    /// <param name="credentials">The PayFlex account the invoice went out through: the channel is handed its PDF.</param>
    Task<Result> RecordAsync(
        InvoicingSettings settings,
        Invoice invoice,
        PayFlexCredentials credentials,
        CancellationToken cancellationToken
    );
}
