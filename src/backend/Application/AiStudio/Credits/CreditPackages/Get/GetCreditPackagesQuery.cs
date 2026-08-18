using KuyumSmart.Application.AiStudio.Credits.Common;

namespace KuyumSmart.Application.AiStudio.Credits.CreditPackages.Get;

/// <summary>
/// Returns the prepaid credit package catalog. Global (not tenant-scoped) and cached under
/// <see cref="CacheTags.CreditPackages"/>. Nothing invalidates that tag today because nothing writes the
/// table at runtime — packages are seeded, and there is no admin surface yet. Any future package
/// create/update/activate command must declare the tag, or the catalog will serve stale prices.
/// </summary>
public sealed record GetCreditPackagesQuery(bool ActiveOnly = false)
    : IQuery<IReadOnlyList<CreditPackageDto>>,
        ICacheableQuery
{
    string ICacheableQuery.CacheKey => $"{nameof(GetCreditPackagesQuery)}:{ActiveOnly}";
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.CreditPackages];
}

internal sealed class GetCreditPackagesQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<GetCreditPackagesQuery, IReadOnlyList<CreditPackageDto>>
{
    public async Task<Result<IReadOnlyList<CreditPackageDto>>> Handle(
        GetCreditPackagesQuery request,
        CancellationToken cancellationToken
    )
    {
        // Materialize then map in memory (Adapt) rather than ProjectToType: the DTO's
        // EffectivePricePerCredit maps from a computed entity property (decimal.Round(Price / Credits))
        // that EF Core can't translate to SQL. The catalog is tiny, so a full read is cheap.
        var packages = await dbContext
            .CreditPackages.AsNoTracking()
            .WhereIf(request.ActiveOnly, p => p.IsActive)
            .OrderBy(p => p.Credits)
            .ToListAsync(cancellationToken);

        IReadOnlyList<CreditPackageDto> dtos = packages.Adapt<List<CreditPackageDto>>();

        return Result.Success(dtos);
    }
}
