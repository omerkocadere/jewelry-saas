namespace KuyumSmart.Application.Products.TenantCategorySettings;

using KuyumSmart.Domain.Products;

public sealed record GetTenantCategorySettingsQuery : IQuery<List<TenantCategorySettingDto>>;

internal sealed class GetTenantCategorySettingsQueryHandler(IApplicationDbContext context, ITenantService tenantService)
    : IQueryHandler<GetTenantCategorySettingsQuery, List<TenantCategorySettingDto>>
{
    public async Task<Result<List<TenantCategorySettingDto>>> Handle(
        GetTenantCategorySettingsQuery request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = tenantService.TenantId;

        if (!tenantId.HasValue)
        {
            return Result.Failure<List<TenantCategorySettingDto>>(TenantCategorySettingsErrors.NoTenantContext);
        }

        var settings = await context.TenantCategorySettings.ProjectToListAsync<TenantCategorySettingDto>(
            cancellationToken
        );

        return Result.Success(settings);
    }
}
