using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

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
///
/// <para><b>Sarrafiye is the one place buying above selling is refused</b>, and it is a real guard.
/// Unlike scrap — where buying over the hallmark is a commercial decision to win a customer — a coin
/// bought for more has than it is sold for loses metal on every round trip of the same piece, with
/// nothing on screen explaining why the drawer keeps shrinking. Its hasa dönüşüm çarpanı is deliberately
/// <i>not</i> bounded against the other two: sitting above the alış milyemi is the ordinary case (that
/// gap is the profit booked on a purchase), and above the satış milyemi is a shop selling at a loss it
/// may well have chosen. A coin's figures carry three decimals, the module's has precision, and stop
/// short of 1000 has a piece: the heaviest coin minted is a beşibirlik at 33, so past three figures the
/// number is a slipped decimal point.</para>
/// </remarks>
public class SaveValuationSettingsCommandValidator : AbstractValidator<SaveValuationSettingsCommand>
{
    /// <summary>Has grams per piece a real coin cannot reach.</summary>
    private const decimal MaxCoinPureGoldGrams = 1000m;

    public SaveValuationSettingsCommandValidator(
        ILocalizer localizer,
        IExchangeRateService exchangeRates,
        IGoldCoinCatalog coinCatalog
    )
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

        RuleForEach(x => x.CoinRates)
            .ChildRules(rate =>
            {
                rate.RuleFor(r => r.PureGoldGrams)
                    .GreaterThan(0m)
                    .LessThan(MaxCoinPureGoldGrams)
                    .PrecisionScale(6, 3, ignoreTrailingZeros: true)
                    .WithName(localizer["PropertyName.PureFineness"]);

                rate.RuleFor(r => r.BuyPureGoldGrams)
                    .GreaterThan(0m)
                    .LessThan(MaxCoinPureGoldGrams)
                    .PrecisionScale(6, 3, ignoreTrailingZeros: true)
                    .LessThanOrEqualTo(r => r.SellPureGoldGrams)
                    .WithMessage(localizer["Valuation.CoinBuyOverSell"])
                    .WithName(localizer["PropertyName.BuyFineness"]);

                rate.RuleFor(r => r.SellPureGoldGrams)
                    .GreaterThan(0m)
                    .LessThan(MaxCoinPureGoldGrams)
                    .PrecisionScale(6, 3, ignoreTrailingZeros: true)
                    .WithName(localizer["PropertyName.SellFineness"]);
            });

        // The catalog read is cached process-wide and the sheet is fourteen rows, so this costs nothing
        // and catches the two ways an id can be wrong: a coin nobody defined, and one the shop retired.
        // Both would store a multiplier no screen lists and no price reads.
        RuleFor(x => x.CoinRates)
            .MustAsync(
                async (rates, cancellationToken) =>
                {
                    var catalog = await coinCatalog.AllAsync(cancellationToken);

                    return rates.All(r => catalog.TryGetValue(r.GoldCoinId, out var coin) && coin.IsActive);
                }
            )
            .WithMessage(localizer["Valuation.CoinRateUnknownCoin"])
            .WithName(localizer["PropertyName.Coin"]);

        RuleFor(x => x.CoinRates)
            .Must(rates => rates.Select(r => r.GoldCoinId).Distinct().Count() == rates.Count)
            .WithMessage(localizer["Valuation.DuplicateCoinRate"])
            .WithName(localizer["PropertyName.Coin"]);

        RuleForEach(x => x.BarRates)
            .ChildRules(rate =>
            {
                // A bar exists only at the hallmarks the market quotes one at — 14K, 22K, 24K and 999.
                // A çarpan for anything else would be a setting for an instrument the shop cannot hold.
                rate.RuleFor(r => r.Purity)
                    .Cascade(CascadeMode.Stop)
                    .IsInEnum()
                    .Must(purity =>
                        KaratFineness.GoldBarKarats.Contains(purity) || KaratFineness.SilverBarKarats.Contains(purity)
                    )
                    .WithMessage(localizer["Valuation.BarRateNotQuoted"])
                    .WithName(localizer["PropertyName.Purity"]);

                // Above 1 is allowed here and nowhere else on this sheet — see
                // ValidationLimits.MaxFineConversion. A bar carries a premium over its metal; hurda does not.
                rate.RuleFor(r => r.PureFineness)
                    .GreaterThan(0m)
                    .LessThanOrEqualTo(ValidationLimits.MaxFineConversion)
                    .PrecisionScale(5, 4, ignoreTrailingZeros: true)
                    .WithName(localizer["PropertyName.PureFineness"]);
            });

        RuleFor(x => x.BarRates)
            .Must(rates => rates.Select(r => r.Purity).Distinct().Count() == rates.Count)
            .WithMessage(localizer["Valuation.DuplicateBarRate"])
            .WithName(localizer["PropertyName.Purity"]);

        RuleForEach(x => x.FineRates).SetValidator(new FineRateInputValidator(localizer, exchangeRates));

        RuleFor(x => x.FineRates)
            .Must(rates => rates.Select(r => (r.Metal, r.Currency)).Distinct().Count() == rates.Count)
            .WithMessage(localizer["Valuation.DuplicateFineRate"])
            .WithName(localizer["PropertyName.Rate"]);
    }
}

/// <summary>
/// Guards the one figure on this sheet that outranks the market.
/// </summary>
/// <remarks>
/// <para><b>A cleared pair is valid and is the whole of "follow the feed".</b> Every rule below is
/// skipped for a <c>null</c> price, so a shop can hand back a row it no longer wants without reaching for
/// a second endpoint.</para>
///
/// <para>A child validator because the digit-slip bound is measured against <i>this</i> pair's own last
/// known rate — has gümüş in lira and has altın in dollars have nothing to say about each other.</para>
/// </remarks>
internal sealed class FineRateInputValidator : AbstractValidator<Common.FineRateInput>
{
    public FineRateInputValidator(ILocalizer localizer, IExchangeRateService exchangeRates)
    {
        RuleFor(x => x.Metal).IsInEnum().WithName(localizer["PropertyName.Metal"]);
        RuleFor(x => x.Currency).IsInEnum().WithName(localizer["PropertyName.Currency"]);

        // Zero is not a rate: it divides money into has, and a board carrying it would lose every figure
        // on every fiş measured against it. Refused rather than read as "clear this" — clearing is null,
        // and a shop that typed a zero meant something else.
        RuleFor(x => x.GramPrice)
            .GreaterThan(0m)
            .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
            .WithMessage(localizer.Format("Validation.Price.Max", ValidationLimits.MaxTypedAmount))
            .PrecisionScale(18, 4, ignoreTrailingZeros: true)
            .When(x => x.GramPrice is not null)
            .WithName(localizer["PropertyName.Rate"]);

        // And the half a ceiling cannot catch: a slipped digit downwards. See PureGoldRateBounds for why
        // this refuses only the absurd. It matters more here than on a fiş — a shop figure wins over the
        // feed and stays in force, so a slip here misprices every document until somebody notices.
        RuleFor(x => x.GramPrice)
            .MustAsync(
                async (entry, price, cancellationToken) =>
                {
                    var lastKnown = await exchangeRates.GetLastKnownMetalGramRateAsync(
                        entry.Metal.ToSettlementUnit(),
                        entry.Currency,
                        cancellationToken
                    );

                    return PureGoldRateBounds.IsPlausible(price!.Value, lastKnown?.Price);
                }
            )
            .When(x => x.GramPrice is > 0m)
            .WithName(localizer["PropertyName.Rate"])
            .WithMessage(localizer["Validation.Rate.Implausible"]);
    }
}
