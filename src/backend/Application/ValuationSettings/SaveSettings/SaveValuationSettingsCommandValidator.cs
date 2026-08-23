using KuyumSmart.Application.ValuationSettings.Common;

namespace KuyumSmart.Application.ValuationSettings.SaveSettings;

/// <summary>
/// Guards the two numbers the shop's margin is made of.
/// </summary>
/// <remarks>
/// Deliberately not a guard on which side is larger. A shop that wants to buy above the hallmark to
/// win a customer, or sell below it to clear stock, is making a commercial decision the software has
/// no business refusing. What is refused is a figure that cannot mean anything: a fineness outside
/// 0–1, a duplicate row, or a premium so large it is a typo.
/// </remarks>
public class SaveValuationSettingsCommandValidator : AbstractValidator<SaveValuationSettingsCommand>
{
    /// <summary>A coin trades a few percent either side of melt. Past this it is a mistyped figure.</summary>
    private const decimal MaxPremiumPercent = 100m;

    public SaveValuationSettingsCommandValidator(ILocalizer localizer)
    {
        RuleForEach(x => x.ScrapRates)
            .ChildRules(rate =>
            {
                rate.RuleFor(r => r.Purity).IsInEnum().WithName(localizer["PropertyName.Purity"]);

                // Exclusive of zero: a fineness of nothing prices metal at nothing, and a shop that
                // typed it would pay a customer zero for their gold.
                rate.RuleFor(r => r.BuyFineness)
                    .GreaterThan(0m)
                    .LessThanOrEqualTo(1m)
                    .WithName(localizer["PropertyName.BuyFineness"]);

                rate.RuleFor(r => r.SellFineness)
                    .GreaterThan(0m)
                    .LessThanOrEqualTo(1m)
                    .WithName(localizer["PropertyName.SellFineness"]);
            });

        RuleFor(x => x.ScrapRates)
            .Must(rates => rates.Select(r => r.Purity).Distinct().Count() == rates.Count)
            .WithMessage(localizer["Valuation.DuplicateScrapRate"])
            .WithName(localizer["PropertyName.Purity"]);

        RuleForEach(x => x.CoinPremiums)
            .ChildRules(premium =>
            {
                premium
                    .RuleFor(p => p.BuyPremiumPercent)
                    .InclusiveBetween(-MaxPremiumPercent, MaxPremiumPercent)
                    .WithName(localizer["PropertyName.BuyPremium"]);

                premium
                    .RuleFor(p => p.SellPremiumPercent)
                    .InclusiveBetween(-MaxPremiumPercent, MaxPremiumPercent)
                    .WithName(localizer["PropertyName.SellPremium"]);
            });

        RuleFor(x => x.CoinPremiums)
            .Must(premiums => premiums.Select(p => p.GoldCoinId).Distinct().Count() == premiums.Count)
            .WithMessage(localizer["Valuation.DuplicateCoinPremium"])
            .WithName(localizer["PropertyName.Coin"]);
    }
}
