using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Rules on a product code that more than one product feature applies. The <c>When</c> deciding
/// whether a rule runs at all stays with each caller.
/// </summary>
public static class ProductCodeRuleBuilder
{
    /// <summary>
    /// A code the caller supplied, for create and update alike.
    /// </summary>
    /// <remarks>
    /// Lengths are measured trimmed, because that is what both handlers store
    /// (<c>request.Code.Trim()</c>): a plain <c>MinimumLength</c> would let <c>"  A  "</c> clear
    /// the floor and land in the column as <c>"A"</c>. <c>Transform</c> would say this in one
    /// line, but FluentValidation 12 removed it. The null checks keep a missing code to the one
    /// message <c>NotEmpty</c> already reports.
    /// </remarks>
    public static IRuleBuilderOptions<T, string?> ProductCode<T>(
        this IRuleBuilder<T, string?> rule,
        ILocalizer localizer
    ) =>
        rule.NotEmpty()
            .WithMessage(localizer["Validation.Code.Required"])
            .Must(code => code is null || code.Trim().Length >= ProductCodeRules.MinLength)
            .WithMessage(localizer.Format("Validation.Code.MinLength", ProductCodeRules.MinLength))
            .Must(code => code is null || code.Trim().Length <= ProductCodeRules.MaxLength)
            .WithMessage(localizer.Format("Validation.Code.MaxLength", ProductCodeRules.MaxLength))
            .WithName(localizer["PropertyName.Code"]);

    /// <summary>
    /// A <c>Contains</c> filter over the code column, for the live list and the recycle bin alike.
    /// Bounds what the user typed into a search box, not what a product's code may be.
    /// </summary>
    public static IRuleBuilderOptions<T, string?> ProductCodeFilter<T>(
        this IRuleBuilder<T, string?> rule,
        ILocalizer localizer
    )
    {
        // Two characters is a legitimate prefix to search on; below that the query is all noise.
        const int minFragment = 2;

        return rule.MinimumLength(minFragment)
            .WithMessage(localizer.Format("Validation.Code.MinLength", minFragment))
            .MaximumLength(ProductCodeRules.MaxLength)
            .WithMessage(localizer.Format("Validation.Code.MaxLength", ProductCodeRules.MaxLength))
            .WithName(localizer["PropertyName.Code"]);
    }
}
