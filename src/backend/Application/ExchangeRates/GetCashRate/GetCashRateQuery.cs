using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ExchangeRates.GetCashRate;

/// <summary>A foreign note's market kur against lira: the bid the counter buys under, the ask it sells over.</summary>
public sealed record CashRateDto(SettlementUnit Currency, decimal? Bid, decimal? Ask, DateTimeOffset? AsOf);

/// <summary>
/// The market's bid and ask on a dollar or euro note, against lira.
/// </summary>
/// <remarks>
/// Exists for the valuation settings page, which previews the kur a shop's own spread would charge on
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
        // The pair and the side the counter reads in ValuationService.NoteInLiraAsync — one source, so the
        // preview cannot show a kur the counter would not charge. The validator lets only USD/EUR through,
        // so ToDisplayCurrency() is never null here.
        var pair = RatePairs.ForCross(request.Currency.ToDisplayCurrency()!.Value, DisplayCurrency.TRY).Code;
        var market = (await exchangeRates.GetPairSnapshotAsync(pair, cancellationToken)).ChosenRate;

        return market is { BuyingPrice: > 0m, SellingPrice: > 0m }
            ? new CashRateDto(request.Currency, market.BuyingPrice, market.SellingPrice, market.QueryDate)
            : new CashRateDto(request.Currency, null, null, null);
    }
}
