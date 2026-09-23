using KuyumSmart.Application.BankAccounts.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Assets.Common;

/// <summary>One hallmark's group of shelf stock, as SQL hands it over.</summary>
/// <remarks>
/// <b>Already valued.</b> The has is summed in SQL by <c>StockValuation</c>, because it spends each
/// piece's own işçilik and so cannot be recovered from a group's total weight the way physical metal
/// could. <c>Fine</c> is <c>null</c> when no piece in the group could be valued at all — a <c>SUM</c>
/// over nothing — which is nought grams valued, not an absent figure.
/// </remarks>
internal sealed record ShelfGroup(
    MetalType Metal,
    Karat Purity,
    int ProductCount,
    decimal NetWeightGrams,
    decimal? Fine
);

/// <summary>Fixed-cost shelf stock in one currency, as SQL hands it over.</summary>
/// <remarks>
/// Grouped by currency because the costs of two currencies do not add. A shop that has only ever
/// bought in lira yields exactly one of these.
/// </remarks>
internal sealed record FixedCostGroup(DisplayCurrency Currency, int ProductCount, decimal Cost);

/// <summary>
/// Adding up what the shop physically holds — the drawers, the envelope between them, and the shelves.
/// </summary>
/// <remarks>
/// <para>Pure and tested without a database, for the same reason <c>SaleFlow</c> and
/// <c>TenderBreakdown</c> are: this is the arithmetic behind the one figure a jeweler opens the screen
/// to read, and it should be provable in milliseconds.</para>
///
/// <para><b>Two substances, added once and only where the shop adds them.</b> A drawer's valuables are
/// physical metal and a shelf piece's has spends its işçilik, and they may be summed because both answer
/// "what would a fiş count this at" — a coin's or a hurda's labour is nought. What may not be summed, and
/// what this refuses to, is listed on <see cref="AssetsDto"/>. Fixed-cost stock carries its own money
/// through untouched: it holds no metal to be confused with, which is exactly why it may.</para>
///
/// <para><b>Every total rounds once, from unrounded parts.</b> Rounding each hallmark and adding the
/// results drifts by up to half a milligram a row, so a shop with nine hallmarks would find its
/// headline disagreeing with the rows printed under it. The rows carry the rounded figure because that
/// is what is read; the totals are folded from the raw one. <c>GetTenantReportQuery</c> rounds the same
/// sum in the same place.</para>
/// </remarks>
internal static class AssetFold
{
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
    /// <param name="board">
    /// The request's valuation board — this shop's has çarpanı per coin and has milyemi per hallmark. Every
    /// drawer figure below is measured against it, so a çeyrek counts here at exactly what a fiş counts it
    /// at. See <see cref="VaultHoldings.Of"/>.
    /// </param>
    public static AssetsDto Of(
        int? storeId,
        IReadOnlyCollection<VaultBalanceRow> balances,
        IReadOnlyCollection<BankAccountRow> bankAccounts,
        IReadOnlyCollection<VaultBalanceRow> bankBalances,
        IReadOnlyCollection<(ValuableRef Asset, decimal Quantity)> inTransit,
        ValuationBoard board,
        IReadOnlyCollection<ShelfGroup> shelf,
        IReadOnlyCollection<FixedCostGroup> fixedStock,
        int incompleteProducts
    )
    {
        // Cash contributes exactly nothing to either metal figure here, which is what makes the drawer
        // half the only one the shelf may be added to. A has total that converts cash at today's gold
        // rate must never reach this addition.
        var drawers = VaultHoldings.Of([.. balances.Select(b => (b.Asset, b.Quantity))], board);
        var carried = VaultHoldings.Of(inTransit, board);

        var shelfGold = shelf.Where(g => g.Metal == MetalType.Gold).Sum(g => g.Fine ?? 0m);
        var shelfSilver = shelf.Where(g => g.Metal == MetalType.Silver).Sum(g => g.Fine ?? 0m);

        return new AssetsDto(
            storeId,
            ValuationMath.RoundFineGrams(drawers.FineGoldGrams + carried.FineGoldGrams + shelfGold),
            ValuationMath.RoundFineGrams(drawers.FineSilverGrams + carried.FineSilverGrams + shelfSilver),
            Vault(drawers, carried, balances, inTransit, board),
            Bank(bankAccounts, bankBalances),
            new ShelfAssetsDto(
                ValuationMath.RoundFineGrams(shelfGold),
                ValuationMath.RoundFineGrams(shelfSilver),
                ShelfRows(shelf),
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
    /// Folded through <see cref="VaultHoldings"/>, so the drawers and the envelope are measured by one rule
    /// and by the same board a fiş uses. Not the Kasa card's has figure, which additionally values cash at
    /// today's rate — see <see cref="VaultHoldings.Of"/>.
    /// </remarks>
    private static VaultAssetsDto Vault(
        VaultHoldings drawers,
        VaultHoldings carried,
        IReadOnlyCollection<VaultBalanceRow> balances,
        IReadOnlyCollection<(ValuableRef Asset, decimal Quantity)> inTransit,
        ValuationBoard board
    )
    {
        var held = balances.Select(b => (b.Asset, b.Quantity));

        var cash = Cash(drawers);

        return new VaultAssetsDto(
            // The drawers and the envelope together: both are the shop's, and the headline above adds
            // the shelf to exactly this figure.
            ValuationMath.RoundFineGrams(drawers.FineGoldGrams + carried.FineGoldGrams),
            ValuationMath.RoundFineGrams(drawers.FineSilverGrams + carried.FineSilverGrams),
            cash,
            MetalRows(held, board),
            MetalRows(inTransit, board)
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
    /// The rule — every account, nought included, priced in its own money — is
    /// <see cref="BankAccountHoldings.Of"/>, because Banka Hesapları prints the same figures beside the
    /// IBAN and the two screens must not answer differently. What is left here is the shape this one
    /// prints them in.
    /// </remarks>
    private static List<BankBalanceDto> Bank(
        IReadOnlyCollection<BankAccountRow> accounts,
        IReadOnlyCollection<VaultBalanceRow> balances
    ) =>
        [
            .. BankAccountHoldings
                .Of(accounts, balances)
                .Select(held => new BankBalanceDto(
                    held.Account.VaultId,
                    held.Account.Name,
                    held.Currency,
                    held.Amount
                )),
        ];

    /// <summary>Metal rows, one per valuable, in the order a drawer card lists them.</summary>
    /// <remarks>
    /// <para>Cash never becomes a row: it is money, and a screen that printed it in a list beside gram
    /// figures would be inviting the one addition this whole contract refuses.</para>
    ///
    /// <para><b>One row per valuable, not per drawer.</b> A balance is a drawer's row, and the same çeyrek
    /// in two drawers printed as "Çeyrek · 14 adet" over "Çeyrek · 5 adet" — two coins, as far as anyone
    /// reading it could tell. Which drawer holds what is the Kasa screen's question; this one asks what
    /// the shop holds. Folded before the nought filter, so a valuable is listed by what it adds up to.
    /// A balance that reached nought is kept in the table so the history stays addressable; it is not
    /// worth a line on a screen listing what the shop holds.</para>
    /// </remarks>
    private static List<VaultAssetRowDto> MetalRows(
        IEnumerable<(ValuableRef Asset, decimal Quantity)> holdings,
        ValuationBoard board
    ) =>
        [
            .. holdings
                .Where(h => h.Asset.Kind != ValuableKind.Cash)
                .GroupBy(h => h.Asset)
                .Select(g => (Asset: g.Key, Quantity: g.Sum(h => h.Quantity)))
                .Where(h => h.Quantity != 0m)
                .Select(h => new VaultAssetRowDto(
                    ValuableRefDto.From(h.Asset),
                    h.Quantity,
                    Fine(h, FineMetal.Gold, board),
                    Fine(h, FineMetal.Silver, board)
                ))
                .OrderBy(r => r.Asset.Kind)
                .ThenBy(r => r.Asset.AssetKey, StringComparer.Ordinal),
        ];

    /// <summary>One row's has in <paramref name="metal"/>, or nought when it is made of the other one.</summary>
    /// <remarks>
    /// Asked per register rather than per row so the row and the total cannot disagree: both go through
    /// <see cref="FineValuation.Of"/> on the same board. Nought rather than null for the other metal, as the
    /// rows have always carried — a 925 bar moves the silver total alone, and <c>null</c> on these two
    /// members would be indistinguishable from a coin the catalog dropped.
    /// </remarks>
    private static decimal Fine((ValuableRef Asset, decimal Quantity) held, FineMetal metal, ValuationBoard board) =>
        FineValuation.MetalOf(held.Asset.Kind) == metal
            ? ValuationMath.RoundFineGrams(FineValuation.Of(held.Asset, held.Quantity, metal, board).Fine ?? 0m)
            : 0m;

    /// <summary>The shelf rows, at the precision they are read.</summary>
    /// <remarks>
    /// A hallmark is gold or silver, never both, so the other metal is zero rather than null: the
    /// screen prints one figure per row and a 925 row moves the silver total alone. <c>null</c> on these
    /// two members is reserved for one thing — withheld — which is why an unvalued group reads nought
    /// here and is reported through <c>ShelfAssetsDto.IncompleteProductCount</c> instead.
    /// </remarks>
    private static List<ShelfAssetRowDto> ShelfRows(IEnumerable<ShelfGroup> shelf) =>
        [
            .. shelf
                .Select(g => new ShelfAssetRowDto(
                    g.Metal,
                    g.Purity,
                    g.ProductCount,
                    g.NetWeightGrams,
                    ValuationMath.RoundFineGrams(g.Metal == MetalType.Gold ? g.Fine ?? 0m : 0m),
                    ValuationMath.RoundFineGrams(g.Metal == MetalType.Silver ? g.Fine ?? 0m : 0m)
                ))
                .OrderBy(r => r.Metal)
                .ThenBy(r => r.Purity),
        ];
}
