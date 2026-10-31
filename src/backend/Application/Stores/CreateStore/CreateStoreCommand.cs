using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Stores;

namespace KuyumSmart.Application.Stores.CreateStore;

/// <summary>
/// Opens a store for the current tenant, together with its kasa.
/// </summary>
/// <remarks>
/// <para>Stores have no per-plan cap — tenants may create as many as they need.</para>
///
/// <para><b>The kasa comes with it, in the same save</b> (<see cref="StoreKasa"/>): a store is where
/// sellers take money, and the first collection at a new branch must have somewhere to land without an
/// admin setting a drawer up first.</para>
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
    ILocalizer localizer
) : ICommandHandler<CreateStoreCommand, int>
{
    public async Task<Result<int>> Handle(CreateStoreCommand request, CancellationToken cancellationToken)
    {
        // SuperAdmin has no tenant to open a store in.
        if (currentUser.IsSuperAdmin)
            return Result.Failure<int>(StoreErrors.SuperAdminForbidden);

        if (await context.Stores.AnyAsync(s => s.Name == request.Name, cancellationToken))
            return Result.Failure<int>(StoreErrors.NameAlreadyExists(request.Name));

        // TenantId on both rows is the data scope's, stamped when each is added (ApplicationDbContext).
        var store = new Store { Name = request.Name, Description = request.Description };
        context.Stores.Add(store);

        await StoreKasa.OpenAsync(context, localizer, store, cancellationToken);

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success(store.Id);
    }
}
