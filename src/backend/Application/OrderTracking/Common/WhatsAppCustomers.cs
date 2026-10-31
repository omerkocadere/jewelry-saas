using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// The one place a WhatsApp customer record is found or made, renamed with their orders, or joined to another — every
/// handler that touches a customer goes through here, so an order and its record never disagree.
/// </summary>
public static class WhatsAppCustomers
{
    /// <summary>
    /// The record of this phone and name — folded, as <see cref="TrackedOrder.KeyOf"/> — made if the tenant has none.
    /// Not saved: the caller's <see cref="SaveAsync"/> does, with the order that needed it.
    /// </summary>
    public static async Task<WhatsAppCustomer> FindOrMakeAsync(
        IApplicationDbContext context,
        string name,
        string phone,
        CancellationToken cancellationToken
    )
    {
        var key = TrackedOrder.KeyOf(name, phone);
        var found = await context.WhatsAppCustomers.FirstOrDefaultAsync(c => c.Key == key, cancellationToken);
        if (found is not null)
            return found;

        var made = WhatsAppCustomer.Create(name, phone);
        context.WhatsAppCustomers.Add(made);
        return made;
    }

    /// <summary>The customer's WhatsApp orders, any state.</summary>
    public static IQueryable<TrackedOrder> OrdersOf(IApplicationDbContext context, int customerId) =>
        context.TrackedOrders.Where(o => o.CustomerId == customerId);

    /// <summary>
    /// The record set right — another spelling, another number — and every WhatsApp order of theirs with it, one history
    /// step each, counted again: the new key may be the one a web shop customer's orders are held under. Each order keeps
    /// its address. The caller has made sure no other record holds the new key.
    /// </summary>
    public static async Task RenameAsync(
        IApplicationDbContext context,
        WhatsAppCustomer customer,
        string name,
        string phone,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        customer.Rename(name, phone);
        if (customer.Id == 0)
            return;
        var orders = await OrdersOf(context, customer.Id).ToListAsync(cancellationToken);
        foreach (var order in orders)
            order.CorrectCustomer(customer.Name, customer.Phone, now);
        await CustomerHistory.RecountAsync(context, orders, customer.Key, cancellationToken);
    }

    /// <summary>
    /// Two records that are one person: <paramref name="from"/>'s orders become <paramref name="into"/>'s — its name and
    /// phone on them — the purchases are counted again in the order they came, and the emptied record goes. Refused, with
    /// nothing moved, when the two notes do not fit together.
    /// </summary>
    public static async Task<Result> MergeAsync(
        IApplicationDbContext context,
        WhatsAppCustomer from,
        WhatsAppCustomer into,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var noted = into.TakeNoteOf(from);
        if (noted.IsFailure)
            return noted;

        var moving = await OrdersOf(context, from.Id).ToListAsync(cancellationToken);
        var staying = await OrdersOf(context, into.Id).ToListAsync(cancellationToken);
        foreach (var order in moving)
        {
            order.CorrectCustomer(into.Name, into.Phone, now);
            order.BelongTo(into);
        }
        await CustomerHistory.RecountAsync(context, [.. staying, .. moving], into.Key, cancellationToken);
        context.WhatsAppCustomers.Remove(from);
        return Result.Success();
    }

    /// <summary>
    /// An order leaving the customer — moved to someone else, or cancelled — takes its door with it: the address it gave
    /// goes back to the customer's latest order still standing, or to none. An address the tenant typed in the dialog,
    /// or another order's, stays.
    /// </summary>
    public static async Task GiveBackAddressAsync(
        IApplicationDbContext context,
        WhatsAppCustomer customer,
        TrackedOrder leaving,
        CancellationToken cancellationToken
    )
    {
        if (!customer.HasAddressOf(leaving))
            return;

        var latest = await OrdersOf(context, customer.Id)
            .Where(o => o.Id != leaving.Id && o.Status != TrackedOrderStatus.Cancelled)
            .OrderByDescending(o => o.OrderedAt)
            .ThenByDescending(o => o.Id)
            .FirstOrDefaultAsync(cancellationToken);
        customer.ForgetAddress();
        if (latest is not null)
            customer.TakeAddressOf(latest);
    }

    /// <summary>
    /// Saves. Two saves making the same new customer at once: the unique key refuses the second record — this one's — so
    /// its orders are put on the record the other save made, and saved again. Any other refusal is the caller's.
    /// </summary>
    public static async Task SaveAsync(IApplicationDbContext context, CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            var made = context
                .ChangeTracker.Entries<WhatsAppCustomer>()
                .Where(e => e.State == EntityState.Added)
                .Select(e => e.Entity)
                .ToList();
            var raced = false;
            foreach (var lost in made)
            {
                // Asked of the database, not the exception: only a record that now exists was raced.
                var winner = await context
                    .WhatsAppCustomers.AsNoTracking()
                    .AnyAsync(c => c.Key == lost.Key, CancellationToken.None);
                if (!winner)
                    continue;

                // Its orders are read before the record is let go: detaching it clears their link.
                var orphans = context
                    .ChangeTracker.Entries<TrackedOrder>()
                    .Select(e => e.Entity)
                    .Where(o => ReferenceEquals(o.Customer, lost))
                    .ToList();
                context.Entry(lost).State = EntityState.Detached;
                var kept = await context.WhatsAppCustomers.FirstAsync(c => c.Key == lost.Key, CancellationToken.None);
                foreach (var order in orphans)
                    order.BelongTo(kept);
                raced = true;
            }
            if (!raced)
                throw;
            await context.SaveChangesAsync(cancellationToken);
        }
    }
}
