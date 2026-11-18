using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// What saving and deleting an entry of the tenant's cancel reasons or payment notes asks, the same for both lists: a
/// name once in the list, retired ones included; an entry an order holds is turned off, never deleted.
/// </summary>
internal static class OrderChoiceStore
{
    /// <summary>Adds the entry, or renames and switches the one named — its orders follow, they hold it by id.</summary>
    public static async Task<Result<int>> SaveAsync<T>(
        IApplicationDbContext context,
        DbSet<T> set,
        int? id,
        string name,
        bool isActive,
        Func<string, bool, T> create,
        CancellationToken cancellationToken
    )
        where T : OrderChoice
    {
        var clean = name.Trim();
        if (await set.AnyAsync(c => c.Name == clean && c.Id != id, cancellationToken))
            return Result.Failure<int>(OrderTrackingErrors.DuplicateName);

        T entry;
        if (id is { } found)
        {
            if (await set.FirstOrDefaultAsync(c => c.Id == found, cancellationToken) is not { } existing)
                return Result.Failure<int>(OrderTrackingErrors.ChoiceNotFound);
            entry = existing;
            entry.Update(clean, isActive);
        }
        else
        {
            entry = create(clean, isActive);
            set.Add(entry);
        }

        await context.SaveChangesAsync(cancellationToken);
        return entry.Id;
    }

    /// <summary>Removes an entry no order holds; one an order holds is refused with the count.</summary>
    public static async Task<Result> DeleteAsync<T>(
        IApplicationDbContext context,
        DbSet<T> set,
        int id,
        Func<CancellationToken, Task<int>> ordersHolding,
        CancellationToken cancellationToken
    )
        where T : OrderChoice
    {
        if (await set.FirstOrDefaultAsync(c => c.Id == id, cancellationToken) is not { } entry)
            return Result.Failure(OrderTrackingErrors.ChoiceNotFound);

        var orders = await ordersHolding(cancellationToken);
        if (orders > 0)
            return Result.Failure(OrderTrackingErrors.ChoiceInUse(orders));

        set.Remove(entry);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// A tenant starts with the default cancel reasons — a cancel is picked from the list, so the list is never empty.
    /// Saved at once, with nothing else: the caller needs the ids. Two first calls at the same moment make the entries
    /// once between them: the second finds the names taken and reads what the first wrote.
    /// </summary>
    public static async Task EnsureCancelReasonsAsync(IApplicationDbContext context, CancellationToken cancellationToken)
    {
        if (await context.OrderCancelReasons.AnyAsync(r => r.IsActive, cancellationToken))
            return;

        // None in use: a tenant that never chose any. The names its old orders hold, retired, are not made twice.
        var held = await context.OrderCancelReasons.Select(r => r.Name).ToListAsync(cancellationToken);
        var defaults = OrderCancelReason
            .Defaults.Where(name => !held.Contains(name, StringComparer.OrdinalIgnoreCase))
            .Select(name => OrderCancelReason.Create(name))
            .ToList();
        if (defaults.Count == 0)
            return;

        context.OrderCancelReasons.AddRange(defaults);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            foreach (var entry in defaults)
                context.Entry(entry).State = EntityState.Detached;
        }
    }
}
