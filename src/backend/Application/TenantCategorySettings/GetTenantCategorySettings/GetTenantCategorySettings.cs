using KuyumSmart.Application.TenantCategorySettings.Common;

namespace KuyumSmart.Application.TenantCategorySettings.GetTenantCategorySettings;

public sealed record GetTenantCategorySettingsQuery
    : IQuery<List<TenantCategorySettingDto>>,
        ICacheableQuery,
        ITenantScoped,
        IOpenToSuperAdmin
{
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.TenantCategorySettings];
}

internal sealed class GetTenantCategorySettingsQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetTenantCategorySettingsQuery, List<TenantCategorySettingDto>>
{
    public async Task<Result<List<TenantCategorySettingDto>>> Handle(
        GetTenantCategorySettingsQuery request,
        CancellationToken cancellationToken
    )
    {
        var settings = await context.TenantCategorySettings.ProjectToListAsync<TenantCategorySettingDto>(
            cancellationToken
        );

        return Result.Success(settings);
    }
}
