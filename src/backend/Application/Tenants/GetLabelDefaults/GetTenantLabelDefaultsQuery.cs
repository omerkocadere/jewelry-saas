using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.GetLabelDefaults;

public sealed record GetTenantLabelDefaultsQuery : IQuery<TenantLabelDefaultsDto>, ICacheableQuery, ITenantScoped
{
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.LabelDefaults];
}

internal sealed class GetTenantLabelDefaultsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetTenantLabelDefaultsQuery, TenantLabelDefaultsDto>
{
    public async Task<Result<TenantLabelDefaultsDto>> Handle(
        GetTenantLabelDefaultsQuery request,
        CancellationToken cancellationToken
    )
    {
        // SuperAdmin has no tenant context — return empty defaults so the UI uses its
        // own hard-coded fallback values. This is semantically identical to a tenant
        // that has never saved preferences.
        if (!currentUser.TenantId.HasValue)
            return Result.Success(new TenantLabelDefaultsDto(null, null));

        var tenantId = currentUser.TenantId.Value;

        var dto = await context
            .TenantSettings.Where(s => s.TenantId == tenantId)
            .ProjectToType<TenantLabelDefaultsDto>()
            .FirstOrDefaultAsync(cancellationToken);

        return dto is not null ? Result.Success(dto) : Result.Failure<TenantLabelDefaultsDto>(TenantErrors.NotFound);
    }
}
