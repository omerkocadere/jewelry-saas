using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.GetPriceBoard;

/// <summary>What one unit of a valuable is quoted at on the counter's board.</summary>
/// <param name="UnitPrice">
/// <c>null</c> when nothing quotes it — the feed is down, or no provider carries it. <b>Never a
/// zero:</b> a tile that read 0 would hand the next çeyrek over for nothing.
/// </param>
/// <param name="RateUsed">The market figure behind the price, or <c>null</c> with it.</param>
public sealed record BoardPriceDto(ValuableRefDto Valuable, decimal? UnitPrice, decimal? RateUsed);

/// <summary>
/// Every valuable the counter's tiles can show, priced for one unit on one side of the trade.
/// </summary>
/// <remarks>
/// <para><b>Why a board and not a quote per tile.</b> A tap adds the line at once only when its price
/// is already on the tile, and a tray of fourteen coins asking one at a time — every fifteen seconds —
/// is fourteen requests for what one answers.</para>
///
/// <para><b>The same door as the single quote.</b> Each row goes through
/// <see cref="IValuationService.ValueAsync"/>, which the completing handler also calls, so a tile and
/// the fiş cannot price a valuable two ways. The shop's rows are read once per request by the scoped
/// rate sheet and the feed answers from its own cache, so the loop costs no more than one quote.</para>
///
/// <para>Not cacheable, for <c>ValueValuableQuery</c>'s reason: it is a live quote.</para>
/// </remarks>
public sealed record GetPriceBoardQuery(ValuationSide Side, DisplayCurrency QuoteIn)
    : IQuery<IReadOnlyList<BoardPriceDto>>,
        ITenantScoped;

internal sealed class GetPriceBoardQueryHandler(IValuationService valuation, IGoldCoinCatalog coinCatalog)
    : IQueryHandler<GetPriceBoardQuery, IReadOnlyList<BoardPriceDto>>
{
    public async Task<Result<IReadOnlyList<BoardPriceDto>>> Handle(
        GetPriceBoardQuery request,
        CancellationToken cancellationToken
    )
    {
        var board = new List<BoardPriceDto>();

        foreach (var asset in await ValuablesAsync(cancellationToken))
        {
            var quote = await valuation.ValueAsync(asset, 1m, request.Side, request.QuoteIn, cancellationToken);

            // A reference built from the catalog and the hallmark lists is valid by construction, so a
            // failure here is a defect worth surfacing, not a row to quietly leave out.
            if (quote.IsFailure)
                return Result.Failure<IReadOnlyList<BoardPriceDto>>(quote.Error);

            board.Add(new BoardPriceDto(ValuableRefDto.From(asset), quote.Value.UnitPrice, quote.Value.RateUsed));
        }

        return Result.Success<IReadOnlyList<BoardPriceDto>>(board);
    }

    /// <summary>
    /// Everything a drawer can take in at the counter: the money that can be valued in has, the coins
    /// the shop still trades, and each metal at the hallmarks it exists at.
    /// </summary>
    private async Task<IEnumerable<ValuableRef>> ValuablesAsync(CancellationToken cancellationToken)
    {
        var coins = (await coinCatalog.AllAsync(cancellationToken))
            .Values.Where(coin => coin.IsActive)
            .OrderBy(coin => coin.DisplayOrder)
            .Select(coin => ValuableRef.Coin(coin.Id));

        var cash = Enum.GetValues<SettlementUnit>()
            .Where(unit => unit.IsCurrency() && unit.CanBeValuedInHas())
            .Select(ValuableRef.Cash);

        return cash.Concat(coins)
            .Concat(KaratFineness.GoldBarKarats.Select(ValuableRef.GoldBar))
            .Concat(KaratFineness.GoldKarats.Select(ValuableRef.ScrapGold))
            .Concat(KaratFineness.SilverBarKarats.Select(ValuableRef.SilverBar));
    }
}
