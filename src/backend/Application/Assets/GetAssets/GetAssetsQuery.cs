using KuyumSmart.Application.Assets.Common;
using KuyumSmart.Application.BankAccounts.Common;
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
/// <para><b>The question this exists for:</b> "mağazada toplam kaç gram altınım var". No screen could
/// answer it. The Kasa screens count only the drawers; <c>GetTenantReportQuery</c> counts only the
/// shelves; nothing added them, and in a real shop the shelf is the larger half by a wide margin —
/// thirty grams in the çekmece against two kilos on the racks.</para>
///
/// <para><b>Never the cost of metal.</b> A piece's cost in has carries its işçilik and the metal inside
/// it does not, so a screen printing both invites a subtraction that reads as a permanent loss equal to
/// the shop's own labour. Stock priced by the piece is the exception that proves it: a watch holds no
/// metal, so its cost has nothing here to be subtracted from — see <c>FixedCostStockDto</c>.</para>
///
/// <para><b>Admin-only, at the endpoint.</b> The screen answers "how much does the shop hold, across its
/// branches", which is an owner's question — a seller already reads the drawers they work and the
/// products on their shelves. The old argument for leaving it open was that it carried no money; that
/// was half true even then, since gram times the posted has rate is one multiplication a seller can do,
/// and it stopped being true at all when fixed-cost stock brought its cost with it. The role narrowing
/// below stays regardless: a policy on an endpoint is one edit away from being loosened, and this
/// handler should not widen when it is.</para>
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
        // tenant filter does not narrow to a store. The endpoint's admin policy already keeps them
        // out; this stays because the boundary belongs to the API rather than to one attribute, and a
        // loosened policy should not silently widen what this returns. Their own store overrides the
        // request — a filter may narrow what they see, never widen it.
        var scope = currentUser.IsAnyAdmin ? request.StoreId : currentUser.StoreId;

        // Fail closed rather than open: a non-admin who belongs to no branch has no branch's stock to
        // read. Answering "everything" here would be the leak this narrowing exists to stop.
        var shelfVisible = currentUser.IsAnyAdmin || currentUser.StoreId is not null;

        var reachableVaults = context
            .Vaults.AsNoTracking()
            .Accessible(currentUser)
            .Drawers()
            .WhereIf(scope, v => v.StoreId == scope!.Value)
            .Select(v => v.Id);

        var balances = await VaultBalanceRows.RowsAsync(
            context.VaultBalances.AsNoTracking().Where(b => reachableVaults.Contains(b.VaultId)),
            cancellationToken
        );

        // The bank accounts, read apart and narrowed by nothing but reach. An account stands in no
        // branch, so the store filter above would drop it and a seller's assignments never name one —
        // which together are exactly the rule the shop asked for: only somebody with no store, meaning
        // an admin, sees what is at the bank.
        //
        // Named and materialised rather than projected to ids: the screen prints one line per account
        // and links it to that account's own ledger, and an account nothing has reached still needs its
        // name and its currency to print a nought. Two or three rows on a table nobody writes to often
        // — the round trip costs less than the join it replaces.
        var bankAccounts = await context
            .Vaults.AsNoTracking()
            .Accessible(currentUser)
            .BankAccounts()
            .Select(v => new BankAccountRow(v.Id, v.Name, v.Currency!.Value))
            .ToListAsync(cancellationToken);

        var bankVaultIds = bankAccounts.Select(a => a.VaultId).ToList();

        var bankBalances = await VaultBalanceRows.RowsAsync(
            context.VaultBalances.AsNoTracking().Where(b => bankVaultIds.Contains(b.VaultId)),
            cancellationToken
        );

        // Metal that left a drawer and has not been accepted into the next. It is in neither drawer's
        // balances and it is still the shop's — a transfer is an envelope somebody is carrying across
        // the shop, not a sale. Attributed to the SOURCE drawer: both where it left from, and the only
        // end a store filter or a seller's assignment can place it at.
        var carried = await InTransitTransfers.ReadAsync(context, reachableVaults, cancellationToken);

        // Sequential, never Task.WhenAll: IApplicationDbContext is scoped and not thread-safe.
        var coins = await coinCatalog.AllAsync(cancellationToken);

        // Nothing to show and nothing to ask for. A predicate that can never hold would still cost the
        // round trip; `shelfVisible` is a branch, so it reads as the condition it is.
        List<ShelfGroup> shelf = [];
        List<FixedCostGroup> fixedStock = [];
        var incomplete = 0;

        if (shelfVisible)
        {
            var stock = context
                .Products.AsNoTracking()
                .Where(p => p.State == ProductState.Active)
                .WhereIf(scope, p => p.StoreId == scope!.Value);

            // One pass over the shelves, not three. Every figure the shelf half prints is an aggregate over
            // the same rows, and this screen is deliberately uncached (see AssetsDto), so each extra scan of
            // every active product would be paid on every open.
            //
            // Grouped in SQL and multiplied in memory: the fineness table is a dictionary EF cannot
            // translate, and the hallmark is in the grouping key, so one multiplication per group answers
            // for every row in it. The dashboard values each row in SQL instead (`StockValuation`) —
            // it has to, because işçilik varies piece by piece and its figure spends it. This one does
            // not: the shelf metal here is physics, and physics is the same for every 14K gram in the
            // group.
            //
            // `FixedCostCurrency` joins the key because two currencies' costs do not add. It is null for
            // every gram-based piece, so it cannot split a hallmark — and the hallmark groups are folded
            // again in memory anyway, so a stray value could not put one hallmark on two rows.
            var groups = await stock
                .GroupBy(p => new
                {
                    p.MetalType,
                    p.Purity,
                    p.FixedCostCurrency,
                })
                .Select(g => new
                {
                    g.Key.MetalType,
                    g.Key.Purity,
                    g.Key.FixedCostCurrency,
                    Total = g.Count(),
                    // MetalType and Purity are the grouping key, so inside a group only the weight varies —
                    // which is what keeps these predicates to one term each rather than repeating the whole
                    // "is this weighable" test in four separate aggregates.
                    Weighed = g.Count(p => p.NetWeight != null),
                    NetWeightGrams = g.Sum(p => p.NetWeight ?? 0m),
                    FixedCount = g.Count(p => p.PricingMode == PricingMode.FixedCost && p.NetWeight == null),
                    FixedCost = g.Sum(p =>
                        p.PricingMode == PricingMode.FixedCost && p.NetWeight == null ? (p.FixedCost ?? 0m) : 0m
                    ),
                })
                .ToListAsync(cancellationToken);

            // ── Three buckets, disjoint and exhaustive ───────────────────────────
            // Weighable:  a metal, a hallmark and a weight, so it becomes has and joins the totals.
            // Fixed:      priced by the piece — a watch. Holds no metal by definition of the mode, and is
            //             stock the shop owns rather than something missing from a figure.
            // Incomplete: the remainder. A gram-based piece with no ayar or no gram on file: real metal the
            //             totals are short by, and the only one of the three that is a fault to go and fix.
            var hallmarked = groups.Where(g => g.MetalType is not null && g.Purity is not null && g.Weighed > 0);

            shelf = hallmarked
                .GroupBy(g => new { Metal = g.MetalType!.Value, Purity = g.Purity!.Value })
                .Select(g => new ShelfGroup(g.Key.Metal, g.Key.Purity, g.Sum(x => x.Weighed), g.Sum(x => x.NetWeightGrams)))
                .ToList();

            fixedStock =
            [
                .. groups
                    .Where(g => g.FixedCostCurrency is not null && g.FixedCount > 0)
                    .GroupBy(g => g.FixedCostCurrency!.Value)
                    .Select(g => new FixedCostGroup(g.Key, g.Sum(x => x.FixedCount), g.Sum(x => x.FixedCost))),
            ];

            incomplete =
                groups.Sum(g => g.Total) - shelf.Sum(g => g.ProductCount) - fixedStock.Sum(g => g.ProductCount);
        }

        return Result.Success(
            AssetFold.Of(
                // The scope actually applied, not the one asked for: a seller's screen has to say
                // which branch it is showing, and it is theirs whatever the request said.
                scope,
                balances,
                bankAccounts,
                bankBalances,
                [.. carried.Select(c => (c.Asset, c.Quantity))],
                coins,
                shelf,
                fixedStock,
                incomplete
            )
        );
    }
}
