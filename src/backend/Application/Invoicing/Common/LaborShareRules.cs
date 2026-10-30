namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>
/// What a workmanship share has to be, wherever one is typed: the tenant's own, in its settings, and the one given for
/// a single fiş's invoice or online order's.
/// </summary>
/// <remarks>
/// One rule for the tenant's own and a fiş's (<see cref="LaborShare{T}"/>). A fiş's invoice starts from the tenant's share and
/// may be issued at another — so a share the settings accepted and the invoice dialog then refused, or the other way
/// round, would be the same number judged twice. An online order's has a wider rule of its own
/// (<see cref="OrderLaborShare{T}"/>), which every share the settings accept passes.
/// </remarks>
internal static class LaborShareRules
{
    /// <summary>
    /// The most a share may be, in percent. The VAT on an invoice comes out of the share, so a share typed too high is
    /// VAT the tenant pays out of its own pocket — and the tenant's own share is applied to every online order with
    /// nobody looking. The screens warn well before this (<c>HIGH_LABOR_SHARE</c> in the client's
    /// <c>labor-share.ts</c>) and refuse beyond it.
    /// </summary>
    /// <remarks>
    /// A rule of the input and not of the plan: <c>SpecialBasePlan</c> still takes any share strictly between 0 and
    /// 100, so an invoice already cut, or a share stored before this ceiling, is never refused when it is read back.
    /// </remarks>
    public const decimal MaxPercent = 30m;

    /// <summary>
    /// The most the owner may give one online order's invoice by hand — the owner's rule (2026-10-20): the order is in
    /// front of them as they type it, unlike the tenant's own share, which the run applies to every order unseen.
    /// </summary>
    public const decimal OrderMaxPercent = 50m;

    /// <summary>
    /// A share, when one is given, is above 0 — at 0 there is no workmanship to charge VAT on — and no more than
    /// <see cref="MaxPercent"/>, and to the hundredth, as it is stored.
    /// </summary>
    /// <remarks>
    /// <b>None given passes.</b> A tenant may leave its share unset and a fiş's dialog may leave it to the tenant's
    /// own; neither rule below judges a null (pinned by <c>LaborShareRuleTests</c>, since nothing in FluentValidation's
    /// signatures says so).
    /// </remarks>
    public static IRuleBuilderOptions<T, decimal?> LaborShare<T>(
        this IRuleBuilder<T, decimal?> rule,
        ILocalizer localizer
    ) => rule.GreaterThan(0m).UpTo(MaxPercent, localizer);

    /// <summary>
    /// The share the owner gives one online order's invoice by hand: 0 to <see cref="OrderMaxPercent"/>. At 0 the order
    /// is invoiced as ikas sells it, a plain sale with VAT on all of it and no gold or workmanship line.
    /// </summary>
    /// <remarks>
    /// Only here. A fiş's 0 would be a special base (805, 808) with no workmanship, which the base <i>is</i>; and the
    /// tenant's own share stays above 0, since the automatic run applies it to every order with nobody looking.
    /// </remarks>
    public static IRuleBuilderOptions<T, decimal?> OrderLaborShare<T>(
        this IRuleBuilder<T, decimal?> rule,
        ILocalizer localizer
    ) => rule.GreaterThanOrEqualTo(0m).UpTo(OrderMaxPercent, localizer);

    /// <summary>What both rules ask past their floor: their ceiling, the hundredth, and the field's name.</summary>
    private static IRuleBuilderOptions<T, decimal?> UpTo<T>(
        this IRuleBuilder<T, decimal?> rule,
        decimal most,
        ILocalizer localizer
    ) =>
        rule.LessThanOrEqualTo(most)
            .PrecisionScale(5, 2, ignoreTrailingZeros: true)
            .WithName(localizer["PropertyName.LaborSharePercent"]);
}
