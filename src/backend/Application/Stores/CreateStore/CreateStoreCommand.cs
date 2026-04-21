using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Stores.CreateStore;

/// <summary>
/// Command to create a new store for the current tenant.
/// </summary>
/// <remarks>
/// <para>
/// <b>Subscription Limit:</b>
/// The number of stores a tenant can create is limited by their subscription plan:
/// - Basic: 1 store
/// - Pro: 3 stores
/// - Enterprise: Unlimited (-1)
/// </para>
/// <para>
/// <b>Name Uniqueness:</b>
/// Store names must be unique within a tenant.
/// </para>
/// </remarks>
public sealed record CreateStoreCommand(string Name, string? Description)
    : ICommand<int>,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.Stores, CacheTags.TenantReport];
}

internal sealed class CreateStoreCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    ISubscriptionLimitService limitService
) : ICommandHandler<CreateStoreCommand, int>
{
    public async Task<Result<int>> Handle(CreateStoreCommand request, CancellationToken cancellationToken)
    {
        // SuperAdmin cannot create stores (they don't have a tenant)
        if (currentUser.IsSuperAdmin)
        {
            return Result.Failure<int>(StoreErrors.SuperAdminForbidden);
        }

        // Check subscription limit
        var limitCheck = await limitService.CanAddStoreAsync(currentUser.TenantId!.Value);
        if (!limitCheck.IsAllowed)
        {
            return Result.Failure<int>(SubscriptionErrors.StoreLimitReached(limitCheck.CurrentCount, limitCheck.Limit));
        }

        // Check name uniqueness within tenant
        var nameExists = await context.Stores.AnyAsync(s => s.Name == request.Name, cancellationToken);

        if (nameExists)
        {
            return Result.Failure<int>(StoreErrors.NameAlreadyExists(request.Name));
        }

        // Create store entity
        var store = new Store
        {
            Name = request.Name,
            Description = request.Description,
            // TenantId is automatically set by TenantEntityInterceptor
        };

        context.Stores.Add(store);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success(store.Id);
    }
}
