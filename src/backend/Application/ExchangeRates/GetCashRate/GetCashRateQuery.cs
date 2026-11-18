using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ExchangeRates.GetCashRate;

/// <summary>A foreign note's market kur against lira: the bid the counter buys under, the ask it sells over.</summary>
public sealed record CashRateDto(SettlementUnit Currency, decimal? Bid, decimal? Ask, DateTimeOffset? AsOf);

/// <summary>
/// The market's bid and ask on a dollar or euro note, against lira.
/// </summary>
/// <remarks>
/// Exists for the valuation settings page, which previews the kur a tenant's own spread would charge on
/// top of the market — the same pair and the same market side
/// <see cref="Application.Valuables.Common.ValuationService"/> reads for an actual note sale, so the
/// preview can never show a kur the counter would not really trade at.
/// </remarks>
public sealed record GetCashRateQuery(SettlementUnit Currency) : IQuery<CashRateDto>;

internal sealed class GetCashRateQueryHandler(IExchangeRateService exchangeRates)
    : IQueryHandler<GetCashRateQuery, CashRateDto>
{
    public async Task<Result<CashRateDto>> Handle(GetCashRateQuery request, CancellationToken cancellationToken)
    {
        // The counter's own read (NoteMarket), so the preview cannot show a kur the counter would not
        // charge. The validator lets only the spread currencies through, so ToDisplayCurrency() is never null.
        var market = await exchangeRates.GetNoteMarketAsync(
            request.Currency.ToDisplayCurrency()!.Value,
            cancellationToken
        );

        return market is null
            ? new CashRateDto(request.Currency, null, null, null)
            : new CashRateDto(request.Currency, market.BuyingPrice, market.SellingPrice, market.QueryDate);
    }
}
