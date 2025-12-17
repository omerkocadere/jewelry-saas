using KuyumSmart.Application.Common.Interfaces.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KuyumSmart.Infrastructure.Data.Interceptors;

/// <summary>
/// Interceptor to automatically set TenantId on entities implementing ITenantEntity.
/// Ensures data isolation by enforcing tenant ownership on creation.
/// </summary>
public class TenantEntityInterceptor(ICurrentUser userContext) : SaveChangesInterceptor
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
        if (context == null || userContext.TenantId == null)
            return;

        var entries = context.ChangeTracker.Entries<ITenantEntity>().Where(e => e.State == EntityState.Added);

        foreach (var entity in entries.Select(entry => entry.Entity))
        {
            // Only set if not already set (allows manual override if needed, though rare)
            if (entity.TenantId == 0)
            {
                entity.TenantId = userContext.TenantId.Value;
            }
        }
    }
}
