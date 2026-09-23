using System.Text.Json;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.Common;

/// <summary>
/// What the notification bell renders for a vault transfer, without a second round trip.
/// </summary>
/// <remarks>
/// Drawer names are carried rather than ids: the bell shows "Kasa A → Vitrin · 3 kalem" on a phone,
/// and looking each id up would be two requests to draw one line. camelCase is guaranteed by
/// <c>JsonDefaults.Web</c>, which is what the Angular bell expects.
/// </remarks>
internal sealed record VaultTransferNotificationPayload(
    int SourceVaultId,
    int TargetVaultId,
    string SourceVaultName,
    string TargetVaultName,
    int ItemCount,
    string ActorName
);

/// <summary>
/// Who hears about a transfer, and the notification rows that tell them.
/// </summary>
/// <remarks>
/// <para>The audience is <b>whoever works either drawer, plus the tenant's admins</b> — not just the
/// receiving side. A transfer that lands at once still empties someone's drawer, and the seller who
/// finds two çeyrek missing at closing time should have been told rather than left to discover it on a
/// count sheet.</para>
///
/// <para><b>"Works" is <see cref="Vault.WorkedBy"/>, read from the users' side</b>: whoever is assigned
/// to either drawer, and — when either is a store's own kasa — everyone standing in that store. The
/// predicate itself asks "is this vault theirs" of one known user, and this asks "whose is it" of two
/// known vaults, so it cannot be the same expression; it is the same two halves.</para>
///
/// <para>The actor is always excluded: telling someone about their own tap is noise, and it is the
/// noise that teaches people to ignore the bell.</para>
/// </remarks>
internal static class VaultTransferAudience
{
    public static async Task<List<int>> RecipientsAsync(
        IApplicationDbContext context,
        IUserManager userManager,
        int sourceVaultId,
        int targetVaultId,
        int? actorUserId,
        CancellationToken cancellationToken
    )
    {
        var assigned = await context
            .VaultUsers.Where(u => u.VaultId == sourceVaultId || u.VaultId == targetVaultId)
            .Select(u => u.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var kasaStores = context
            .Vaults.Where(v => (v.Id == sourceVaultId || v.Id == targetVaultId) && v.IsStoreDefault)
            .Select(v => v.StoreId);

        var adminIds = userManager.GetUserIdsByRoleQueryable(Roles.TenantAdmin);

        // No explicit tenant filter: the global filter already scopes Users to the current tenant, so
        // these resolve to this tenant's store staff and admins. Same shape as the store-transfer
        // audience.
        var storeStaff = await context
            .Users.Where(u => u.StoreId != null && kasaStores.Contains(u.StoreId))
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);

        var admins = await context
            .Users.Where(u => adminIds.Contains(u.Id))
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);

        return [.. assigned.Concat(storeStaff).Concat(admins).Distinct().Where(id => id != actorUserId)];
    }

    /// <summary>Builds the rows and hands back the serialized payload the SSE publish reuses.</summary>
    public static (List<Notification> Rows, string Payload) Build(
        IReadOnlyList<int> recipientIds,
        NotificationType type,
        VaultTransfer transfer,
        string sourceVaultName,
        string targetVaultName,
        string actorName
    )
    {
        var payload = JsonSerializer.Serialize(
            new VaultTransferNotificationPayload(
                transfer.SourceVaultId,
                transfer.TargetVaultId,
                sourceVaultName,
                targetVaultName,
                transfer.Items.Count,
                actorName
            ),
            JsonDefaults.Web
        );

        var rows = recipientIds
            .Select(userId => new Notification
            {
                RecipientUserId = userId,
                Type = type,
                ReferenceId = transfer.Id,
                Payload = payload,
            })
            .ToList();

        return (rows, payload);
    }

    /// <summary>
    /// Pushes the rows over SSE. <b>Call this after the transaction commits, never inside it</b> —
    /// the execution strategy replays a transient failure, and a publish inside the delegate would
    /// ring every phone twice for one transfer.
    /// </summary>
    public static void Publish(
        INotificationEventBus bus,
        IReadOnlyList<Notification> rows,
        NotificationType type,
        string payload
    )
    {
        foreach (var row in rows)
            bus.Publish(
                row.RecipientUserId,
                new NotificationSseEvent(row.Id, type, row.ReferenceId, payload, row.Created)
            );
    }
}
