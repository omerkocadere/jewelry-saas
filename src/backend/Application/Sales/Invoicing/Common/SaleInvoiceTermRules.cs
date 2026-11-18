using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Sales.Invoicing.Common;

/// <summary>
/// What the rate picked on a fiş's invoice has to be — the same for the preview that figures by it and the issue that
/// goes by it, so the preview never shows what the issue would refuse. The share typed beside it is judged as the tenant's
/// own is (<see cref="LaborShareRules"/>).
/// </summary>
internal static class SaleInvoiceTermRules
{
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
