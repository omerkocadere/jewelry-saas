using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.GetVaultPosition;

/// <summary>
/// What the shop's drawers hold, what it cost to acquire, and what it is worth now.
/// </summary>
/// <remarks>
/// <para>The figures come from <see cref="VaultPositionReader"/>, which reads the drawer's own live
/// position and checks it against the balances. All this adds is today's worth, which is the one
/// figure the ledger cannot answer.</para>
///
/// <para><b>No profit is published here, and that is deliberate.</b> What the shop earned belongs to
/// the movement that earned it — <c>VaultMovement.RealizedProfitPureGold</c> — and a fiş adds its own
/// up. A second figure with the word kâr on it, computed a different way, is how a jeweler ends up
/// with two answers to one question.</para>
///
/// <para><b>Admin-only, enforced at the endpoint.</b> A cost basis is the shop's margin seen from the
/// other end — what it paid — and it is withheld from a seller for the same reason
/// <c>ProfitMargin</c> is.</para>
/// </remarks>
public sealed record GetVaultPositionQuery : IQuery<VaultPositionDto>, ICacheableQuery, ITenantScoped
{
    /// <summary>
    /// Short, because a jeweler who has just rung up a fiş expects the drawer to have noticed. The
    /// interface's default key is used deliberately: nothing narrows this query, so there is only one
    /// answer per tenant to cache.
    /// </summary>
    TimeSpan? ICacheableQuery.Expiration => TimeSpan.FromMinutes(5);

    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.VaultPosition];
}

internal sealed class GetVaultPositionQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IGoldCoinCatalog coinCatalog,
    IExchangeRateService exchangeRates,
    VaultPositionReader reader
) : IQueryHandler<GetVaultPositionQuery, VaultPositionDto>
{
    public async Task<Result<VaultPositionDto>> Handle(
        GetVaultPositionQuery request,
        CancellationToken cancellationToken
    )
    {
        var currency = await context.GetPreferredCurrencyAsync(currentUser, cancellationToken);

        var metals = await exchangeRates.GetMetalRatesAsync(currency, cancellationToken);
        var conversions = await exchangeRates.GetConversionRatesAsync(currency, cancellationToken);
        var coins = await coinCatalog.AllAsync(cancellationToken);
        var positions = await reader.ReadAsync(cancellationToken);

        var goldGramRate = metals.Gold?.Price;

        var rows = positions
            .Select(position =>
            {
                var row = new VaultPositionRowDto(
                    position.Asset.AssetKey,
                    position.Asset.Kind,
                    position.Asset.Currency,
                    position.Asset.Purity,
                    position.Asset.GoldCoinId,
                    position.LedgerQuantity,
                    ValuationMath.RoundFineGrams(position.Held.PureGoldCost),
                    VaultPositionMath.MarketValueInPureGold(
                        position.Asset,
                        position.LedgerQuantity,
                        goldGramRate,
                        metals.Silver?.Price,
                        conversions,
                        coins
                    ),
                    position.Held.UnsealedMovementCount,
                    IsAnchored: position.Anchor is not null,
                    position.Anchor?.EffectiveAt,
                    position.ReconcilesWithLedger,
                    UnitCostPureGold: null
                );

                // Divided out of the replay's own figure rather than the rounded one on the row: an
                // average is a cost over a quantity, and dividing the rounded cost read a declared
                // entry rate of 7.000 back as 6.999,92. `IsComplete` is asked once, of the row, so
                // the three reasons a row is unreadable cannot drift apart here.
                return row.IsComplete && position.LedgerQuantity > 0m
                    ? row with
                    {
                        UnitCostPureGold = position.Held.PureGoldCost / position.LedgerQuantity,
                    }
                    : row;
            })
            .ToList();

        return Result.Success(new VaultPositionDto(currency, goldGramRate, rows, Fold(rows)));
    }

    /// <summary>
    /// The rows as one line. The market total goes null the moment any row could not be valued — a
    /// total that quietly omits a drawer full of sterling is worse than no total.
    /// </summary>
    private static VaultPositionTotalsDto Fold(List<VaultPositionRowDto> rows) =>
        new(
            rows.Sum(r => r.PureGoldCost),
            rows.Any(r => r.MarketPureGold is null) ? null : rows.Sum(r => r.MarketPureGold!.Value),
            rows.Sum(r => r.UnsealedMovementCount),
            rows.Count(r => !r.IsAnchored),
            rows.Count(r => !r.ReconcilesWithLedger)
        );
}
