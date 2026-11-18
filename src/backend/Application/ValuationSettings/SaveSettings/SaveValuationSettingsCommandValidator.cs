using System.Linq.Expressions;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ValuationSettings.SaveSettings;

/// <summary>
/// Guards the three numbers the tenant's margin on metal is made of.
/// </summary>
/// <remarks>
/// <para><b>No setting that loses the tenant metal is saved: alış ≤ hasa dönüşüm çarpanı ≤ satış, on every
/// row of every family.</b> A buying figure over the çarpan pays a customer for more has than the tenant
/// then counts — every purchase books a loss. A selling figure under it takes in less has than the piece
/// counted for — every sale books one. Both used to be allowed as "a commercial decision"; the owner's
/// rule is that the board may not be set to lose, and a one-off concession belongs on the fiş, where the
/// seller types the agreed price and the profit shows it. The ordering also covers alış ≤ satış, which is
/// why that rule has no line of its own.</para>
///
/// <para><b>Gold may not be bought or counted over its hallmark.</b> Gold taken in goes to a refinery, which
/// pays for the metal in it and not a milyem more; an alış or çarpan over the mark books profit and has that
/// will never be paid for, and the loss surfaces the day the metal is sold. Its satış may pass 1 — gram altın is
/// sold above its metal, as a certified piece — bounded only by the digit-slip ceiling. The silver bar is the
/// other exception: all three of its figures may.</para>
///
/// <para><b>A gold rate is for a gold karat, and a bar rate for the bar.</b> A milyem for a silver purity on the
/// gold sheet would be saved, listed nowhere and priced against nothing — a row the sheet never sent and the
/// counter can never use.</para>
///
/// <para><b>A milyem is a whole number: three decimals.</b> The sheet types 890, not 0,890 — the way a
/// product's işçilik is typed — so a fourth decimal is half a milyem the box cannot show and would round
/// away on the next save, the tenant pricing against a figure it never typed. The column still holds four;
/// the validator is the narrower door. The floor follows from it: the smallest positive figure is one
/// milyem (0,001), which is also what a jeweler's old "0,89" would otherwise become in a box that reads
/// thousandths.</para>
///
/// <para>A coin's figures carry three decimals, the module's has precision, and stop short of 1000 has a
/// piece: the heaviest coin minted is a beşibirlik at 33, so past three figures the number is a slipped
/// decimal point.</para>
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
        RuleForEach(x => x.GoldRates)
            .ChildRules(rate =>
            {
                // Stop at the first failure: a value outside the enum is not a gold karat either, and
                // one bad field should read as one message.
                rate.RuleFor(r => r.Purity)
                    .Cascade(CascadeMode.Stop)
                    .IsInEnum()
                    .Must(KaratFineness.GoldKarats.Contains)
                    .WithMessage(localizer["Valuation.GoldRateNotGold"])
                    .WithName(localizer["PropertyName.Purity"]);

                FinenessFigures(rate, maxBuy: 1m, maxSell: ValidationLimits.MaxFineConversion, maxPure: 1m, localizer);

                ForbidLoss(rate, r => r.BuyFineness, r => r.PureFineness, r => r.SellFineness, localizer);

                // Only once the karat is known to be gold: GetFineness has nothing to say about a value
                // outside the enum, and the purity rule above already says what is wrong with it.
                rate.RuleFor(r => r.PureFineness)
                    .Must((r, pure) => pure <= r.Purity.GetFineness())
                    .When(r => KaratFineness.GoldKarats.Contains(r.Purity))
                    .WithMessage(r => localizer.Format("Valuation.PureOverHallmark", r.Purity.GetMark()))
                    .WithName(localizer["PropertyName.PureFineness"]);
            });

        // NotNull leads each sheet's chain and stops it: a body that leaves a list out binds it as null,
        // and the list-wide rules below would dereference it — a 500 where the caller is owed a 400.
        // The screen always sends all four, empty or not.
        RuleFor(x => x.GoldRates)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(rates => rates.Select(r => r.Purity).Distinct().Count() == rates.Count)
            .WithMessage(localizer["Valuation.DuplicateGoldRate"])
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
                    .WithName(localizer["PropertyName.BuyFineness"]);

                rate.RuleFor(r => r.SellPureGoldGrams)
                    .GreaterThan(0m)
                    .LessThan(MaxCoinPureGoldGrams)
                    .PrecisionScale(6, 3, ignoreTrailingZeros: true)
                    .WithName(localizer["PropertyName.SellFineness"]);

                ForbidLoss(rate, r => r.BuyPureGoldGrams, r => r.PureGoldGrams, r => r.SellPureGoldGrams, localizer);
            });

        // The catalog read is cached process-wide and the sheet is fourteen rows, so this costs nothing
        // and catches the two ways an id can be wrong: a coin nobody defined, and one the tenant retired.
        // Both would store a multiplier no screen lists and no price reads.
        RuleFor(x => x.CoinRates)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(rates => rates.Select(r => r.GoldCoinId).Distinct().Count() == rates.Count)
            .WithMessage(localizer["Valuation.DuplicateCoinRate"])
            .MustAsync(
                async (rates, cancellationToken) =>
                {
                    var catalog = await coinCatalog.AllAsync(cancellationToken);

                    return rates.All(r => catalog.TryGetValue(r.GoldCoinId, out var coin) && coin.IsActive);
                }
            )
            .WithMessage(localizer["Valuation.CoinRateUnknownCoin"])
            .WithName(localizer["PropertyName.Coin"]);

        RuleForEach(x => x.SilverBarRates)
            .ChildRules(rate =>
            {
                // The silver bar exists at 999 and nowhere else. A figure for anything else would be a setting
                // for an instrument the tenant cannot hold.
                rate.RuleFor(r => r.Purity)
                    .Cascade(CascadeMode.Stop)
                    .IsInEnum()
                    .Must(KaratFineness.SilverBarKarats.Contains)
                    .WithMessage(localizer["Valuation.SilverBarRateNotQuoted"])
                    .WithName(localizer["PropertyName.Purity"]);

                // Above 1 on all three figures — see ValidationLimits.MaxFineConversion. A certified bar carries a
                // premium over its metal; gold taken in does not.
                FinenessFigures(
                    rate,
                    maxBuy: ValidationLimits.MaxFineConversion,
                    maxSell: ValidationLimits.MaxFineConversion,
                    maxPure: ValidationLimits.MaxFineConversion,
                    localizer
                );

                ForbidLoss(rate, r => r.BuyFineness, r => r.PureFineness, r => r.SellFineness, localizer);
            });

        RuleFor(x => x.SilverBarRates)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(rates => rates.Select(r => r.Purity).Distinct().Count() == rates.Count)
            .WithMessage(localizer["Valuation.DuplicateSilverBarRate"])
            .WithName(localizer["PropertyName.Purity"]);

        RuleForEach(x => x.FineRates).SetValidator(new FineRateInputValidator(localizer, exchangeRates));

        RuleFor(x => x.FineRates)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(rates => rates.Select(r => (r.Metal, r.Currency)).Distinct().Count() == rates.Count)
            .WithMessage(localizer["Valuation.DuplicateFineRate"])
            .WithName(localizer["PropertyName.Rate"]);

        // The has line: alış ≤ 1 ≤ satış — ForbidLoss's ordering with the has itself as the çarpan. Buying a
        // gram of has for more than a gram of has, or selling it for less, loses metal on every trade.
        RuleFor(x => x.PureGoldRate!)
            .ChildRules(rate =>
            {
                rate.RuleFor(r => r.BuyFineness)
                    .GreaterThan(0m)
                    .PrecisionScale(4, 3, ignoreTrailingZeros: true)
                    .WithName(localizer["PropertyName.BuyFineness"]);

                rate.RuleFor(r => r.BuyFineness)
                    .LessThanOrEqualTo(ValuationRates.PureFineness)
                    .WithMessage(localizer["Valuation.PureGoldBuyOverHas"])
                    .WithName(localizer["PropertyName.BuyFineness"]);

                rate.RuleFor(r => r.SellFineness)
                    .LessThanOrEqualTo(ValidationLimits.MaxFineConversion)
                    .PrecisionScale(4, 3, ignoreTrailingZeros: true)
                    .WithName(localizer["PropertyName.SellFineness"]);

                rate.RuleFor(r => r.SellFineness)
                    .GreaterThanOrEqualTo(ValuationRates.PureFineness)
                    .WithMessage(localizer["Valuation.PureGoldSellUnderHas"])
                    .WithName(localizer["PropertyName.SellFineness"]);
            })
            .When(x => x.PureGoldRate is not null);

        RuleForEach(x => x.CurrencyRates)
            .ChildRules(rate =>
            {
                rate.RuleFor(r => r.Currency)
                    .Must(currency => ValuationRates.SpreadCurrencies.Contains(currency))
                    .WithMessage(localizer["Valuation.CurrencyRateNotQuoted"])
                    .WithName(localizer["PropertyName.Currency"]);

                // Zero is allowed and means "the market's own side". Negative is not: under the bid on
                // the way in means paying more than the market, a loss on every note the tenant takes.
                rate.RuleFor(r => r.BuyMargin)
                    .InclusiveBetween(0m, MaxCurrencySpread)
                    .PrecisionScale(18, 4, ignoreTrailingZeros: true)
                    .WithName(localizer["PropertyName.BuyMargin"]);

                rate.RuleFor(r => r.SellMargin)
                    .InclusiveBetween(0m, MaxCurrencySpread)
                    .PrecisionScale(18, 4, ignoreTrailingZeros: true)
                    .WithName(localizer["PropertyName.SellMargin"]);
            });

        RuleFor(x => x.CurrencyRates)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(rates => rates.Select(r => r.Currency).Distinct().Count() == rates.Count)
            .WithMessage(localizer["Valuation.DuplicateCurrencyRate"])
            .WithName(localizer["PropertyName.Currency"]);
    }

    /// <summary>
    /// A ceiling on a note's spread, in lira — a guard against the missing decimal point (30 for 0,30), not a
    /// price policy: a dollar trades around 49 (2026-09), and a spread of 10 is already a fifth of it. The
    /// settings page previews the resulting kur, which is what catches the slipped digit (5 for 0,50).
    /// </summary>
    private const decimal MaxCurrencySpread = 10m;

    /// <summary>
    /// A hallmark row's three figures, each a whole milyem in [1, its own ceiling] — three decimals, the lowest
    /// of which is the floor.
    /// </summary>
    /// <remarks>
    /// Above zero: a fineness of nothing prices metal at nothing, and a tenant that typed it would pay a
    /// customer zero for their gold. The ceilings are the one thing gold and the silver bar disagree on.
    /// </remarks>
    private static void FinenessFigures(
        AbstractValidator<Common.FinenessRateDto> rate,
        decimal maxBuy,
        decimal maxSell,
        decimal maxPure,
        ILocalizer localizer
    )
    {
        rate.RuleFor(r => r.BuyFineness)
            .GreaterThan(0m)
            .LessThanOrEqualTo(maxBuy)
            .PrecisionScale(4, 3, ignoreTrailingZeros: true)
            .WithName(localizer["PropertyName.BuyFineness"]);

        rate.RuleFor(r => r.SellFineness)
            .GreaterThan(0m)
            .LessThanOrEqualTo(maxSell)
            .PrecisionScale(4, 3, ignoreTrailingZeros: true)
            .WithName(localizer["PropertyName.SellFineness"]);

        rate.RuleFor(r => r.PureFineness)
            .GreaterThan(0m)
            .LessThanOrEqualTo(maxPure)
            .PrecisionScale(4, 3, ignoreTrailingZeros: true)
            .WithName(localizer["PropertyName.PureFineness"]);
    }

    /// <summary>
    /// alış ≤ hasa dönüşüm çarpanı ≤ satış — the one ordering every family shares. See the class remarks.
    /// </summary>
    /// <remarks>
    /// Each refusal lands on the figure that crossed the line — the alış when it passes the çarpan, the
    /// satış when it falls under it — so the screen puts the message under the box to change. One rule for
    /// three row shapes rather than three copies of it: a family written out on its own is a family that
    /// one day gets the ordering wrong.
    /// </remarks>
    private static void ForbidLoss<T>(
        InlineValidator<T> rate,
        Expression<Func<T, decimal>> buy,
        Func<T, decimal> pure,
        Expression<Func<T, decimal>> sell,
        ILocalizer localizer
    )
    {
        rate.RuleFor(buy)
            .Must((r, value) => value <= pure(r))
            .WithMessage(localizer["Valuation.BuyOverPure"])
            .WithName(localizer["PropertyName.BuyFineness"]);

        rate.RuleFor(sell)
            .Must((r, value) => value >= pure(r))
            .WithMessage(localizer["Valuation.SellUnderPure"])
            .WithName(localizer["PropertyName.SellFineness"]);
    }
}

/// <summary>
/// Guards the one figure on this sheet that outranks the market.
/// </summary>
/// <remarks>
/// <para><b>A cleared pair is valid and is the whole of "follow the feed".</b> Every rule below is
/// skipped for a <c>null</c> price, so a tenant can hand back a row it no longer wants without reaching for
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

        // Zero is refused rather than read as "clear this" — clearing is null, and a tenant that typed a zero
        // meant something else. The digit-slip bound matters more here than on a fiş: a tenant figure wins
        // over the feed and stays in force, so a slip misprices every document until somebody notices.
        this.ApplyTypedGramRateRules(
            x => x.GramPrice,
            x => x.Metal.ToSettlementUnit(),
            x => x.Currency,
            localizer,
            exchangeRates
        );

        RuleFor(x => x.GramPrice)
            .PrecisionScale(18, 4, ignoreTrailingZeros: true)
            .When(x => x.GramPrice is not null)
            .WithName(localizer["PropertyName.Rate"]);
    }
}
