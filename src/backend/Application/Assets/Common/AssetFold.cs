using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Assets.Common;

/// <summary>One hallmark's group of shelf stock, as SQL hands it over.</summary>
/// <remarks>
/// The fineness table is a dictionary EF cannot translate, so SQL groups and counts and the
/// multiplication happens here — the same split <c>GetTenantReportQuery</c> makes for the same reason.
/// </remarks>
internal sealed record ShelfGroup(MetalType Metal, Karat Purity, int ProductCount, decimal NetWeightGrams);

/// <summary>Fixed-cost shelf stock in one currency, as SQL hands it over.</summary>
/// <remarks>
/// Grouped by currency because the costs of two currencies do not add. A shop that has only ever
/// bought in lira yields exactly one of these.
/// </remarks>
internal sealed record FixedCostGroup(DisplayCurrency Currency, int ProductCount, decimal Cost);

/// <summary>One of the shop's bank accounts, as SQL hands it over.</summary>
/// <remarks>
/// Read apart from its balances rather than joined in the query: an account with no balance row still
/// has a line to print, and that line's currency can only come from here.
/// </remarks>
/// <param name="Currency">
/// The one money this account holds — <c>Vault.Holds</c> refuses any other. Nullable only because the
/// column is: a drawer has none, and the type is shared.
/// </param>
internal sealed record BankAccountRow(int VaultId, string Name, SettlementUnit? Currency);

/// <summary>
/// Adding up what the shop physically holds — the drawers, the envelope between them, and the shelves.
/// </summary>
/// <remarks>
/// <para>Pure and tested without a database, for the same reason <c>SaleFlow</c> and
/// <c>TenderBreakdown</c> are: this is the arithmetic behind the one figure a jeweler opens the screen
/// to read, and it should be provable in milliseconds.</para>
///
/// <para><b>No cost is ever folded into a metal figure here.</b> Fixed-cost stock carries its own
/// money through untouched — it holds no metal to be confused with, which is exactly why it may. See
/// <see cref="AssetsDto"/> for the list of sums this refuses to make and why each one would be
/// wrong.</para>
///
/// <para><b>Every total rounds once, from unrounded parts.</b> Rounding each hallmark and adding the
/// results drifts by up to half a milligram a row, so a shop with nine hallmarks would find its
/// headline disagreeing with the rows printed under it. The rows carry the rounded figure because that
/// is what is read; the totals are folded from the raw one. <c>GetTenantReportQuery</c> rounds the same
/// sum in the same place.</para>
/// </remarks>
internal static class AssetFold
{
    /// <summary>Three decimals, matching every other fine-gram figure in the app.</summary>
    private static decimal Round(decimal grams) => Math.Round(grams, 3, MidpointRounding.AwayFromZero);

    /// <param name="inTransit">
    /// Pending transfer items — metal that left a drawer and has not been accepted into the next. In
    /// the totals because the shop owns it, on rows of its own because it is in no drawer.
    /// </param>
    /// <param name="bankAccounts">
    /// The shop's bank accounts. Every one of them gets a line, whether anything has reached it or not
    /// — see <see cref="BankBalanceDto.Amount"/>.
    /// </param>
    /// <param name="bankBalances">
    /// What those accounts hold. Money only, by the accounts' own rule, so it contributes nothing to
    /// either metal figure — and it is never folded into <paramref name="balances"/>, which is what a
    /// person can open and count.
    /// </param>
    public static AssetsDto Of(
        int? storeId,
        IReadOnlyCollection<VaultBalance> balances,
        IReadOnlyCollection<BankAccountRow> bankAccounts,
        IReadOnlyCollection<VaultBalance> bankBalances,
        IReadOnlyCollection<(ValuableRef Asset, decimal Quantity)> inTransit,
        IReadOnlyDictionary<int, GoldCoin> coins,
        IReadOnlyCollection<ShelfGroup> shelf,
        IReadOnlyCollection<FixedCostGroup> fixedStock,
        int incompleteProducts
    )
    {
        // Cash contributes exactly nothing to either metal figure here, which is what makes the drawer
        // half the only one the shelf may be added to. The position screen's market total converts cash
        // at today's gold price and must never reach this addition.
        var drawers = VaultHoldings.Of(balances, coins);
        var carried = VaultHoldings.OfAssets(inTransit, coins);

        var shelved = shelf.Select(g => (Group: g, Fine: g.NetWeightGrams * g.Purity.GetFineness())).ToList();

        var shelfGold = shelved.Where(x => x.Group.Metal == MetalType.Gold).Sum(x => x.Fine);
        var shelfSilver = shelved.Where(x => x.Group.Metal == MetalType.Silver).Sum(x => x.Fine);

        return new AssetsDto(
            storeId,
            Round(drawers.PureGoldGrams + carried.PureGoldGrams + shelfGold),
            Round(drawers.PureSilverGrams + carried.PureSilverGrams + shelfSilver),
            Vault(drawers, carried, balances, inTransit, coins),
            Bank(bankAccounts, bankBalances),
            new ShelfAssetsDto(
                Round(shelfGold),
                Round(shelfSilver),
                ShelfRows(shelved),
                Fixed(fixedStock),
                incompleteProducts
            )
        );
    }

    /// <summary>Stock priced by the piece: how many, and what it cost in each currency.</summary>
    /// <remarks>
    /// Money is carried at the precision it was typed at — no rounding, because these are lira and
    /// kuruş rather than folded grams, and a jeweler checking the figure against their own book wants
    /// the number they entered.
    /// </remarks>
    private static FixedCostStockDto Fixed(IReadOnlyCollection<FixedCostGroup> stock) =>
        new(
            stock.Sum(g => g.ProductCount),
            [.. stock.Select(g => new StockCostDto(g.Currency, g.Cost)).OrderBy(c => c.Currency)]
        );

    /// <summary>The drawers and the envelope, as metal and money kept apart.</summary>
    /// <remarks>
    /// Folded through <see cref="VaultHoldings"/> — the one body a drawer card also reads, so a shop's
    /// own total and one çekmece's card cannot answer differently.
    /// </remarks>
    private static VaultAssetsDto Vault(
        VaultHoldings drawers,
        VaultHoldings carried,
        IReadOnlyCollection<VaultBalance> balances,
        IReadOnlyCollection<(ValuableRef Asset, decimal Quantity)> inTransit,
        IReadOnlyDictionary<int, GoldCoin> coins
    )
    {
        // A row that reached zero is kept in the table so the history stays addressable; it is not
        // worth a line on a screen listing what the shop holds.
        var held = balances.Where(b => b.Quantity != 0m).Select(b => (b.Asset, b.Quantity));

        var cash = Cash(drawers);

        return new VaultAssetsDto(
            // The drawers and the envelope together: both are the shop's, and the headline above adds
            // the shelf to exactly this figure.
            Round(drawers.PureGoldGrams + carried.PureGoldGrams),
            Round(drawers.PureSilverGrams + carried.PureSilverGrams),
            cash,
            MetalRows(held, coins),
            MetalRows(inTransit, coins)
        );
    }

    /// <summary>Money, one line per currency and never summed across them.</summary>
    /// <remarks>
    /// Lira and dollars share no scale, so a total over both is a number in no unit at all — and it
    /// would look entirely plausible on a phone. Zero rows are dropped: a balance keeps its row in the
    /// table so the history stays addressable, and that is not a line worth spending on a screen.
    /// </remarks>
    private static List<CashBalanceDto> Cash(VaultHoldings holdings) =>
        [
            .. holdings
                .Cash.Where(c => c.Value != 0m)
                .Select(c => new CashBalanceDto(c.Key, c.Value))
                .OrderBy(c => c.Currency),
        ];

    /// <summary>Money at the bank, one line per account.</summary>
    /// <remarks>
    /// <para><b>Every account, balance or none.</b> A row missing from a list of the shop's accounts
    /// reads as an account the shop does not have, and "nothing landed here" is exactly what somebody
    /// holding a statement came to check. That is the one rule this does not share with
    /// <see cref="Cash"/>, which drops its zeroes — a çekmece with no lira in it is not a line worth
    /// spending, because the drawer itself is on screen either way.</para>
    ///
    /// <para><b>The currency comes from the account, not from its rows.</b> An account with no rows has
    /// no other source for one, and it is the account's own money by <c>Vault.Holds</c> anyway. The
    /// fall-through to a row's currency covers only an account whose column was never filled: it keeps
    /// real money on screen rather than dropping the line, and an account with neither has nothing to
    /// print because it has nothing at all.</para>
    ///
    /// <para>Currency first in the order, so a shop with lira and dollar accounts reads them in blocks
    /// rather than interleaved by name.</para>
    /// </remarks>
    private static List<BankBalanceDto> Bank(
        IReadOnlyCollection<BankAccountRow> accounts,
        IReadOnlyCollection<VaultBalance> balances
    )
    {
        List<BankBalanceDto> rows = [];

        foreach (var account in accounts)
        {
            var held = balances.Where(b => b.VaultId == account.VaultId && b.Asset.Kind == ValuableKind.Cash);
            var currency = account.Currency ?? held.FirstOrDefault()?.Asset.Currency;

            if (currency is null)
            {
                continue;
            }

            rows.Add(
                new BankBalanceDto(
                    account.VaultId,
                    account.Name,
                    currency.Value,
                    held.Where(b => b.Asset.Currency == currency).Sum(b => b.Quantity)
                )
            );
        }

        return [.. rows.OrderBy(r => r.Currency).ThenBy(r => r.Name, StringComparer.CurrentCulture)];
    }

    /// <summary>Metal rows, in the order a drawer card lists them.</summary>
    /// <remarks>
    /// Cash never becomes a row: it is money, and a screen that printed it in a list beside gram
    /// figures would be inviting the one addition this whole contract refuses.
    /// </remarks>
    private static List<VaultAssetRowDto> MetalRows(
        IEnumerable<(ValuableRef Asset, decimal Quantity)> holdings,
        IReadOnlyDictionary<int, GoldCoin> coins
    ) =>
        [
            .. holdings
                .Where(h => h.Asset.Kind != ValuableKind.Cash)
                .Select(h => new VaultAssetRowDto(
                    ValuableRefDto.From(h.Asset),
                    h.Quantity,
                    Round(PureMetal.GoldOf(h.Asset, h.Quantity, coins)),
                    Round(PureMetal.SilverOf(h.Asset, h.Quantity))
                ))
                .OrderBy(r => r.Asset.Kind)
                .ThenBy(r => r.Asset.AssetKey, StringComparer.Ordinal),
        ];

    /// <summary>The shelf rows, at the precision they are read.</summary>
    /// <remarks>
    /// A hallmark is gold or silver, never both, so the other metal is zero rather than null: the
    /// screen prints one figure per row and a 925 row moves the silver total alone.
    /// </remarks>
    private static List<ShelfAssetRowDto> ShelfRows(IEnumerable<(ShelfGroup Group, decimal Fine)> shelved) =>
        [
            .. shelved
                .Select(x => new ShelfAssetRowDto(
                    x.Group.Metal,
                    x.Group.Purity,
                    x.Group.ProductCount,
                    x.Group.NetWeightGrams,
                    Round(x.Group.Metal == MetalType.Gold ? x.Fine : 0m),
                    Round(x.Group.Metal == MetalType.Silver ? x.Fine : 0m)
                ))
                .OrderBy(r => r.Metal)
                .ThenBy(r => r.Purity),
        ];
}
