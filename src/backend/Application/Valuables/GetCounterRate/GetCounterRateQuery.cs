using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.GetCounterRate;

/// <summary>The has gram rate a fiş rung up now would be sealed at, and where it comes from.</summary>
/// <param name="GramRate">
/// The rate in force — the shop's own has fiyatı for today, else the feed's. <c>null</c> when neither can
/// answer, which is exactly the state where the counter types one.
/// </param>
/// <param name="Source">Whose figure <paramref name="GramRate"/> is, or <c>null</c> alongside a null rate.</param>
/// <param name="AsOf">When the shop set it or the feed read it.</param>
/// <param name="LastKnown">
/// The feed's newest reading at any age, only when nothing is in force. A suggestion for the figure the
/// counter types; no price is ever computed from it.
/// </param>
/// <param name="LastKnownAsOf">When that reading was taken. The screen prints its age beside it.</param>
public sealed record CounterRateDto(
    decimal? GramRate,
    PureGoldRateSource? Source,
    DateTimeOffset? AsOf,
    decimal? LastKnown,
    DateTimeOffset? LastKnownAsOf
);

/// <summary>
/// The rate the counter previews and asks about: the one the fiş will actually be sealed at.
/// </summary>
/// <remarks>
/// <para><b>Read through <see cref="Valuer.RateAsync"/>, the composition the completing handler's board
/// is built from</b> — one pair of it, so the çarpan sheets the read-out never shows are not loaded.</para>
///
/// <para><b>Why one composition.</b> The till used to ask the feed alone, while the fiş is sealed at the
/// shop's own has fiyatı when it has one: with a figure set for the day, "kalan ≈ 4,580 has" was worked
/// out at one rate and written at another, and a quiet feed asked the counter to type a rate the server
/// would then ignore. One composition, shop over market, answers both.</para>
///
/// <para>A typed figure is not part of the answer: it belongs to the fiş being rung up, and the screen
/// holds it until the command declares it.</para>
///
/// <para>Not cacheable: a live rate, and the shop's figure changes the moment the owner saves it.</para>
/// </remarks>
public sealed record GetCounterRateQuery(FineMetal Metal, DisplayCurrency Currency)
    : IQuery<CounterRateDto>,
        ITenantScoped;

internal sealed class GetCounterRateQueryHandler(Valuer valuer, IExchangeRateService exchangeRates)
    : IQueryHandler<GetCounterRateQuery, CounterRateDto>
{
    public async Task<Result<CounterRateDto>> Handle(GetCounterRateQuery request, CancellationToken cancellationToken)
    {
        if (await valuer.RateAsync(request.Metal, request.Currency, cancellationToken) is { } rate)
            return Result.Success(new CounterRateDto(rate.Price, rate.Source, rate.AsOf, null, null));

        // Only in the silence of both: the last-known read is the one the counter types against.
        var lastKnown = await exchangeRates.GetLastKnownMetalGramRateAsync(
            request.Metal.ToSettlementUnit(),
            request.Currency,
            cancellationToken
        );

        return Result.Success(new CounterRateDto(null, null, null, lastKnown?.Price, lastKnown?.AsOf));
    }
}
