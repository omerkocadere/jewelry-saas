using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.ValueValuable;

/// <summary>What the counter is quoted for a valuable, before the jeweler argues with it.</summary>
/// <param name="UnitPrice">
/// <c>null</c> when nothing quotes this valuable: sterling, a coin no provider carries, or anything
/// at all while the feed is down. <b>The screen must leave the field empty on null, never fill it
/// with a zero</b> — a seller who does not look would hand the piece over for nothing.
/// </param>
/// <param name="RateUsed">
/// The market figure behind the quote — a gram rate for metal, the coin's own quote for a coin — or
/// <c>null</c> when there is none.
/// </param>
public sealed record ValuationDto(decimal? UnitPrice, decimal? Amount, decimal PureGoldGrams, decimal? RateUsed);

/// <summary>
/// Prices one valuable for the POS screen — the number that pre-fills the line before the seller
/// overwrites it.
/// </summary>
/// <remarks>
/// <para>Not cacheable, deliberately: it is a quote off a rate that moves, and a cached one would
/// pre-fill yesterday's gold price into today's fiş — or, under a rate lock, one basket's copy into
/// another's. <c>IExchangeRateService</c> already holds its own five-second cache, which is the right
/// place for it.</para>
///
/// <para>The same service the completing handler calls, so the price the seller was shown and the
/// rate the document records come from one door — and, with the basket's rate lock on both, from one
/// copy.</para>
/// </remarks>
public sealed record ValueValuableQuery(
    ValuableKind Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    decimal Quantity,
    ValuationSide Side,
    /// <summary>The money to quote in. Distinct from <paramref name="Currency"/>, which is what the
    /// cash <i>is</i> — a dollar tender quoted in lira sets both, and they are different facts.</summary>
    DisplayCurrency QuoteIn,
    /// <summary>The basket's rate lock: the quote comes off the rate copy it holds instead of the live one.</summary>
    Guid? RateLockId = null
) : IQuery<ValuationDto>, ITenantScoped, IRateLocked
{
    internal ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);
}

internal sealed class ValueValuableQueryHandler(IValuationService valuation)
    : IQueryHandler<ValueValuableQuery, ValuationDto>
{
    public async Task<Result<ValuationDto>> Handle(ValueValuableQuery request, CancellationToken cancellationToken)
    {
        var asset = request.Asset;

        if (!asset.IsValid())
            return Result.Failure<ValuationDto>(ValuableErrors.InvalidReference(asset.AssetKey));

        var result = await valuation.ValueAsync(
            asset,
            request.Quantity,
            request.Side,
            request.QuoteIn,
            cancellationToken
        );

        return result.IsFailure
            ? Result.Failure<ValuationDto>(result.Error)
            : Result.Success(
                new ValuationDto(
                    result.Value.UnitPrice,
                    result.Value.Amount,
                    result.Value.PureGoldGrams,
                    result.Value.RateUsed
                )
            );
    }
}
