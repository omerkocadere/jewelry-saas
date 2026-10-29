using KuyumSmart.Application.Stores.Common;
using KuyumSmart.Domain.Stores;

namespace KuyumSmart.Application.Stores.GetStoreById;

/// <summary>
/// Query to get a store by its ID: a shop's own, or any shop's for the platform — the id is the boundary.
/// </summary>
public sealed record GetStoreByIdQuery(int Id) : IQuery<StoreDto>, ITenantScoped, IOpenToSuperAdmin;

internal sealed class GetStoreByIdQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetStoreByIdQuery, StoreDto>
{
    public async Task<Result<StoreDto>> Handle(GetStoreByIdQuery request, CancellationToken cancellationToken)
    {
        var store = await (context.DataScope.IsPlatform ? context.Stores.AcrossShops() : context.Stores)
            .Where(s => s.Id == request.Id)
            .ProjectToType<StoreDto>()
            .FirstOrDefaultAsync(cancellationToken);

        if (store is null)
        {
            return Result.Failure<StoreDto>(StoreErrors.NotFound(request.Id));
        }

        return Result.Success(store);
    }
}
