using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ExchangeRates.GetMetalGramRate;

/// <summary>The rate one gram of fine metal trades at, in the money being converted from.</summary>
/// <param name="GramRate">
/// <c>null</c> when no provider has a usable rate. The screen leaves the figure blank rather than
/// showing a zero — a residual of "0 gram" is a debt that quietly disappears.
/// </param>
/// <param name="Provider">Which feed supplied it, or <c>null</c> alongside a null rate.</param>
public sealed record MetalGramRateDto(decimal? GramRate, string? Provider);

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

        return Result.Success(new MetalGramRateDto(rate?.Price, rate?.Source.ToString()));
    }
}
