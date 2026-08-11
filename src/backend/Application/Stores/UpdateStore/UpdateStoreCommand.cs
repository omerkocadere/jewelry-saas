using KuyumSmart.Domain.Stores;

namespace KuyumSmart.Application.Stores.UpdateStore;

/// <summary>
/// Command to update an existing store.
/// </summary>
/// <remarks>
/// <para>
/// <b>Name Uniqueness:</b>
/// Store names must be unique within a tenant. Excludes current store from uniqueness check.
/// </para>
/// </remarks>
public sealed record UpdateStoreCommand(int Id, string Name, string? Description)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.Stores, CacheTags.TenantReport, CacheTags.SalesReport];
}

internal sealed class UpdateStoreCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<UpdateStoreCommand>
{
    public async Task<Result> Handle(UpdateStoreCommand request, CancellationToken cancellationToken)
    {
        // SuperAdmin cannot update stores
        if (currentUser.IsSuperAdmin)
        {
            return Result.Failure(StoreErrors.SuperAdminForbidden);
        }

        var store = await context.Stores.FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken);

        if (store is null)
        {
            return Result.Failure(StoreErrors.NotFound(request.Id));
        }

        // Check name uniqueness (excluding current store)
        var nameExists = await context.Stores.AnyAsync(
            s => s.Name == request.Name && s.Id != request.Id,
            cancellationToken
        );

        if (nameExists)
        {
            return Result.Failure(StoreErrors.NameAlreadyExists(request.Name));
        }

        // Update store properties
        store.Name = request.Name;
        store.Description = request.Description;

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
