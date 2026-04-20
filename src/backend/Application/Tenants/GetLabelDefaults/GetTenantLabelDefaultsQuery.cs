using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.GetLabelDefaults;

public sealed record GetTenantLabelDefaultsQuery : IQuery<TenantLabelDefaultsDto>, ICacheableQuery, ITenantScoped
{
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.LabelDefaults];
}

internal sealed class GetTenantLabelDefaultsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetTenantLabelDefaultsQuery, TenantLabelDefaultsDto>,
        ITenantScoped
{
    public async Task<Result<TenantLabelDefaultsDto>> Handle(
        GetTenantLabelDefaultsQuery request,
        CancellationToken cancellationToken
    )
    {
        var dto = await context
            .TenantSettings.Where(s => s.TenantId == currentUser.TenantId!.Value)
            .ProjectToType<TenantLabelDefaultsDto>()
            .FirstOrDefaultAsync(cancellationToken);

        return dto is not null ? Result.Success(dto) : Result.Failure<TenantLabelDefaultsDto>(TenantErrors.NotFound);
    }
}
