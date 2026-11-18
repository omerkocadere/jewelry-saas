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
/// Grouped by currency because the costs of two currencies do not add. A tenant that has only ever
/// bought in lira yields exactly one of these.
/// </remarks>
internal sealed record FixedCostGroup(DisplayCurrency Currency, int ProductCount, decimal Cost);

/// <summary>
/// Adding up what the tenant physically holds — the drawers, the envelope between them, and the shelves.
/// </summary>
/// <remarks>
/// <para>Pure and tested without a database, for the same reason <c>SaleFlow</c> and
/// <c>TenderBreakdown</c> are: this is the arithmetic behind the one figure a jeweler opens the screen
/// to read, and it should be provable in milliseconds.</para>
///
/// <para><b>Two substances, added once and only where the tenant adds them.</b> A drawer's valuables are
/// physical metal and a shelf piece's has spends its işçilik, and they may be summed because both answer
/// "what would a fiş count this at" — a coin's or a hurda's labour is nought. What may not be summed, and
/// what this refuses to, is listed on <see cref="AssetsDto"/>. Fixed-cost stock carries its own money
/// through untouched: it holds no metal to be confused with, which is exactly why it may.</para>
///
/// <para><b>Every total rounds once, from unrounded parts.</b> Rounding each hallmark and adding the
/// results drifts by up to half a milligram a row, so a tenant with nine hallmarks would find its
/// headline disagreeing with the rows printed under it. The rows carry the rounded figure because that
/// is what is read; the totals are folded from the raw one. <c>GetTenantReportQuery</c> rounds the same
/// sum in the same place.</para>
/// </remarks>
internal static class AssetFold
{
    /// <param name="inTransit">
    /// Pending transfer items — metal that left a drawer and has not been accepted into the next. In
    /// the totals because the tenant owns it, on rows of its own because it is in no drawer.
    /// </param>
    /// <param name="bankAccounts">
    /// The tenant's bank accounts. Every one of them gets a line, whether anything has reached it or not
    /// — see <see cref="BankBalanceDto.Amount"/>.
    /// </param>
    /// <param name="bankBalances">
    /// What those accounts hold. Money only, by the accounts' own rule, so it contributes nothing to
    /// either metal figure — and it is never folded into <paramref name="balances"/>, which is what a
    /// person can open and count.
    /// </param>
    /// <param name="board">
    /// The request's valuation board — this tenant's has çarpanı per coin and has milyemi per hallmark. Every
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

        var vault = Vault(drawers, carried, balances, inTransit, board);
        var bank = Bank(bankAccounts, bankBalances, board);

        return new AssetsDto(
            storeId,
            ValuationMath.RoundFineGrams(drawers.FineGoldGrams + carried.FineGoldGrams + shelfGold),
            ValuationMath.RoundFineGrams(drawers.FineSilverGrams + carried.FineSilverGrams + shelfSilver),
            vault,
            bank,
            MoneyInGold([.. vault.Cash, .. vault.InTransitCash], bank, board),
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

        return new VaultAssetsDto(
            // The drawers and the envelope together: both are the tenant's, and the headline above adds
            // the shelf to exactly this figure.
            ValuationMath.RoundFineGrams(drawers.FineGoldGrams + carried.FineGoldGrams),
            ValuationMath.RoundFineGrams(drawers.FineSilverGrams + carried.FineSilverGrams),
            drawers.IsFineGoldComplete && carried.IsFineGoldComplete,
            drawers.IsFineSilverComplete && carried.IsFineSilverComplete,
            Cash(drawers, board),
            MetalRows(held, board),
            MetalRows(inTransit, board),
            // Money in the envelope too — on lines of its own for the reason the metal is.
            Cash(carried, board)
        );
    }

    /// <summary>Money, one line per currency and never summed across them.</summary>
    /// <remarks>
    /// Lira and dollars share no scale, so a total over both is a number in no unit at all — and it
    /// would look entirely plausible on a phone. Zero rows are dropped: a balance keeps its row in the
    /// table so the history stays addressable, and that is not a line worth spending on a screen. Each
    /// line carries its has at today's rate, which is a unit the two do share — see
    /// <see cref="MoneyInGold"/>.
    /// </remarks>
    private static List<CashBalanceDto> Cash(VaultHoldings holdings, ValuationBoard board) =>
        [
            .. holdings
                .Cash.Where(c => c.Value != 0m)
                .Select(c => new CashBalanceDto(c.Key, c.Value, InGold(c.Key, c.Value, board)))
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
        IReadOnlyCollection<VaultBalanceRow> balances,
        ValuationBoard board
    ) =>
        [
            .. BankAccountHoldings
                .Of(accounts, balances)
                .Select(held => new BankBalanceDto(
                    held.Account.VaultId,
                    held.Account.Name,
                    held.Currency,
                    held.Amount,
                    InGold(held.Currency, held.Amount, board)
                )),
        ];

    /// <summary>
    /// The money on the card in has altın at today's rate — drawers, the envelope between them, and bank
    /// together, and never added to either metal figure.
    /// </summary>
    /// <remarks>
    /// The sum of the lines as printed, so the figure over the card is what adding its lines by hand
    /// gives. The rates are the ones the lines holding money were divided by — an account at nought
    /// explains nothing with its currency's rate.
    /// </remarks>
    private static MoneyInGoldDto MoneyInGold(
        IReadOnlyList<CashBalanceDto> cash,
        IReadOnlyList<BankBalanceDto> bank,
        ValuationBoard board
    )
    {
        var lines = cash.Select(c => (c.Currency, c.Amount, c.FineGoldGrams))
            .Concat(bank.Select(b => (b.Currency, b.Amount, b.FineGoldGrams)))
            .ToList();

        var inVault = cash.Sum(c => c.FineGoldGrams ?? 0m);
        var atBank = bank.Sum(b => b.FineGoldGrams ?? 0m);

        return new MoneyInGoldDto(
            inVault + atBank,
            inVault,
            atBank,
            lines.TrueForAll(line => line.FineGoldGrams is not null),
            PureGoldRateQuoteDto.ListOf(
                board,
                lines
                    .Where(line => line is { FineGoldGrams: not null, Amount: not 0m })
                    .Select(line => line.Currency.ToDisplayCurrency())
                    .OfType<DisplayCurrency>()
            )
        );
    }

    /// <summary>One line of money in has altın, or <c>null</c> when no rate can say.</summary>
    /// <remarks>
    /// Nought is nought at any rate, and checked first: an account nothing has reached would otherwise
    /// read "kur yok" on a quiet feed and mark the whole card short over money that is not there.
    /// </remarks>
    private static decimal? InGold(SettlementUnit currency, decimal amount, ValuationBoard board) =>
        amount == 0m ? 0m : FineValuation.Of(ValuableRef.Cash(currency), amount, FineMetal.Gold, board);

    /// <summary>Metal rows, one per valuable, in the order a drawer card lists them.</summary>
    /// <remarks>
    /// <para>Cash never becomes a row: it is money, and a screen that printed it in a list beside gram
    /// figures would be inviting the one addition this whole contract refuses.</para>
    ///
    /// <para><b>One row per valuable, not per drawer.</b> A balance is a drawer's row, and the same çeyrek
    /// in two drawers printed as "Çeyrek · 14 adet" over "Çeyrek · 5 adet" — two coins, as far as anyone
    /// reading it could tell. Which drawer holds what is the Kasa screen's question; this one asks what
    /// the tenant holds. Folded before the nought filter, so a valuable is listed by what it adds up to.
    /// A balance that reached nought is kept in the table so the history stays addressable; it is not
    /// worth a line on a screen listing what the tenant holds.</para>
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
                .Select(h => (h.Asset, h.Quantity, Metal: h.Asset.Kind.ToFineMetal()!.Value))
                .Select(h => new VaultAssetRowDto(
                    ValuableRefDto.From(h.Asset),
                    h.Quantity,
                    h.Metal,
                    // Nought for a coin the catalog dropped, as the drawer total above counts it.
                    FineValuation.Of(h.Asset, h.Quantity, h.Metal, board) ?? 0m
                ))
                .OrderBy(r => r.Asset.Kind)
                .ThenBy(r => r.Asset.AssetKey, StringComparer.Ordinal),
        ];

    /// <summary>The shelf rows, at the precision they are read.</summary>
    /// <remarks>
    /// <c>null</c> on a row's has is reserved for one thing — withheld — which is why an unvalued group
    /// reads nought here and is reported through <c>ShelfAssetsDto.IncompleteProductCount</c> instead.
    /// </remarks>
    private static List<ShelfAssetRowDto> ShelfRows(IEnumerable<ShelfGroup> shelf) =>
        [
            .. shelf
                .Select(g => new ShelfAssetRowDto(
                    g.Metal,
                    g.Purity,
                    g.ProductCount,
                    g.NetWeightGrams,
                    ValuationMath.RoundFineGrams(g.Fine ?? 0m)
                ))
                .OrderBy(r => r.Metal)
                .ThenBy(r => r.Purity),
        ];
}
