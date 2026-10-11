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

internal sealed class GetTenantCategorySettingsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetTenantCategorySettingsQuery, List<TenantCategorySettingDto>>
{
    public async Task<Result<List<TenantCategorySettingDto>>> Handle(
        GetTenantCategorySettingsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Open to a shopless SuperAdmin because the session's lookups ask for it at sign-in, and what "no
        // shop" means here is no shop's margins. Read through, the tenant filter would lift and hand back
        // every shop's rows merged into one list with nothing to tell them apart.
        if (currentUser.TenantId is null)
            return Result.Success(new List<TenantCategorySettingDto>());

        var settings = await context.TenantCategorySettings.ProjectToListAsync<TenantCategorySettingDto>(
            cancellationToken
        );

        return Result.Success(settings);
    }
}
