using System.Linq.Expressions;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.Common;

/// <summary>What a has gram rate somebody typed is allowed to be — at the counter or on the tenant's board.</summary>
/// <remarks>
/// <para><b>Three rules rather than one</b>, because three different things can be wrong with a number
/// and a person told the wrong one retypes the same figure: zero (a divisor, and a board valued at zero
/// loses every figure on it), past the ceiling every typed decimal in the app has (a paste or a stuck
/// key), and a slipped digit downwards, which a ceiling cannot catch — see
/// <see cref="PureGoldRateBounds"/> for why that refuses only the absurd.</para>
///
/// <para><b>One copy for both places a rate can be typed.</b> Written per validator the two drifted: one
/// answered a zero with FluentValidation's stock sentence instead of the app's own. A <c>null</c> rate
/// passes all three — on the tenant's board that is "follow the feed" — and the last-known read, a single
/// indexed row, runs only for a figure above zero.</para>
/// </remarks>
internal static class TypedGramRateRules
{
    public static void ApplyTypedGramRateRules<T>(
        this AbstractValidator<T> validator,
        Expression<Func<T, decimal?>> rate,
        Func<T, SettlementUnit> metalOf,
        Func<T, DisplayCurrency> currencyOf,
        ILocalizer localizer,
        IExchangeRateService exchangeRates
    )
    {
        var rateOf = rate.Compile();

        validator
            .RuleFor(rate)
            .GreaterThan(0m)
            .WithName(localizer["PropertyName.Rate"])
            .WithMessage(localizer["Validation.Rate.Positive"]);

        validator
            .RuleFor(rate)
            .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
            .WithName(localizer["PropertyName.Rate"])
            .WithMessage(localizer.Format("Validation.Price.Max", ValidationLimits.MaxTypedAmount));

        validator
            .RuleFor(rate)
            .MustAsync(
                async (entry, typed, cancellationToken) =>
                {
                    var lastKnown = await exchangeRates.GetLastKnownMetalGramRateAsync(
                        metalOf(entry),
                        currencyOf(entry),
                        cancellationToken
                    );

                    return PureGoldRateBounds.IsPlausible(typed!.Value, lastKnown?.Price);
                }
            )
            .When(entry => rateOf(entry) is > 0m)
            .WithName(localizer["PropertyName.Rate"])
            .WithMessage(localizer["Validation.Rate.Implausible"]);
    }
}
