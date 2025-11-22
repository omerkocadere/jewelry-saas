using KuyumSmart.Application.Common.Interfaces.Authentication;
using Microsoft.EntityFrameworkCore;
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
            // CascadeSoftDelete(entry, now, currentUserId);
        }
    }
}
