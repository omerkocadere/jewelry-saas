using KuyumSmart.Domain.Stores;

namespace KuyumSmart.Application.Stores.CreateStore;

/// <summary>
/// Command to create a new store for the current tenant.
/// Stores have no per-plan cap — tenants may create as many as they need.
/// </summary>
public sealed record CreateStoreCommand(string Name, string? Description)
    : ICommand<int>,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.Stores, CacheTags.TenantReport];
}

internal sealed class CreateStoreCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<CreateStoreCommand, int>
{
    public async Task<Result<int>> Handle(CreateStoreCommand request, CancellationToken cancellationToken)
    {
        // SuperAdmin cannot create stores (they don''t have a tenant)
        if (currentUser.IsSuperAdmin)
        {
            return Result.Failure<int>(StoreErrors.SuperAdminForbidden);
        }

        // Check name uniqueness within tenant
        var nameExists = await context.Stores.AnyAsync(s => s.Name == request.Name, cancellationToken);

        if (nameExists)
        {
            return Result.Failure<int>(StoreErrors.NameAlreadyExists(request.Name));
        }

        // Create store entity (TenantId is automatically set by TenantEntityInterceptor)
        var store = new Store { Name = request.Name, Description = request.Description };

        context.Stores.Add(store);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success(store.Id);
    }
}
