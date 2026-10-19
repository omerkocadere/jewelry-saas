using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Marketplace.Invoicing.AutoIssue;

/// <summary>What the bell shows for a sale the run left without an invoice — and where it opens: an order's drawer, or a fiş.</summary>
/// <param name="OrderId">ikas's id of the order: the bell opens its drawer with it. Null for a fiş.</param>
/// <param name="SaleDocumentId">The fiş: the bell opens it. Null for an order.</param>
/// <param name="Number">The order's number, or the fiş's.</param>
/// <param name="Reason">PayFlex's own words for a refusal, identity numbers masked. Null for an unissuable sale.</param>
public sealed record InvoiceNotIssuedPayload(
    string? OrderId,
    int? SaleDocumentId,
    string Number,
    InvoiceStatus Status,
    string? ErrorCode,
    string? Reason
) : NotificationPayload;

/// <summary>What the bell shows when the automatic run stopped for the shop.</summary>
/// <param name="Reason">Why it stopped — each the owner's to fix.</param>
public sealed record AutoInvoicingHaltedPayload(AutoIssueHalt Reason) : NotificationPayload;

/// <summary>What the bell shows when ikas cancelled or refunded an order whose invoice stands — and opens its drawer.</summary>
/// <param name="OrderId">ikas's id of the order: the bell opens its drawer with it.</param>
/// <param name="Number">The order's number.</param>
/// <param name="InvoiceNumber">The invoice's GİB number — null while PayFlex has not given one yet.</param>
/// <param name="Closure">What ikas did, by name: the bell words a partial refund or cancellation apart from a whole one.</param>
public sealed record InvoicedOrderClosedPayload(
    string OrderId,
    string Number,
    string? InvoiceNumber,
    OrderClosure Closure
) : NotificationPayload;

/// <summary>
/// Tells a shop's owners — its TenantAdmins — what the automatic run could not do: a sale it left without an invoice, or
/// that it stopped; and what became of an order it holds an invoice for: cancelled or refunded in ikas. In the bell, and
/// live to an open tab.
/// </summary>
/// <remarks>
/// <para>The run has no session, so the shop is named and its users read past the tenant filter. Each notification is
/// written once, by the run that hit the trouble: an order refused for its own sake is never tried again by the run, an
/// invoice refused on its way is refused once, a halt is reported only when it is news
/// (<see cref="InvoicingSettings.HaltAutoIssue"/>), and a closure once for each kind the order goes through
/// (<see cref="Invoice.NeedsClosureWarning"/>).</para>
/// <para>A fiş is only ever invoiced by a button, so the run has one thing to say of one: PayFlex took its invoice in and
/// refused it afterwards, when nobody was looking at the fiş.</para>
/// </remarks>
public sealed class InvoicingNotifier(TenantOwnerNotifier owners)
{
    public Task NotInvoicedAsync(int tenantId, Invoice invoice, CancellationToken cancellationToken) =>
        owners.NotifyAsync(
            tenantId,
            NotificationType.OrderNotInvoiced,
            invoice.Id,
            new InvoiceNotIssuedPayload(
                invoice.ExternalOrderId,
                invoice.SaleDocumentId,
                invoice.SourceNumber,
                invoice.Status,
                invoice.ErrorCode,
                invoice.ErrorMessage
            ),
            cancellationToken
        );

    public Task AutoIssueHaltedAsync(int tenantId, AutoIssueHalt reason, CancellationToken cancellationToken) =>
        owners.NotifyAsync(
            tenantId,
            NotificationType.AutoInvoicingHalted,
            (int)reason,
            new AutoInvoicingHaltedPayload(reason),
            cancellationToken
        );

    /// <summary>
    /// ikas closed <paramref name="invoice"/>'s order, as recorded on it (<see cref="Invoice.ChannelClosure"/>). The
    /// rows are saved here together with whatever the caller has changed on the invoice — its mark that the owner was
    /// told goes in the same save as the telling.
    /// </summary>
    public Task OrderClosedAsync(int tenantId, Invoice invoice, CancellationToken cancellationToken) =>
        owners.NotifyAsync(
            tenantId,
            NotificationType.InvoicedOrderClosed,
            invoice.Id,
            new InvoicedOrderClosedPayload(
                invoice.ExternalOrderId
                    ?? throw new InvalidOperationException("Only an order's invoice has a channel to close it."),
                invoice.SourceNumber,
                invoice.InvoiceNumber,
                invoice.ChannelClosure
                    ?? throw new InvalidOperationException("Only a closure recorded on the invoice is told.")
            ),
            cancellationToken
        );
}
