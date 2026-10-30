using KuyumSmart.Application.Tenants.Common;

namespace KuyumSmart.Application.Tenants.GetSettings;

public sealed record GetTenantSettingsQuery
    : IQuery<TenantSettingsDto>,
        ICacheableQuery,
        ITenantScoped,
        IOpenToSuperAdmin
{
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.TenantSettings];
}

internal sealed class GetTenantSettingsQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetTenantSettingsQuery, TenantSettingsDto>
{
    public async Task<Result<TenantSettingsDto>> Handle(
        GetTenantSettingsQuery request,
        CancellationToken cancellationToken
    )
    {
        // A scope with no tenant — the SuperAdmin's — has no settings row: the defaults, so the UI uses its own
        // fallback values. A tenant's row comes through the tenant filter.
        if (context.DataScope.TenantId is null)
            return Result.Success(new TenantSettingsDto(true, DisplayCurrency.TRY, null, null, 0m, false));

        var dto = await context
            .TenantSettings.Select(s => new TenantSettingsDto(
                s.AllowPublicProducts,
                s.PreferredCurrency,
                s.DefaultLabelType,
                s.DefaultLabelSheetSize,
                s.SellerLatitudePercent,
                s.ShowCurrenciesOnPriceScreens
            ))
            .SingleAsync(cancellationToken);

        return Result.Success(dto);
    }
}
