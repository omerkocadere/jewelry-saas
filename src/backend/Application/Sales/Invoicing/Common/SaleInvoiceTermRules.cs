using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Sales.Invoicing.Common;

/// <summary>
/// What the share and the rate typed on a fiş's invoice have to be — the same for the preview that figures them and the
/// issue that goes by them, so the preview never shows what the issue would refuse.
/// </summary>
internal static class SaleInvoiceTermRules
{
    /// <summary>
    /// A share, when one is typed, is strictly between 0 and 100 — at 0 there is no workmanship to charge VAT on, at 100
    /// no metal — to the hundredth, as the shop's own share is.
    /// </summary>
    public static IRuleBuilderOptions<T, decimal?> LaborShare<T>(
        this IRuleBuilder<T, decimal?> rule,
        ILocalizer localizer
    ) =>
        rule.ExclusiveBetween(0m, 100m)
            .PrecisionScale(5, 2, ignoreTrailingZeros: true)
            .WithName(localizer["PropertyName.LaborSharePercent"]);

    /// <summary>A rate, when one is picked, is one of the law's (<see cref="TaxSchemes.AllowedVatPercents"/>).</summary>
    public static IRuleBuilderOptions<T, decimal?> VatRate<T>(
        this IRuleBuilder<T, decimal?> rule,
        ILocalizer localizer
    ) =>
        rule.Must(rate => rate is null || TaxSchemes.AllowedVatPercents.Contains(rate.Value))
            .WithMessage(
                localizer.Format(
                    "Validation.Invoicing.VatPercent.NotAllowed",
                    string.Join(", ", TaxSchemes.AllowedVatPercents.Select(r => $"%{r:0.##}"))
                )
            )
            .WithName(localizer["PropertyName.VatPercent"]);
}
