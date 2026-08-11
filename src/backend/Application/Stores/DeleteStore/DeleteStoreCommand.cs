using KuyumSmart.Domain.Stores;

namespace KuyumSmart.Application.Stores.DeleteStore;

/// <summary>
/// Command to soft delete a store.
/// </summary>
/// <remarks>
/// <para>
/// <b>Product Check:</b>
/// A store cannot be deleted if it has products. Products must be deleted
/// or moved to another store first.
/// </para>
/// <para>
/// <b>Soft Delete:</b>
/// Sets IsDeleted = true. Store data is preserved for audit purposes.
/// </para>
/// </remarks>
public sealed record DeleteStoreCommand(int Id) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.Stores, CacheTags.TenantReport, CacheTags.SalesReport];
}

internal sealed class DeleteStoreCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<DeleteStoreCommand>
{
    public async Task<Result> Handle(DeleteStoreCommand request, CancellationToken cancellationToken)
    {
        // SuperAdmin cannot delete stores
        if (currentUser.IsSuperAdmin)
        {
            return Result.Failure(StoreErrors.SuperAdminForbidden);
        }

        var store = await context.Stores.FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken);

        if (store is null)
        {
            return Result.Failure(StoreErrors.NotFound(request.Id));
        }

        // Check if store has any products (including soft-deleted)
        var hasProducts = await context
            .Products.IgnoreQueryFilters()
            .AnyAsync(p => p.StoreId == request.Id, cancellationToken);

        if (hasProducts)
        {
            return Result.Failure(StoreErrors.HasProducts);
        }

        // Soft delete - SoftDeleteInterceptor will handle setting IsDeleted, DeletedAt, DeletedBy
        context.Stores.Remove(store);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
