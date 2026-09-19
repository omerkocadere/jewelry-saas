using KuyumSmart.Application.Common.Interfaces.Services;

namespace KuyumSmart.Application.Valuables.SaveCoinRates;

/// <summary>
/// Guards the three has multipliers a shop prices sarrafiye with.
/// </summary>
/// <remarks>
/// <para><b>Buying above selling is refused, and this one is a real guard.</b> Unlike the scrap sheet —
/// where buying over the hallmark is a commercial decision to win a customer — a coin bought for more
/// has than it is sold for loses metal on every round trip of the same piece, with nothing on screen
/// explaining why the drawer keeps shrinking. The has çarpanı is deliberately <i>not</i> bounded against
/// the other two: sitting above the alış çarpanı is the ordinary case (that gap is the profit booked on
/// a purchase), and sitting above the satış çarpanı is a shop selling at a loss it may well have chosen.</para>
///
/// <para><b>Three decimals, because that is what the column holds</b> — the module's has precision, and
/// finer than any sarrafiye board quotes. A fourth would be rounded away on the way in, so the shop
/// would save one multiplier and price against another.</para>
///
/// <para><b>1000 has a piece is not a coin.</b> The largest the market mints is a beşibirlik at 33; past
/// three figures the number is a slipped decimal point or a paste, and it lands in the column every
/// coin price is multiplied out of.</para>
/// </remarks>
public class SaveCoinRatesCommandValidator : AbstractValidator<SaveCoinRatesCommand>
{
    /// <summary>Has grams per piece a real coin cannot reach.</summary>
    private const decimal MaxPureGoldGrams = 1000m;

    public SaveCoinRatesCommandValidator(IGoldCoinCatalog coinCatalog, ILocalizer localizer)
    {
        RuleForEach(x => x.Rates)
            .ChildRules(rate =>
            {
                rate.RuleFor(r => r.PureGoldGrams)
                    .GreaterThan(0m)
                    .LessThan(MaxPureGoldGrams)
                    .PrecisionScale(6, 3, ignoreTrailingZeros: true)
                    .WithName(localizer["PropertyName.PureGoldGrams"]);

                rate.RuleFor(r => r.BuyPureGoldGrams)
                    .GreaterThan(0m)
                    .LessThan(MaxPureGoldGrams)
                    .PrecisionScale(6, 3, ignoreTrailingZeros: true)
                    .LessThanOrEqualTo(r => r.SellPureGoldGrams)
                    .WithMessage(localizer["Valuation.CoinBuyOverSell"])
                    .WithName(localizer["PropertyName.BuyPureGoldGrams"]);

                rate.RuleFor(r => r.SellPureGoldGrams)
                    .GreaterThan(0m)
                    .LessThan(MaxPureGoldGrams)
                    .PrecisionScale(6, 3, ignoreTrailingZeros: true)
                    .WithName(localizer["PropertyName.SellPureGoldGrams"]);
            });

        // The catalog read is cached process-wide and the sheet is fourteen rows, so this costs nothing
        // and catches the two ways an id can be wrong: a coin nobody defined, and one the shop retired.
        // Both would store a multiplier no screen lists and no price reads.
        RuleFor(x => x.Rates)
            .MustAsync(
                async (rates, cancellationToken) =>
                {
                    var catalog = await coinCatalog.AllAsync(cancellationToken);

                    return rates.All(r => catalog.TryGetValue(r.GoldCoinId, out var coin) && coin.IsActive);
                }
            )
            .WithMessage(localizer["Valuation.CoinRateUnknownCoin"])
            .WithName(localizer["PropertyName.Coin"]);

        RuleFor(x => x.Rates)
            .Must(rates => rates.Select(r => r.GoldCoinId).Distinct().Count() == rates.Count)
            .WithMessage(localizer["Valuation.DuplicateCoinRate"])
            .WithName(localizer["PropertyName.Coin"]);
    }
}
