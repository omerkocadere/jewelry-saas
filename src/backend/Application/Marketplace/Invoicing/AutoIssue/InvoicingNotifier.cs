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

/// <summary>
/// Tells a shop's owners — its TenantAdmins — what the automatic run could not do: a sale it left without an invoice, or
/// that it stopped. In the bell, and live to an open tab.
/// </summary>
/// <remarks>
/// <para>The run has no session, so the shop is named and its users read past the tenant filter. Each notification is
/// written once, by the run that hit the trouble: an order refused for its own sake is never tried again by the run, an
/// invoice refused on its way is refused once, and a halt is reported only when it is news
/// (<see cref="InvoicingSettings.HaltAutoIssue"/>).</para>
/// <para>A fiş is only ever invoiced by a button, so the run has one thing to say of one: PayFlex took its invoice in and
/// refused it afterwards, when nobody was looking at the fiş.</para>
/// </remarks>
public sealed class InvoicingNotifier(
    IApplicationDbContext context,
    IUserManager userManager,
    INotificationEventBus bus
)
{
    public Task NotInvoicedAsync(int tenantId, Invoice invoice, CancellationToken cancellationToken) =>
        NotifyAsync(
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
        NotifyAsync(
            tenantId,
            NotificationType.AutoInvoicingHalted,
            (int)reason,
            new AutoInvoicingHaltedPayload(reason),
            cancellationToken
        );

    private async Task NotifyAsync(
        int tenantId,
        NotificationType type,
        int referenceId,
        NotificationPayload payload,
        CancellationToken cancellationToken
    )
    {
        var admins = userManager.GetUserIdsByRoleQueryable(Roles.TenantAdmin);
        var recipients = await context
            .Users.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(u => u.TenantId == tenantId && admins.Contains(u.Id))
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);
        if (recipients.Count == 0)
            return;

        var rows = NotificationFanout.Rows(recipients, type, referenceId, payload, tenantId);
        context.Notifications.AddRange(rows);
        await context.SaveChangesAsync(cancellationToken);

        NotificationFanout.Publish(bus, rows);
    }
}
