namespace KuyumSmart.Application.Tenants.Common;

public sealed record TenantSettingsDto(
    bool AllowPublicProducts,
    DisplayCurrency PreferredCurrency,
    LabelType? DefaultLabelType,
    LabelSheetSize? DefaultLabelSheetSize,
    decimal SellerLatitudePercent,
    bool ShowCurrenciesOnPriceScreens
);
