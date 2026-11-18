namespace KuyumSmart.Application.Vaults.Common;

/// <summary>The fields a drawer carries, on whichever command is writing them.</summary>
/// <remarks>
/// Exists so the create and edit commands share one set of rules. Two copies would drift, and the copy
/// that drifted would be the one letting a 300-character name reach an <c>nvarchar(100)</c> column — a
/// 500 the tenant cannot act on, instead of a field error it can.
/// </remarks>
internal interface IVaultCardFields
{
    string Name { get; }
    string? Code { get; }
    string? Description { get; }
}

internal static class VaultCardRules
{
    /// <summary>Applies the shared drawer rules. Lengths mirror <c>VaultConfiguration</c> exactly.</summary>
    public static void ApplyVaultCardRules<T>(this AbstractValidator<T> validator, ILocalizer localizer)
        where T : IVaultCardFields
    {
        validator.RuleFor(x => x.Name).NotEmpty().MaximumLength(100).WithName(localizer["PropertyName.Name"]);

        // Its own key rather than PropertyName.Code, which reads "Ürün Kodu" — a product's code, and
        // the wrong noun in a message about a drawer.
        validator.RuleFor(x => x.Code).MaximumLength(20).WithName(localizer["PropertyName.VaultCode"]);

        validator.RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
    }
}
