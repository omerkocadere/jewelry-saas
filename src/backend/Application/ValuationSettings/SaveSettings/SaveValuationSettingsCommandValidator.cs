using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.ValuationSettings.SaveSettings;

/// <summary>
/// Guards the two numbers the shop's margin is made of.
/// </summary>
/// <remarks>
/// <para>Deliberately not a guard on which side is larger. A shop that wants to buy above the
/// hallmark to win a customer, or sell below it to clear stock, is making a commercial decision the
/// software has no business refusing. What is refused is a figure that cannot mean anything: a
/// fineness outside 0–1, a duplicate row, or a margin so large it is a typo.</para>
///
/// <para><b>A scrap rate is for a gold karat.</b> Scrap is only gold, so a milyem for a silver purity
/// would be saved, listed nowhere and priced against nothing — a row the sheet never sent and the
/// counter can never use.</para>
///
/// <para><b>Coin margins are non-negative, and that one is a real guard.</b> Each column already says
/// which way it widens the spread; a negative value would quietly narrow it instead, putting the shop
/// inside the wholesale spread on every piece — an outcome nobody sets on purpose and nothing on
/// screen would explain.</para>
/// </remarks>
public class SaveValuationSettingsCommandValidator : AbstractValidator<SaveValuationSettingsCommand>
{
    /// <summary>A shop takes a few percent over the market. Past this it is a mistyped figure.</summary>
    private const decimal MaxMarginPercent = 100m;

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

        RuleForEach(x => x.CoinMargins)
            .ChildRules(margin =>
            {
                // Exclusive of 100 on the buy side, and that bound is arithmetic rather than taste:
                // ValuationMath.Coin prices a purchase at quote × (1 − margin/100), so exactly 100
                // offers the customer zero for their çeyrek. It passed InclusiveBetween, priced at
                // 0,00, and pre-filled that into the POS as a genuine quote — IsQuoted is true, so
                // the nullable-price design that exists to stop a coin leaving for nothing never
                // saw it. Selling has no such edge: 100 doubles the price, which is merely dear.
                margin
                    .RuleFor(m => m.BuyMarginPercent)
                    .GreaterThanOrEqualTo(0m)
                    .LessThan(MaxMarginPercent)
                    .WithName(localizer["PropertyName.BuyMargin"]);

                margin
                    .RuleFor(m => m.SellMarginPercent)
                    .InclusiveBetween(0m, MaxMarginPercent)
                    .WithName(localizer["PropertyName.SellMargin"]);
            });

        RuleFor(x => x.CoinMargins)
            .Must(margins => margins.Select(m => m.GoldCoinId).Distinct().Count() == margins.Count)
            .WithMessage(localizer["Valuation.DuplicateCoinMargin"])
            .WithName(localizer["PropertyName.Coin"]);
    }
}
