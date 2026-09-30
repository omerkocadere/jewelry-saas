using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// Prices every valuable, and the has line, the same: <see cref="Buy"/> on the buy side, <see cref="Sell"/> on
/// the sell side — for a test about which lines a board draws, not about what any of them costs.
/// </summary>
internal sealed class FixedValuation : IValuationService
{
    public const decimal Buy = 6_950m;
    public const decimal Sell = 7_050m;

    public Task<Result<ValuationResult>> ValueAsync(
        ValuableRef asset,
        decimal quantity,
        ValuationSide side,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    )
    {
        var price = side == ValuationSide.Buy ? Buy : Sell;
        return Task.FromResult(Result.Success(new ValuationResult(price, price, 0m, 7_000m)));
    }

    public Task<decimal?> QuotePureGoldAsync(
        ValuationSide side,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    ) => Task.FromResult<decimal?>(side == ValuationSide.Buy ? Buy : Sell);
}
