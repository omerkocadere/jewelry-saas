using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.ValuationSettings.SaveSettings;

/// <summary>
/// Guards the three numbers the shop's margin on metal is made of.
/// </summary>
/// <remarks>
/// <para>Deliberately not a guard on which figure is larger. A shop that wants to buy above the
/// hallmark to win a customer, or sell below it to clear stock, is making a commercial decision the
/// software has no business refusing. What is refused is a figure that cannot mean anything: a
/// fineness outside 0–1, more decimals than a milyem has, or a duplicate row.</para>
///
/// <para><b>A scrap rate is for a gold karat.</b> Scrap is only gold, so a milyem for a silver purity
/// would be saved, listed nowhere and priced against nothing — a row the sheet never sent and the
/// counter can never use.</para>
///
/// <para><b>Four decimals, because that is what the column holds.</b> A board quotes milyem to the
/// thousandth and shops do use half-milyem steps; a fifth decimal would be rounded away on the way in,
/// so the shop would save one number and price against another with nothing saying so.</para>
/// </remarks>
public class SaveValuationSettingsCommandValidator : AbstractValidator<SaveValuationSettingsCommand>
{
    public SaveValuationSettingsCommandValidator(ILocalizer localizer)
    {
        RuleForEach(x => x.ScrapRates)
            .ChildRules(rate =>
            {
                // Stop at the first failure: a value outside the enum is not a gold karat either, and
                // one bad field should read as one message.
                rate.RuleFor(r => r.Purity)
                    .Cascade(CascadeMode.Stop)
                    .IsInEnum()
                    .Must(KaratFineness.GoldKarats.Contains)
                    .WithMessage(localizer["Valuation.ScrapRateNotGold"])
                    .WithName(localizer["PropertyName.Purity"]);

                // Exclusive of zero: a fineness of nothing prices metal at nothing, and a shop that
                // typed it would pay a customer zero for their gold.
                rate.RuleFor(r => r.BuyFineness)
                    .GreaterThan(0m)
                    .LessThanOrEqualTo(1m)
                    .PrecisionScale(5, 4, ignoreTrailingZeros: true)
                    .WithName(localizer["PropertyName.BuyFineness"]);

                rate.RuleFor(r => r.SellFineness)
                    .GreaterThan(0m)
                    .LessThanOrEqualTo(1m)
                    .PrecisionScale(5, 4, ignoreTrailingZeros: true)
                    .WithName(localizer["PropertyName.SellFineness"]);

                rate.RuleFor(r => r.PureFineness)
                    .GreaterThan(0m)
                    .LessThanOrEqualTo(1m)
                    .PrecisionScale(5, 4, ignoreTrailingZeros: true)
                    .WithName(localizer["PropertyName.PureFineness"]);
            });

        RuleFor(x => x.ScrapRates)
            .Must(rates => rates.Select(r => r.Purity).Distinct().Count() == rates.Count)
            .WithMessage(localizer["Valuation.DuplicateScrapRate"])
            .WithName(localizer["PropertyName.Purity"]);
    }
}
