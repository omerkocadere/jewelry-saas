using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Tenants.Common;

public sealed record TenantSettingsDto(
    bool AllowPublicProducts,
    DisplayCurrency PreferredCurrency,
    LabelType? DefaultLabelType,
    LabelSheetSize? DefaultLabelSheetSize,
    VaultTransferApprovalMode VaultTransferApprovalMode,
    decimal SellerLatitudePercent,
    bool ShowCurrenciesOnPriceScreens
);
