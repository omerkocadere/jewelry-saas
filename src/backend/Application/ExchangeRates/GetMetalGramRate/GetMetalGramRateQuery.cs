using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ExchangeRates.GetMetalGramRate;

/// <summary>The rate one gram of fine metal trades at, in the money being converted from.</summary>
/// <param name="GramRate">
/// The rate usable right now. <c>null</c> means the feed has gone silent — the write path cannot use
/// one either, and this is exactly the state where the screen must open its input.
/// </param>
/// <param name="Provider">Which feed supplied <paramref name="GramRate"/>, or <c>null</c> alongside a null rate.</param>
/// <param name="LastKnown">
/// The newest reading, whatever its age. A suggestion only: no price is ever computed from it.
/// </param>
/// <param name="LastKnownAsOf">When that reading was taken. The screen prints its age beside it.</param>
public sealed record MetalGramRateDto(
    decimal? GramRate,
    string? Provider,
    decimal? LastKnown,
    DateTimeOffset? LastKnownAsOf
);

/// <summary>
/// The rate a money residual converts into grams of fine metal at.
/// </summary>
/// <remarks>
/// <para><b>Exists so the counter and the ledger quote one number.</b> A residual carried in grams is
/// read out loud before it is written ("kalan 14,07 gram"), and the seller's figure has to be the one
/// the completing handler records. Both now come from
/// <see cref="IExchangeRateService.GetMetalGramRateAsync"/>.</para>
///
/// <para><b>Not cacheable.</b> It is a live rate off a feed that moves; a cached one would show
/// yesterday's gold price on today's fiş. <c>ExchangeRateService</c> holds its own five-second
/// snapshot cache, which is the right place for it.</para>
///
/// <para><paramref name="Currency"/> is the <i>document's</i> money, not the tenant's preferred
/// currency — a fiş written in dollars converts at the dollar has rate. That is why this takes a
/// parameter instead of reusing the status endpoint, which reads tenant settings.</para>
/// </remarks>
public sealed record GetMetalGramRateQuery(SettlementUnit Unit, DisplayCurrency Currency)
    : IQuery<MetalGramRateDto>;

internal sealed class GetMetalGramRateQueryHandler(IExchangeRateService exchangeRates)
    : IQueryHandler<GetMetalGramRateQuery, MetalGramRateDto>
{
    public async Task<Result<MetalGramRateDto>> Handle(
        GetMetalGramRateQuery request,
        CancellationToken cancellationToken
    )
    {
        var rate = await exchangeRates.GetMetalGramRateAsync(request.Unit, request.Currency, cancellationToken);

        if (rate is not null)
            return Result.Success(new MetalGramRateDto(rate.Price, rate.Source.ToString(), null, null));

        // Only reached in the feed's silence. The POS streams this query on every residual
        // unit/currency change, and GetLastKnownMetalGramRateAsync has no index to serve it — asking
        // it while a fresh rate is already available would turn a full scan into the hot path.
        var lastKnown = await exchangeRates.GetLastKnownMetalGramRateAsync(
            request.Unit,
            request.Currency,
            cancellationToken
        );

        return Result.Success(new MetalGramRateDto(null, null, lastKnown?.Price, lastKnown?.AsOf));
    }
}
