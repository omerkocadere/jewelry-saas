namespace KuyumSmart.Application.Products.TenantCategorySettings;

public sealed record GetTenantCategorySettingsQuery : IQuery<List<TenantCategorySettingDto>>;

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
