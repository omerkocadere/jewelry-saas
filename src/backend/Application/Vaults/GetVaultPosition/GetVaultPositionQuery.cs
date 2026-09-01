using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Vaults.GetVaultPosition;

/// <summary>
/// What the shop's drawers hold, what it cost to acquire, and what it is worth now.
/// </summary>
/// <remarks>
/// <para>The replay itself is <see cref="VaultPositionReader"/>, shared with the command that resets a
/// cost. All this adds is today's worth, which is the one figure the ledger cannot answer.</para>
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
                    Round(position.Replayed.PureGoldCost),
                    MarketPureGold(
                        position.Asset,
                        position.LedgerQuantity,
                        goldGramRate,
                        metals.Silver?.Price,
                        conversions,
                        coins
                    ),
                    Round(position.Replayed.RealizedPureGold),
                    position.Replayed.UnsealedMovementCount,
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
                        UnitCostPureGold = position.Replayed.PureGoldCost / position.LedgerQuantity,
                    }
                    : row;
            })
            .ToList();

        return Result.Success(new VaultPositionDto(currency, goldGramRate, rows, Fold(rows)));
    }

    /// <summary>
    /// What a holding is worth today in fine gold, with none of the shop's own margin in it.
    /// </summary>
    /// <remarks>
    /// <para><b>Deliberately not <see cref="IValuationService"/>.</b> That applies the tenant's buying
    /// or selling rate, and either one would put the shop's own unearned margin into a figure meant to
    /// say what it is holding. A position is measured at the market, not at the counter.</para>
    ///
    /// <para><b>Metal needs no rate at all.</b> Its worth in has is its fine content, so a gold row
    /// does not move when gold does — which is right, and the reason the cash rows are the ones that
    /// show an exchange loss.</para>
    /// </remarks>
    private static decimal? MarketPureGold(
        ValuableRef asset,
        decimal quantity,
        decimal? goldGramRate,
        decimal? silverGramRate,
        IReadOnlyDictionary<DisplayCurrency, decimal?> conversions,
        IReadOnlyDictionary<int, GoldCoin> coins
    )
    {
        if (goldGramRate is not { } goldRate || goldRate <= 0m)
            return null;

        if (asset.Kind is ValuableKind.Cash)
        {
            // Foreign notes cross to the shop's own money first. A currency the feed carries no pair
            // for gets no figure rather than a guessed one.
            if (asset.Currency?.ToDisplayCurrency() is not { } cash)
                return null;

            return conversions.GetValueOrDefault(cash) is { } factor ? Round(quantity * factor / goldRate) : null;
        }

        if (PureMetal.GoldOf(asset, quantity, coins) is var gold and > 0m)
            return Round(gold);

        // Silver is real metal on a different scale, and only its own gram rate brings it onto this
        // one. Without that rate the row keeps its quantity and loses its valuation.
        var silver = PureMetal.SilverOf(asset, quantity);

        if (silver <= 0m)
            return 0m;

        return silverGramRate is { } silverRate and > 0m ? Round(silver * silverRate / goldRate) : null;
    }

    /// <summary>
    /// The rows as one line. The market total goes null the moment any row could not be valued — a
    /// total that quietly omits a drawer full of sterling is worse than no total.
    /// </summary>
    private static VaultPositionTotalsDto Fold(List<VaultPositionRowDto> rows) =>
        new(
            rows.Sum(r => r.PureGoldCost),
            rows.Any(r => r.MarketPureGold is null) ? null : rows.Sum(r => r.MarketPureGold!.Value),
            rows.Sum(r => r.RealizedPureGold),
            rows.Sum(r => r.UnsealedMovementCount),
            rows.Count(r => !r.IsAnchored),
            rows.Count(r => !r.ReconcilesWithLedger)
        );

    /// <summary>The module's fine-gram precision, applied once at the edge — see <c>VaultPositionMath</c>.</summary>
    private static decimal Round(decimal value) => Math.Round(value, 3, MidpointRounding.AwayFromZero);
}
