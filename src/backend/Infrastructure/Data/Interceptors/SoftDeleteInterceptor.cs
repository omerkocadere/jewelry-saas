using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KuyumSmart.Infrastructure.Data.Interceptors;

public class SoftDeleteInterceptor(TimeProvider timeProvider, ICurrentUser userContext) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        UpdateSoftDeleteEntities(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        UpdateSoftDeleteEntities(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void UpdateSoftDeleteEntities(DbContext? context)
    {
        if (context == null)
            return;

        var softDeleteEntries = context
            .ChangeTracker.Entries<ISoftDeletable>()
            .Where(e => e.State == EntityState.Deleted)
            .ToList();

        var now = timeProvider.GetUtcNow();
        var currentUserId = userContext.UserId;

        foreach (var entry in softDeleteEntries)
        {
            // Convert hard delete to soft delete
            entry.State = EntityState.Modified;
            entry.Entity.IsDeleted = true;
            entry.Entity.DeletedAt = now;
            entry.Entity.DeletedBy = currentUserId;

            // CASCADE SOFT DELETE: Mark related entities for deletion
            CascadeSoftDelete(context, entry, now, currentUserId);
        }
    }

    /// <summary>
    /// Cascades soft-delete to related entities based on entity type.
    /// Tenant deletion cascades to: Users, Stores → Products, price screens, marketplace credentials
    /// Store deletion cascades to: Products, price screens
    /// </summary>
    /// <remarks>
    /// <b>Whose rows.</b> A tenant is deleted by the platform, so its cascade reads that tenant's rows across
    /// tenants (<c>AcrossTenants()</c>, which refuses any other scope). A store is deleted by its own tenant, or
    /// reached by its tenant's cascade, so its cascade reads as the scope it runs in does (<c>WithinScope()</c>). Soft
    /// delete stays on throughout: a row already deleted is not deleted again.
    /// </remarks>
    private static void CascadeSoftDelete(
        DbContext context,
        EntityEntry<ISoftDeletable> entry,
        DateTimeOffset now,
        int? currentUserId
    )
    {
        switch (entry.Entity)
        {
            case Tenant tenant:
                CascadeSoftDeleteTenant(context, tenant.Id, now, currentUserId);
                break;

            case Store store:
                CascadeSoftDeleteStore(context, store.Id, now, currentUserId);
                break;
        }
    }

    /// <summary>
    /// Cascades soft-delete from Tenant to all related Users, Stores, and Products, and removes its marketplace
    /// credentials.
    /// </summary>
    private static void CascadeSoftDeleteTenant(DbContext context, int tenantId, DateTimeOffset now, int? currentUserId)
    {
        // Soft-delete all users belonging to this tenant
        var users = context.Set<ApplicationUser>().AcrossTenants().Where(u => u.TenantId == tenantId).ToList();

        foreach (var user in users)
        {
            user.IsDeleted = true;
            user.DeletedAt = now;
            user.DeletedBy = currentUserId;
            context.Entry(user).State = EntityState.Modified;
        }

        // Soft-delete all stores belonging to this tenant (this will cascade to products)
        var stores = context.Set<Store>().AcrossTenants().Where(s => s.TenantId == tenantId).ToList();

        foreach (var store in stores)
        {
            store.IsDeleted = true;
            store.DeletedAt = now;
            store.DeletedBy = currentUserId;
            context.Entry(store).State = EntityState.Modified;

            // Cascade to products of this store
            CascadeSoftDeleteStore(context, store.Id, now, currentUserId);
        }

        // A third party's secret, kept only so this tenant could read its orders: with the tenant gone it has no
        // owner and no use. Hard deleted — a restored tenant connects again, which asks ikas afresh.
        foreach (
            var connection in context
                .Set<MarketplaceConnection>()
                .AcrossTenants()
                .Where(c => c.TenantId == tenantId)
                .ToList()
        )
            context.Entry(connection).State = EntityState.Deleted;

        // The PayFlex password goes the same way, for the same reason. The tenant's order invoices stay: they hold no
        // personal data, and should the tenant be restored they are what stops its orders being invoiced a second time.
        foreach (
            var settings in context.Set<InvoicingSettings>().AcrossTenants().Where(s => s.TenantId == tenantId).ToList()
        )
            context.Entry(settings).State = EntityState.Deleted;
    }

    /// <summary>
    /// Cascades soft-delete from Store to all related Products, and removes the store's price screens.
    /// </summary>
    /// <remarks>
    /// A screen hangs in a store; with the store gone it has nothing to show and nowhere to be. Hard deleted
    /// like any removed screen — its TV hears screen-closed and goes back to its pairing code. Here rather
    /// than in the store's own delete, so a tenant's deletion, which reaches its stores only through this
    /// cascade, takes their screens too.
    /// </remarks>
    private static void CascadeSoftDeleteStore(DbContext context, int storeId, DateTimeOffset now, int? currentUserId)
    {
        // Soft-delete all products belonging to this store
        var products = context.Set<Product>().WithinScope().Where(p => p.StoreId == storeId).ToList();

        foreach (var product in products)
        {
            product.IsDeleted = true;
            product.DeletedAt = now;
            product.DeletedBy = currentUserId;
            context.Entry(product).State = EntityState.Modified;
        }

        foreach (var screen in context.Set<PriceScreen>().WithinScope().Where(s => s.StoreId == storeId).ToList())
            context.Entry(screen).State = EntityState.Deleted;
    }
}
