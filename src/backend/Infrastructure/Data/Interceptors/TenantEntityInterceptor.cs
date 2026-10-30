using KuyumSmart.Application.Common.Interfaces.Tenancy;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KuyumSmart.Infrastructure.Data.Interceptors;

/// <summary>
/// Interceptor to automatically set TenantId on entities implementing ITenantEntity.
/// Ensures data isolation by enforcing tenant ownership on creation.
/// </summary>
/// <remarks>
/// The tenant comes from the unit of work's <see cref="IDataScope"/>, not from whoever is signed in: a tenant's job or
/// a paired TV has no user, and its rows are still its tenant's.
/// </remarks>
public class TenantEntityInterceptor(IDataScope dataScope) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        UpdateTenantEntities(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        UpdateTenantEntities(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void UpdateTenantEntities(DbContext? context)
    {
        if (context == null || dataScope.Current.TenantId is not { } tenantId)
            return;

        var entries = context.ChangeTracker.Entries<ITenantEntity>().Where(e => e.State == EntityState.Added);

        foreach (var entity in entries.Select(entry => entry.Entity).Where(e => e.TenantId == 0))
        {
            // Only set if not already set (allows manual override if needed, though rare)
            entity.TenantId = tenantId;
        }
    }
}
