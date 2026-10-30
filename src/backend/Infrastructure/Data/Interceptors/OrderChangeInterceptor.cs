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
/// </remarks>
public sealed class OrderChangeInterceptor(IOrderChangeBus changes) : SaveChangesInterceptor
{
    private Dictionary<int, HashSet<int>> pending = [];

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
        foreach (var (tenantId, orderIds) in pending)
            changes.Publish(tenantId, new OrdersChanged([.. orderIds]));
        pending = [];
    }

    /// <summary>The changed orders of this save, by tenant.</summary>
    private static Dictionary<int, HashSet<int>> Collect(DbContext? context)
    {
        var changed = new Dictionary<int, HashSet<int>>();
        if (context is null)
            return changed;

        // A piece, a call or a step names its order by id; the order, loaded with it, says whose it is.
        var tenantOf = new Dictionary<int, int>();
        foreach (var order in context.ChangeTracker.Entries<TrackedOrder>())
        {
            if (order.State == EntityState.Added)
                continue;
            tenantOf[order.Entity.Id] = order.Entity.TenantId;
            if (order.State is EntityState.Modified or EntityState.Deleted)
                Add(changed, order.Entity.TenantId, order.Entity.Id);
        }

        // A piece's choice names its piece, not its order: gathered here, and the pieces read only when one changed.
        HashSet<int>? choiceLines = null;
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
                continue;

            if (entry.Entity is TrackedOrderLineChoice choice)
            {
                (choiceLines ??= []).Add(choice.TrackedOrderLineId);
                continue;
            }
            var orderId = entry.Entity is TrackedOrderLine or TrackedOrderCall or TrackedOrderEvent
                ? OrderOf(entry)
                : null;
            if (orderId is { } id && tenantOf.TryGetValue(id, out var tenantId))
                Add(changed, tenantId, id);
        }

        // The piece, always loaded with its choices, names its order.
        if (choiceLines is not null)
        {
            foreach (var line in context.ChangeTracker.Entries<TrackedOrderLine>())
            {
                var orderId = line.Entity.TrackedOrderId;
                if (
                    line.State != EntityState.Added
                    && choiceLines.Contains(line.Entity.Id)
                    && tenantOf.TryGetValue(orderId, out var tenantId)
                )
                    Add(changed, tenantId, orderId);
            }
        }

        return changed;
    }

    /// <summary>The order a piece, a call or a step belongs to — none while that order is itself being added.</summary>
    private static int? OrderOf(EntityEntry entry)
    {
        var key = entry.Property(nameof(TrackedOrderLine.TrackedOrderId));
        return key.IsTemporary ? null : (int?)key.CurrentValue;
    }

    private static void Add(Dictionary<int, HashSet<int>> changed, int tenantId, int orderId)
    {
        if (!changed.TryGetValue(tenantId, out var orders))
            changed[tenantId] = orders = [];
        orders.Add(orderId);
    }
}
