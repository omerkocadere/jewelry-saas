using KuyumSmart.Application.Assets.Common;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Assets.GetAssets;

/// <summary>
/// Everything the shop physically holds — the drawers and the shelves, in one answer.
/// </summary>
/// <param name="StoreId">
/// Optional branch filter. Null is every branch the caller may see, which for a seller is not every
/// branch the shop has — see the handler.
/// </param>
/// <remarks>
/// <para><b>The question this exists for:</b> "dükkânda toplam kaç gram altınım var". No screen could
/// answer it. <c>GetVaultPositionQuery</c> counts only the drawers; <c>GetTenantReportQuery</c> counts
/// only the shelves; nothing added them, and in a real shop the shelf is the larger half by a wide
/// margin — thirty grams in the çekmece against two kilos on the racks.</para>
///
/// <para><b>Physical only, and never cost.</b> A piece's cost in has carries its işçilik and the metal
/// inside it does not, so a screen printing both invites a subtraction that reads as a permanent loss
/// equal to the shop's own labour. Cost lives on the position screen, where both sides of every
/// subtraction are metal — and that split is also what lets this one be readable by every tenant role
/// while that one stays admin-only.</para>
///
/// <para><b>Not cacheable.</b> <c>GetMyVaultsQuery</c>'s reasoning applies word for word: a drawer
/// figure that is thirty seconds stale is one a seller will act on. It also needs no new
/// <c>CacheTags</c> constant, which would have to be added to every product and sale command — and
/// the first one forgotten is a figure that is quietly wrong with nothing on screen to say so.</para>
/// </remarks>
public sealed record GetAssetsQuery(int? StoreId = null) : IQuery<AssetsDto>, ITenantScoped;

internal sealed class GetAssetsQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IGoldCoinCatalog coinCatalog
) : IQueryHandler<GetAssetsQuery, AssetsDto>
{
    public async Task<Result<AssetsDto>> Handle(GetAssetsQuery request, CancellationToken cancellationToken)
    {
        // ── Whose stock this caller may see ──────────────────────────────────
        // The drawers narrow themselves through `Accessible`. The shelves have no such table, so the
        // same rule has to be spelled here: `StoreStaff` and `StockOfficer` are store-scoped and the
        // tenant filter does not narrow to a store, so without this a seller reads every branch's
        // stock through a screen every role opens. Their own store overrides the request — a filter
        // may narrow what they see, never widen it.
        var scope = currentUser.IsAnyAdmin ? request.StoreId : currentUser.StoreId;

        // Fail closed rather than open: a non-admin who belongs to no branch has no branch's stock to
        // read. Answering "everything" here would be the leak this narrowing exists to stop.
        var shelfVisible = currentUser.IsAnyAdmin || currentUser.StoreId is not null;

        var reachableVaults = context
            .Vaults.AsNoTracking()
            .Accessible(currentUser)
            .WhereIf(scope, v => v.StoreId == scope!.Value)
            .Select(v => v.Id);

        var balances = await context
            .VaultBalances.AsNoTracking()
            .Where(b => reachableVaults.Contains(b.VaultId))
            .ToListAsync(cancellationToken);

        // Metal that left a drawer and has not been accepted into the next. It is in neither drawer's
        // balances and it is still the shop's — a transfer is an envelope somebody is carrying across
        // the shop, not a sale. Attributed to the SOURCE drawer: both where it left from, and the only
        // end a store filter or a seller's assignment can place it at.
        var carried = await InTransitTransfers.ReadAsync(context, reachableVaults, cancellationToken);

        // Sequential, never Task.WhenAll: IApplicationDbContext is scoped and not thread-safe.
        var coins = await coinCatalog.AllAsync(cancellationToken);

        var stock = context
            .Products.AsNoTracking()
            .Where(p => p.State == ProductState.Active)
            .WhereIf(!shelfVisible, _ => false)
            .WhereIf(scope, p => p.StoreId == scope!.Value);

        // One pass over the shelves, not two. The hallmark rows and the "how many pieces could not be
        // weighed" line are the same GROUP BY with different aggregates over it, and this screen is
        // deliberately uncached (see AssetsDto) — so a second scan of every active product was paid on
        // every open, by every role.
        //
        // Grouped in SQL and multiplied in memory: the fineness table is a dictionary EF cannot
        // translate. Same split, same reason, as GetTenantReportQuery.
        //
        // Grouped over ALL stock rather than the weighable subset, so the pieces no row can hold — a
        // fixed-cost watch, a chain with no ayar on file — are counted here too. They hold real metal
        // and contribute none of it, so they are counted rather than dropped: every total on the screen
        // is short by whatever they carry and nothing else would say so.
        var groups = await stock
            .GroupBy(p => new { p.MetalType, p.Purity })
            .Select(g => new
            {
                g.Key.MetalType,
                g.Key.Purity,
                Total = g.Count(),
                // A conditional aggregate rather than a filtered query: SUM/COUNT over CASE, which is
                // one scan for both answers.
                Weighable = g.Count(p =>
                    p.PricingMode == PricingMode.GramBased
                    && p.MetalType != null
                    && p.Purity != null
                    && p.NetWeight != null
                ),
                NetWeightGrams = g.Sum(p =>
                    p.PricingMode == PricingMode.GramBased
                        && p.MetalType != null
                        && p.Purity != null
                        && p.NetWeight != null
                        ? p.NetWeight!.Value
                        : 0m
                ),
            })
            .ToListAsync(cancellationToken);

        // `Weighable > 0` is what makes the two `!.Value` reads safe: a group with a weighable row in
        // it has a hallmark and a metal by definition of the count above.
        var shelf = groups.Where(g => g.Weighable > 0).ToList();
        var total = groups.Sum(g => g.Total);
        var uncounted = total - groups.Sum(g => g.Weighable);

        return Result.Success(
            AssetFold.Of(
                // The scope actually applied, not the one asked for: a seller's screen has to say
                // which branch it is showing, and it is theirs whatever the request said.
                scope,
                balances,
                [.. carried.Select(c => (c.Asset, c.Quantity))],
                coins,
                [
                    .. shelf.Select(g => new ShelfGroup(
                        g.MetalType!.Value,
                        g.Purity!.Value,
                        g.Weighable,
                        g.NetWeightGrams
                    )),
                ],
                uncounted,
                total
            )
        );
    }
}
