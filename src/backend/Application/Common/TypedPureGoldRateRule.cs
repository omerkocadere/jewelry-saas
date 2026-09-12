using System.Linq.Expressions;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Common;

/// <summary>
/// The bounds on a has gram rate somebody typed, applied wherever one can be typed.
/// </summary>
/// <remarks>
/// <para><b>One rule, three doors.</b> A fiş, a hand-posted drawer movement and a cari entry each
/// accept a rate for the feed's silence, and each had bounded it with <c>&gt; 0</c> and nothing else —
/// on the one field in the app whose figure cannot be corrected afterwards and which multiplies
/// through every profit column and every metal debt. Every money field beside them has been bounded
/// by <see cref="ValidationLimits.MaxTypedAmount"/> all along.</para>
///
/// <para><b>Written once for the reason <see cref="ValidationLimits"/> gives</b>, and one door more
/// than that class has to worry about: three spellings of a bound is three chances for the fourth
/// door to open without one.</para>
///
/// <para>The last-known read costs a single indexed row and only runs when a rate was actually typed
/// — which is to say, only while the feed is down. It is the same figure the counter is shown under
/// the field, so the client's ±10% notice and the server's refusal are measured against one
/// number.</para>
/// </remarks>
public static class TypedPureGoldRateRule
{
    /// <summary>
    /// Bounds the rate <paramref name="rate"/> names on <typeparamref name="T"/>.
    /// </summary>
    /// <param name="rate">
    /// The typed rate's own property, so a failure lands on the field the counter is looking at. Null
    /// is always valid — while the feed can speak this field is never filled in.
    /// </param>
    /// <param name="currencyOf">
    /// What the rate is denominated in. <c>null</c> where the request names no priceable currency, in
    /// which case there is nothing to compare against and only the two bounds apply.
    /// </param>
    /// <remarks>
    /// Three rules rather than one, because three different things can be wrong with a number and a
    /// counter that is told the wrong one retypes the same figure.
    /// </remarks>
    public static void MustCarryATypedPureGoldRate<T>(
        this AbstractValidator<T> validator,
        Expression<Func<T, decimal?>> rate,
        Func<T, DisplayCurrency?> currencyOf,
        IExchangeRateService exchangeRates,
        ILocalizer localizer
    )
    {
        var rateOf = rate.Compile();

        bool WasTyped(T subject) => rateOf(subject) is not null;

        // Zero is not a rate: it is used as a divisor, and a fiş sealed at zero loses every figure on
        // it. Below zero is not a number anybody typed on purpose.
        validator
            .RuleFor(rate)
            .GreaterThan(0m)
            .When(WasTyped)
            .WithName(localizer["PropertyName.Rate"])
            .WithMessage(localizer["Validation.Rate.Positive"]);

        // The same ceiling every typed decimal in the app has, and for the same reason: past it the
        // figure is a paste or a stuck key, and it lands in a column nothing rewrites.
        validator
            .RuleFor(rate)
            .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
            .When(WasTyped)
            .WithName(localizer["PropertyName.Rate"])
            .WithMessage(localizer.Format("Validation.Price.Max", ValidationLimits.MaxTypedAmount));

        // And the half a ceiling cannot catch: a slipped digit downwards. See PureGoldRateBounds for
        // why this refuses only the absurd and leaves the merely surprising to the counter.
        validator
            .RuleFor(rate)
            .MustAsync(
                async (subject, typed, _, cancellationToken) =>
                {
                    if (typed is not { } value || currencyOf(subject) is not { } currency)
                        return true;

                    var lastKnown = await exchangeRates.GetLastKnownMetalGramRateAsync(
                        SettlementUnit.PureGoldGram,
                        currency,
                        cancellationToken
                    );

                    return PureGoldRateBounds.IsPlausible(value, lastKnown?.Price);
                }
            )
            .When(WasTyped)
            .WithName(localizer["PropertyName.Rate"])
            .WithMessage(localizer["Validation.Rate.Implausible"]);
    }
}
