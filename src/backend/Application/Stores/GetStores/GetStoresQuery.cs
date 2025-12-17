using KuyumSmart.Application.Stores.Common;

namespace KuyumSmart.Application.Stores.GetStores;

public sealed record GetStoresQuery : IQuery<List<StoreDto>>;

internal sealed class GetStoresQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetStoresQuery, List<StoreDto>>
{
    public async Task<Result<List<StoreDto>>> Handle(GetStoresQuery request, CancellationToken cancellationToken)
    {
        // SuperAdmin cannot query stores (no tenant context)
        if (currentUser.TenantId is null)
        {
            return Result.Success(new List<StoreDto>());
        }

        var stores = await context.Stores.OrderBy(s => s.Name).ProjectToListAsync<StoreDto>(cancellationToken);

        return Result.Success(stores);
    }
}
