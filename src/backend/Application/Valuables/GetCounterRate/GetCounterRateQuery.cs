using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.GetCounterRate;

/// <summary>The has gram rate a fiş rung up now would be sealed at, and where it comes from.</summary>
/// <param name="GramRate">
/// The market's rate — the feed's has alış. <c>null</c> when the feed is silent, which is exactly the
/// state where the counter types one.
/// </param>
/// <param name="Source">
/// Whose figure <paramref name="GramRate"/> is — the feed's, whenever there is one — or <c>null</c>
/// alongside a null rate.
/// </param>
/// <param name="AsOf">When the feed read it.</param>
/// <param name="LastKnown">
/// The feed's newest reading at any age, only when it is silent. A suggestion for the figure the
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
/// <para><b>Read through <see cref="FineGramRates.ForAsync"/>, the reading the completing handler's
/// document board is built from</b> — one pair of it, so nothing else is loaded.</para>
///
/// <para><b>The market's, never the tenant's own has fiyatı.</b> That figure counts what the tenant holds
/// — the Kasa card, Varlıklarım — and seals no fiş (<see cref="Valuer"/>). The read-out and the seal
/// have to be one number: "kalan ≈ 4,580 has" worked out at one rate and written at another is a
/// figure the seller said out loud and the fiş then contradicts.</para>
///
/// <para>A typed figure is not part of the answer: it belongs to the fiş being rung up, and the screen
/// holds it until the command declares it.</para>
///
/// <para><b>Under the basket's rate lock it is the basket's rate</b>, not the live one: the copy the
/// lock holds is the copy the fiş will be sealed on. A lock opened in the feed's silence is silent too
/// — the counter types a rate, and that holds until the next lock.</para>
///
/// <para>Not cacheable: a rate that moves, or one basket's copy of it.</para>
/// </remarks>
public sealed record GetCounterRateQuery(FineMetal Metal, DisplayCurrency Currency, Guid? RateLockId = null)
    : IQuery<CounterRateDto>,
        ITenantScoped,
        IRateLocked;

internal sealed class GetCounterRateQueryHandler(FineGramRates rates, IExchangeRateService exchangeRates)
    : IQueryHandler<GetCounterRateQuery, CounterRateDto>
{
    public async Task<Result<CounterRateDto>> Handle(GetCounterRateQuery request, CancellationToken cancellationToken)
    {
        if (await rates.ForAsync(request.Metal, request.Currency, cancellationToken) is { } rate)
            return Result.Success(new CounterRateDto(rate.Price, rate.Source, rate.AsOf, null, null));

        // Only in the feed's silence: the last-known read is the one the counter types against.
        var lastKnown = await exchangeRates.GetLastKnownMetalGramRateAsync(
            request.Metal.ToSettlementUnit(),
            request.Currency,
            cancellationToken
        );

        return Result.Success(new CounterRateDto(null, null, null, lastKnown?.Price, lastKnown?.AsOf));
    }
}
