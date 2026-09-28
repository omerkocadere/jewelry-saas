using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Tenants.GetSettings;

public sealed record GetTenantSettingsQuery : IQuery<TenantSettingsDto>, ICacheableQuery, ITenantScoped
{
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.TenantSettings];
}

internal sealed class GetTenantSettingsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetTenantSettingsQuery, TenantSettingsDto>
{
    public async Task<Result<TenantSettingsDto>> Handle(
        GetTenantSettingsQuery request,
        CancellationToken cancellationToken
    )
    {
        // SuperAdmin has no tenant — return defaults so the UI uses its own fallback values.
        if (!currentUser.TenantId.HasValue)
            return Result.Success(
                new TenantSettingsDto(true, DisplayCurrency.TRY, null, null, VaultTransferApprovalMode.RequirePermission, 0m, false)
            );

        var dto = await context
            .TenantSettings.Where(s => s.TenantId == currentUser.TenantId.Value)
            .Select(s => new TenantSettingsDto(
                s.AllowPublicProducts,
                s.PreferredCurrency,
                s.DefaultLabelType,
                s.DefaultLabelSheetSize,
                s.VaultTransferApprovalMode,
                s.SellerLatitudePercent,
                s.ShowCurrenciesOnPriceScreens
            ))
            .SingleAsync(cancellationToken);

        return Result.Success(dto);
    }
}
