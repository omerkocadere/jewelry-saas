using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.ValueValuable;

/// <summary>What the counter is quoted for a valuable, before the jeweler argues with it.</summary>
/// <param name="RateUsed">
/// The market rate behind the quote, or <c>null</c> when there is none — sterling, or a coin whose
/// gram rate is unavailable. Null is the screen's cue that the operator must type a price.
/// </param>
public sealed record ValuationDto(decimal UnitPrice, decimal Amount, decimal PureGoldGrams, decimal? RateUsed);

/// <summary>
/// Prices one valuable for the POS screen — the number that pre-fills the line before the seller
/// overwrites it.
/// </summary>
/// <remarks>
/// <para>Not cacheable, deliberately: it is a live quote off a rate that moves, and a cached one
/// would pre-fill yesterday's gold price into today's fiş. <c>IExchangeRateService</c> already holds
/// its own five-second cache, which is the right place for it.</para>
///
/// <para>The same service the completing handler calls, so the price the seller was shown and the
/// rate the document records come from one door.</para>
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
    DisplayCurrency QuoteIn
) : IQuery<ValuationDto>, ITenantScoped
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
