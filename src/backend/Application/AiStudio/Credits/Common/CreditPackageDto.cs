namespace KuyumSmart.Application.AiStudio.Credits.Common;

/// <summary>A prepaid credit package as shown in the catalog.</summary>
public sealed record CreditPackageDto(
    int Id,
    string Name,
    int Credits,
    int ValidityDays,
    decimal Price,
    decimal EffectivePricePerCredit,
    bool IsActive
);
