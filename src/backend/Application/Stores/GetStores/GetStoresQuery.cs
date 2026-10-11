using KuyumSmart.Application.Stores.Common;

namespace KuyumSmart.Application.Stores.GetStores;

public sealed record GetStoresQuery : IQuery<List<StoreDto>>, ICacheableQuery, ITenantScoped, IOpenToSuperAdmin
{
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.Stores];
}

internal sealed class GetStoresQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetStoresQuery, List<StoreDto>>
{
    public async Task<Result<List<StoreDto>>> Handle(GetStoresQuery request, CancellationToken cancellationToken)
    {
        var stores = await context.Stores.OrderBy(s => s.Name).ProjectToListAsync<StoreDto>(cancellationToken);

        return Result.Success(stores);
    }
}
