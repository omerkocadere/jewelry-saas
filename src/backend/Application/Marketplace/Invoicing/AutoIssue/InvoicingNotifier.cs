using System.Text.Json;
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
/// once, by the run that hit the trouble: an order refused is never tried again by the run, and a halt is reported only
/// when it is news (<see cref="InvoicingSettings.HaltAutoIssue"/>).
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

        var json = JsonSerializer.Serialize(payload, JsonDefaults.Web);
        var rows = recipients
            .Select(userId => new Notification
            {
                TenantId = tenantId,
                RecipientUserId = userId,
                Type = type,
                ReferenceId = referenceId,
                Payload = json,
            })
            .ToList();
        context.Notifications.AddRange(rows);
        await context.SaveChangesAsync(cancellationToken);

        // After the write: a tab told of a notification it cannot then load would show a ghost.
        foreach (var row in rows)
            bus.Publish(row.RecipientUserId, new NotificationSseEvent(row.Id, type, row.ReferenceId, json, row.Created));
    }
}
