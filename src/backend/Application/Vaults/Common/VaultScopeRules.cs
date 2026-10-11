namespace KuyumSmart.Application.Vaults.Common;

/// <summary>The rules every read that takes a <see cref="IVaultScope"/> shares.</summary>
/// <remarks>
/// One copy for the three of them — the history, its valuable picker and its person picker — because
/// the picker that accepts what the history refuses is a screen whose filters disagree. An id that
/// names nothing is not refused here: it is <see cref="VaultScope"/>'s to answer, as "no such vault".
/// </remarks>
internal static class VaultScopeRules
{
    public static void ApplyVaultScopeRules<T>(this AbstractValidator<T> validator, ILocalizer localizer)
        where T : IVaultScope
    {
        validator
            .RuleFor(x => x.VaultId)
            .GreaterThan(0)
            .When(x => x.VaultId.HasValue)
            .WithName(localizer["PropertyName.VaultId"]);

        validator
            .RuleFor(x => x.StoreId)
            .GreaterThan(0)
            .When(x => x.StoreId.HasValue)
            .WithName(localizer["PropertyName.StoreId"]);
    }
}
