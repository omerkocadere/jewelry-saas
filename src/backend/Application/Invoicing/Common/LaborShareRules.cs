namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>
/// What a workmanship share has to be, wherever one is typed: the shop's own, in its settings, and the one given for a
/// single fiş's invoice.
/// </summary>
/// <remarks>
/// One rule for both. A fiş's invoice starts from the shop's share and may be issued at another — so a share the
/// settings accepted and the invoice dialog then refused, or the other way round, would be the same number judged
/// twice.
/// </remarks>
internal static class LaborShareRules
{
    /// <summary>
    /// A share, when one is given, is strictly between 0 and 100 — at 0 there is no workmanship to charge VAT on, at 100
    /// no metal — and to the hundredth, as it is stored.
    /// </summary>
    /// <remarks>
    /// <b>None given passes.</b> A shop may leave its share unset and a fiş's dialog may leave it to the shop's own;
    /// neither rule below judges a null (pinned by <c>LaborShareRuleTests</c>, since nothing in FluentValidation's
    /// signatures says so).
    /// </remarks>
    public static IRuleBuilderOptions<T, decimal?> LaborShare<T>(
        this IRuleBuilder<T, decimal?> rule,
        ILocalizer localizer
    ) =>
        rule.ExclusiveBetween(0m, 100m)
            .PrecisionScale(5, 2, ignoreTrailingZeros: true)
            .WithName(localizer["PropertyName.LaborSharePercent"]);
}
