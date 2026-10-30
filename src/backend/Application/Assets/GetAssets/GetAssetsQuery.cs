using KuyumSmart.Application.Assets.Common;
using KuyumSmart.Application.BankAccounts.Common;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Confidentiality;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Assets.GetAssets;

/// <summary>
/// Everything the tenant holds, in the has a fiş would count it at — the drawers and the shelves, in one
/// answer.
/// </summary>
/// <param name="StoreId">
/// Optional branch filter. Null is every branch the caller may see, which for a seller is not every
/// branch the tenant has — see the handler.
/// </param>
/// <remarks>
/// <para><b>The question this exists for:</b> "mağazada toplam kaç gram altınım var". No screen could
/// answer it. The Kasa screens count only the drawers; <c>GetTenantReportQuery</c> counts only the
/// shelves; nothing added them, and in a real tenant the shelf is the larger half by a wide margin —
/// thirty grams in the çekmece against two kilos on the racks.</para>
///
/// <para><b>One has, both halves, and neither is the physics.</b> The shelves count each piece at
/// <c>net gram × (milyem + işçilik)</c> through <c>StockValuation</c>; the drawers count every valuable at
/// the tenant's own has çarpanı and has milyemi through the request's <c>ValuationBoard</c>, which is what
/// the Kasa card, a transfer and a fiş all use. The owner's ruling was that "Has Altın" means one thing
/// wherever it is printed, and this screen used to disagree with every other one twice over — shelves at
/// their bare hallmark, 30-40% under the dashboard, and drawers at the catalog's figures rather than the
/// tenant's. What is still refused is printing <i>both</i> a shelf piece's has and the metal inside it: the
/// difference is nothing but the tenant's own labour, and a reader would subtract it as a loss. See
/// <c>AssetsDto</c> for the whole list of sums this refuses.</para>
///
/// <para><b>Which makes the shelf half a cost, and gates it.</b> İşçilik beside a purity and a weight is
/// what the piece cost, so the response goes through <c>ProductConfidentiality</c>: a caller without
/// <c>CanSeeProductCost</c> reads the drawers whole and the shelves as counts and grams, with no has on
/// them and none on the total that contains them. Stock priced by the piece leaves with it, since its
/// cost is a cost outright.</para>
///
/// <para><b>Admin-only, at the endpoint, and that is a second lock rather than the only one.</b> The
/// screen answers "how much does the tenant hold, across its branches", which is an owner's question — a
/// seller already reads the drawers they work and the products on their shelves. The narrowing here and
/// the gate above stay regardless: a policy on an endpoint is one edit away from being loosened, and this
/// handler must not widen when it is.</para>
///
/// <para><b>Not cacheable.</b> <c>GetMyVaultsQuery</c>'s reasoning applies word for word: a drawer
/// figure that is thirty seconds stale is one a seller will act on. It also needs no new
/// <c>CacheTags</c> constant, which would have to be added to every product and sale command — and
/// the first one forgotten is a figure that is quietly wrong with nothing on screen to say so.</para>
/// </remarks>
public sealed record GetAssetsQuery(int? StoreId = null) : IQuery<AssetsDto>, ITenantScoped;

internal sealed class GetAssetsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser, Valuer valuer)
    : IQueryHandler<GetAssetsQuery, AssetsDto>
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
        // which together are exactly the rule the tenant asked for: only somebody with no store, meaning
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
        // balances and it is still the tenant's — a transfer is an envelope somebody is carrying from one
        // drawer to the next, not a sale. Attributed to the SOURCE drawer: both where it left from, and the
        // only end a store filter or a seller's assignment can place it at.
        var carried = await InTransitTransfers.ReadAsync(context, reachableVaults, cancellationToken);

        // Sequential, never Task.WhenAll: IApplicationDbContext is scoped and not thread-safe.
        //
        // The holdings board — the one the Kasa card and a transfer are measured against: this tenant's has
        // çarpanı per coin and has milyemi per hallmark, which a fiş counts at too, and for money the tenant's
        // own has fiyatı over the market's. Read once for the whole answer rather than per drawer row: two
        // rows priced off two readings would not add up to the total printed over them.
        var board = await valuer.HoldingsBoardAsync(cancellationToken);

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
            // Valued row by row in SQL, through the one projection the dashboard reads — the has spends
            // each piece's own işçilik, so unlike physical metal it cannot be recovered by multiplying a
            // group's total weight by the hallmark in its key. That is also why the multiplication left
            // this handler: the rule now lives in StockValuation, where both screens read it.
            //
            // `FixedCostCurrency` joins the key because two currencies' costs do not add. It is null for
            // every gram-based piece, so it cannot split a hallmark — and the hallmark groups are folded
            // again in memory anyway, so a stray value could not put one hallmark on two rows.
            var groups = await StockValuation
                .Measure(stock)
                .GroupBy(x => new
                {
                    x.MetalType,
                    x.Purity,
                    x.FixedCostCurrency,
                })
                .Select(g => new
                {
                    g.Key.MetalType,
                    g.Key.Purity,
                    g.Key.FixedCostCurrency,
                    // MetalType and Purity are the grouping key, so inside a group only the weight varies —
                    // which is what keeps these predicates to one term each rather than repeating the whole
                    // "is this weighable" test in four separate aggregates.
                    Weighed = g.Count(x => x.NetWeight != null),
                    NetWeightGrams = g.Sum(x => x.NetWeight ?? 0m),
                    // The has columns exclude a fixed-cost piece by being null for it, with no predicate
                    // saying so, and skip a card whose işçilik nobody typed — which `Incomplete` counts.
                    FineGold = g.Sum(x => x.FineGold),
                    FineSilver = g.Sum(x => x.FineSilver),
                    Incomplete = g.Count(x => x.Incomplete),
                    FixedCount = g.Count(x => x.PricingMode == PricingMode.FixedCost),
                    FixedCost = g.Sum(x => x.PricingMode == PricingMode.FixedCost ? (x.FixedCost ?? 0m) : 0m),
                })
                .ToListAsync(cancellationToken);

            // ── What each bucket is ──────────────────────────────────────────────
            // Rows:       a metal, a hallmark and a weight. Counted and weighed here; valued only as far
            //             as StockValuation could value each piece.
            // Fixed:      priced by the piece — a watch. Holds no metal by definition of the mode, and is
            //             stock the tenant owns rather than something missing from a figure.
            // Incomplete: a gram-based card with a field missing, işçilik included. `ValuedStock`'s own
            //             predicate rather than the remainder of the other two, because "is this card
            //             incomplete" and "can this piece be valued" are one question — see ShelfAssetsDto
            //             for why the count deliberately overlaps the rows above it.
            var hallmarked = groups.Where(g => g.MetalType is not null && g.Purity is not null && g.Weighed > 0);

            shelf = hallmarked
                .GroupBy(g => new { Metal = g.MetalType!.Value, Purity = g.Purity!.Value })
                .Select(g => new ShelfGroup(
                    g.Key.Metal,
                    g.Key.Purity,
                    g.Sum(x => x.Weighed),
                    g.Sum(x => x.NetWeightGrams),
                    g.Key.Metal == MetalType.Gold ? g.Sum(x => x.FineGold) : g.Sum(x => x.FineSilver)
                ))
                .ToList();

            fixedStock =
            [
                .. groups
                    .Where(g => g.FixedCostCurrency is not null && g.FixedCount > 0)
                    .GroupBy(g => g.FixedCostCurrency!.Value)
                    .Select(g => new FixedCostGroup(g.Key, g.Sum(x => x.FixedCount), g.Sum(x => x.FixedCost))),
            ];

            incomplete = groups.Sum(g => g.Incomplete);
        }

        return Result.Success(
            // Redacted last, over a fully folded answer — the figures are wanted by whoever may read them
            // and are folded either way, which is also what keeps the gate a pure function over a DTO.
            ProductConfidentiality.Redact(
                AssetFold.Of(
                    // The scope actually applied, not the one asked for: a seller's screen has to say
                    // which branch it is showing, and it is theirs whatever the request said.
                    scope,
                    balances,
                    bankAccounts,
                    bankBalances,
                    [.. carried.Select(c => (c.Asset, c.Quantity))],
                    board,
                    shelf,
                    fixedStock,
                    incomplete
                ),
                currentUser.CanSeeProductCost
            )
        );
    }
}
