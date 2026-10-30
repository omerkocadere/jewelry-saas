using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KuyumSmart.Infrastructure.Data.Interceptors;

/// <summary>
/// Tells a tenant's open panel pages that orders already on it changed (<see cref="IOrderChangeBus"/>), once the save
/// that changed them has landed. One place for every writer — the ikas sync, each panel command, one added later — so
/// none can forget it.
/// </summary>
/// <remarks>
/// <para><b>A change is a row EF saves</b>: the order's own (changed or deleted), or a piece, a piece's choice, a call or
/// a history step under it. A save that changes nothing says nothing — the sync re-reads every order ikas lists each
/// turn, and EF marks only what differs.</para>
/// <para><b>A new order is not a change</b>: it rings as an arrival (<see cref="IOrderArrivalBus"/>), and its pieces
/// and first step, keyed to an order not yet saved, are left out with it.</para>
/// <para><b>Whether the possible duplicates may have changed</b> (<see cref="OrdersChanged.DuplicatesMayChange"/>) is the
/// duplicate rule's own question: an order joined or left it (<see cref="TrackedOrder.InDuplicateRule"/>, asked of the
/// order as it was and as it is), an order was deleted, an order in it on either side moved in what pairs it
/// (<see cref="PairingColumns"/>), a piece was added, taken off or renamed, or the tenant's window moved. A stage, a call,
/// a note, a choice, or a parcel that leaves and arrives never moves a pair, and every open tab of the tenant would count
/// again for each.</para>
/// <para><b>The window is part of the rule</b> (<see cref="OrderTrackingSettings.DuplicateWindowDays"/>): a save that moves
/// it says so with no order named, and the open pages count again and read their lists anew.</para>
/// </remarks>
public sealed class OrderChangeInterceptor(IOrderChangeBus changes) : SaveChangesInterceptor
{
    /// <summary>
    /// What pairs an order that counts with another of its own (beside its pieces' products): the customer's key and the
    /// day. Stored columns, not their inputs: a name or a phone edit reaches the rule as
    /// <see cref="TrackedOrder.CustomerKey"/>.
    /// </summary>
    internal static readonly string[] PairingColumns =
    [
        nameof(TrackedOrder.CustomerKey),
        nameof(TrackedOrder.OrderedAt),
    ];

    /// <summary>A tenant's orders changed in one save, and whether any change reached what the duplicate rule reads.</summary>
    private sealed class TenantChanges
    {
        public HashSet<int> OrderIds { get; } = [];

        public bool DuplicatesMayChange { get; set; }
    }

    private Dictionary<int, TenantChanges> pending = [];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        pending = Collect(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        pending = Collect(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Publish();
        return base.SavedChanges(eventData, result);
    }

    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default
    )
    {
        Publish();
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        pending = [];
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default
    )
    {
        pending = [];
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private void Publish()
    {
        foreach (var (tenantId, changed) in pending)
            changes.Publish(tenantId, new OrdersChanged([.. changed.OrderIds], changed.DuplicatesMayChange));
        pending = [];
    }

    /// <summary>The changed orders of this save, by tenant.</summary>
    /// <remarks>
    /// One read of the change tracker: <c>Entries()</c> first scans every tracked entity for changes, and every save of
    /// every module comes through here, the many with no order among them.
    /// </remarks>
    private static Dictionary<int, TenantChanges> Collect(DbContext? context)
    {
        var changed = new Dictionary<int, TenantChanges>();
        if (context is null)
            return changed;

        var entries = context.ChangeTracker.Entries().ToList();

        // A piece, a call or a step names its order by id; the order, loaded with it, says whose it is.
        var tenantOf = new Dictionary<int, int>();
        foreach (var entry in entries)
        {
            if (entry.Entity is not TrackedOrder order || entry.State == EntityState.Added)
                continue;
            tenantOf[order.Id] = order.TenantId;
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                Add(changed, order.TenantId, order.Id, MovesDuplicates(entry, order));
        }

        // A piece's choice names its piece, not its order: gathered here, and the pieces read only when one changed.
        HashSet<int>? choiceLines = null;
        foreach (var entry in entries)
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
                continue;

            if (entry.Entity is OrderTrackingSettings settings)
            {
                if (MovesWindow(entry, settings))
                    Tenant(changed, settings.TenantId).DuplicatesMayChange = true;
                continue;
            }
            if (entry.Entity is TrackedOrderLineChoice choice)
            {
                (choiceLines ??= []).Add(choice.TrackedOrderLineId);
                continue;
            }
            var orderId = entry.Entity is TrackedOrderLine or TrackedOrderCall or TrackedOrderEvent
                ? OrderOf(entry)
                : null;
            if (orderId is { } id && tenantOf.TryGetValue(id, out var tenantId))
                Add(changed, tenantId, id, entry.Entity is TrackedOrderLine && PieceMovesDuplicates(entry));
        }

        // The piece, always loaded with its choices, names its order.
        if (choiceLines is not null)
        {
            foreach (var entry in entries)
            {
                if (
                    entry is { Entity: TrackedOrderLine line, State: not EntityState.Added }
                    && choiceLines.Contains(line.Id)
                    && tenantOf.TryGetValue(line.TrackedOrderId, out var tenantId)
                )
                    Add(changed, tenantId, line.TrackedOrderId, duplicatesMayChange: false);
            }
        }

        return changed;
    }

    /// <summary>
    /// The order joined or left the rule, or it is in it on either side and moved in what pairs it. A deleted one is
    /// always said: its pieces go with it, and a piece taken off is (<see cref="PieceMovesDuplicates"/>).
    /// </summary>
    private static bool MovesDuplicates(EntityEntry entry, TrackedOrder order)
    {
        if (entry.State == EntityState.Deleted)
            return true;

        var wasIn = ((TrackedOrder)entry.OriginalValues.ToObject()).IsInDuplicateRule;
        var isIn = order.IsInDuplicateRule;
        return wasIn != isIn || (wasIn || isIn) && PairingColumns.Any(column => entry.Property(column).IsModified);
    }

    /// <summary>
    /// The tenant's window moved: changed, or made away from the default the rule read while the tenant had no settings
    /// row (<c>OrderDuplicates.WindowAsync</c>).
    /// </summary>
    private static bool MovesWindow(EntityEntry entry, OrderTrackingSettings settings) =>
        entry.State switch
        {
            EntityState.Added => settings.DuplicateWindowDays != OrderTrackingSettings.DefaultDuplicateWindowDays,
            EntityState.Modified => entry.Property(nameof(OrderTrackingSettings.DuplicateWindowDays)).IsModified,
            _ => false,
        };

    /// <summary>A piece added, taken off, or renamed: the products its order shares with another.</summary>
    private static bool PieceMovesDuplicates(EntityEntry piece) =>
        piece.State is EntityState.Added or EntityState.Deleted
        || piece.Property(nameof(TrackedOrderLine.ProductName)).IsModified;

    /// <summary>The order a piece, a call or a step belongs to — none while that order is itself being added.</summary>
    private static int? OrderOf(EntityEntry entry)
    {
        var key = entry.Property(nameof(TrackedOrderLine.TrackedOrderId));
        return key.IsTemporary ? null : (int?)key.CurrentValue;
    }

    private static void Add(Dictionary<int, TenantChanges> changed, int tenantId, int orderId, bool duplicatesMayChange)
    {
        var tenant = Tenant(changed, tenantId);
        tenant.OrderIds.Add(orderId);
        tenant.DuplicatesMayChange |= duplicatesMayChange;
    }

    private static TenantChanges Tenant(Dictionary<int, TenantChanges> changed, int tenantId)
    {
        if (!changed.TryGetValue(tenantId, out var tenant))
            changed[tenantId] = tenant = new TenantChanges();
        return tenant;
    }
}
