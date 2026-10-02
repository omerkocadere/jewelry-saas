using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Marketplace.Invoicing.AutoIssue;

/// <summary>What the bell shows for an order the automatic run left without an invoice — and where it opens.</summary>
/// <param name="OrderId">ikas's id: the bell opens the order's drawer with it.</param>
/// <param name="Reason">PayFlex's own words for a refusal, identity numbers masked. Null for an unissuable order.</param>
public sealed record OrderNotInvoicedPayload(
    string OrderId,
    string OrderNumber,
    OrderInvoiceStatus Status,
    string? ErrorCode,
    string? Reason
);

/// <summary>What the bell shows when the automatic run stopped for the shop.</summary>
public sealed record AutoInvoicingHaltedPayload(AutoIssueHalt Reason);

/// <summary>
/// Tells a shop's owners — its TenantAdmins, who alone invoice — what the automatic run could not do: an order it left
/// without an invoice, or that it stopped. In the bell, and live to an open tab.
/// </summary>
/// <remarks>
/// The run has no session, so the shop is named and its users read past the tenant filter. Each notification is written
/// once, by the run that hit the trouble: an order refused for its own sake is never tried again by the run, an invoice
/// refused on its way is refused once, and a halt is reported only when it is news
/// (<see cref="InvoicingSettings.HaltAutoIssue"/>).
/// </remarks>
public sealed class InvoicingNotifier(IApplicationDbContext context, IUserManager userManager, INotificationEventBus bus)
{
    public Task OrderNotInvoicedAsync(int tenantId, OrderInvoice invoice, CancellationToken cancellationToken) =>
        NotifyAsync(
            tenantId,
            NotificationType.OrderNotInvoiced,
            invoice.Id,
            new OrderNotInvoicedPayload(invoice.ExternalOrderId, invoice.OrderNumber, invoice.Status, invoice.ErrorCode, invoice.ErrorMessage),
            cancellationToken
        );

    public Task AutoIssueHaltedAsync(int tenantId, AutoIssueHalt reason, CancellationToken cancellationToken) =>
        NotifyAsync(tenantId, NotificationType.AutoInvoicingHalted, (int)reason, new AutoInvoicingHaltedPayload(reason), cancellationToken);

    private async Task NotifyAsync<TPayload>(
        int tenantId,
        NotificationType type,
        int referenceId,
        TPayload payload,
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
