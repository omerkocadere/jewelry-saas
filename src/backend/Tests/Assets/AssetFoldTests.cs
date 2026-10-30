using KuyumSmart.Application.Assets.Common;
using KuyumSmart.Application.BankAccounts.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Assets;

/// <summary>
/// "Mağazada toplam kaç gram altınım var" — the question no screen in the app could answer.
/// </summary>
/// <remarks>
/// <para>The position screen counted only the drawers; the dashboard counted only the shelves; nothing
/// added them. The tenant in the fixture holds about thirty grams in its çekmece and two kilos on its
/// shelves, so the missing half was not a rounding difference — it was almost all of it.</para>
///
/// <para>The tests that matter most here are the ones asserting what this fold <b>refuses</b> to add.
/// Every one of them is a plausible sum somebody will eventually reach for.</para>
/// </remarks>
public class AssetFoldTests
{
    /// <summary>
    /// The tenant's own figures: a 22 ayar has milyemi of 900 and a çeyrek at 1,610 has.
    /// </summary>
    /// <remarks>
    /// <b>Deliberately not the catalog's defaults.</b> 22 ayar assays at 916 and the market settles a
    /// çeyrek at 1,605, so a fold that reached past the board to either would come back with a different
    /// number and this fixture would say so. Rates are empty: nothing here values cash, by construction.
    /// </remarks>
    private static readonly ValuationBoard Board = new()
    {
        GoldRates = new Dictionary<DisplayCurrency, FineRate>(),
        SilverRates = new Dictionary<DisplayCurrency, FineRate>(),
        FineConversions = Boards.Conversions(
            scrap: new Dictionary<Karat, decimal> { [Karat.Karat22] = 0.900m },
            coins: new Dictionary<int, decimal> { [CeyrekId] = 1.610m }
        ),
    };

    /// <summary>A sarrafiye id the board carries a çarpan for.</summary>
    private const int CeyrekId = 7;

    private static VaultBalanceRow Scrap(Karat purity, decimal grams) => Balance(ValuableRef.Gold(purity), grams);

    private static VaultBalanceRow Cash(SettlementUnit currency, decimal amount) =>
        Balance(ValuableRef.Cash(currency), amount);

    private static readonly VaultMovementContext Context = new(
        DateTimeOffset.UnixEpoch,
        ActorId: null,
        ActorFullName: "seed"
    );

    private static VaultTransaction HandTyped(int vaultId) =>
        VaultTransaction.Open(vaultId, VaultSourceKind.Manual, sourceId: null, DateTimeOffset.UnixEpoch);

    /// <summary>A drawer row as the fold reads it — built through the domain's own opener.</summary>
    private static VaultBalanceRow Balance(ValuableRef asset, decimal quantity, int vaultId = 1)
    {
        var balance = VaultBalance.Open(vaultId, asset);
        balance.TryApply(
            VaultMovement.Create(HandTyped(vaultId), asset, quantity, VaultMovementType.OpeningBalance, Context)
        );

        return new VaultBalanceRow(vaultId, balance.Asset, balance.Quantity);
    }

    /// <summary>A bank account, and the money standing in it — the pair the fold is handed.</summary>
    /// <remarks>
    /// Returned together because they are read apart and only make sense joined: an account with no
    /// row still has a line to print, and a row with no account has nowhere to print it.
    /// </remarks>
    private static (BankAccountRow Account, VaultBalanceRow[] Balances) Account(
        int vaultId,
        string name,
        SettlementUnit currency,
        decimal? amount = null
    )
    {
        var account = new BankAccountRow(vaultId, name, currency);

        if (amount is null)
        {
            return (account, []);
        }

        return (account, [Balance(ValuableRef.Cash(currency), amount.Value, vaultId)]);
    }

    /// <summary>One hallmark's shelf group, as <c>StockValuation</c> hands it over.</summary>
    /// <param name="fine">
    /// The has the group counts for, summed in SQL and left unrounded — <c>net gram x (milyem +
    /// iscilik)</c> per piece. Stated rather than derived here: this fold no longer multiplies anything,
    /// precisely because iscilik varies piece by piece and a group's total weight cannot recover it.
    /// </param>
    private static ShelfGroup Shelf(Karat purity, int pieces, decimal grams, decimal? fine) =>
        new(purity >= Karat.Silver800 ? MetalType.Silver : MetalType.Gold, purity, pieces, grams, fine);

    /// <summary>Stock priced by the piece — watches, straps, gift items.</summary>
    private static FixedCostGroup Watches(int pieces, decimal cost, DisplayCurrency currency = DisplayCurrency.TRY) =>
        new(currency, pieces, cost);

    // ── The question ──────────────────────────────────────────────────────────

    [Fact]
    public void TheGoldTotal_IsTheDrawersPlusTheShelves()
    {
        // 20 gr of 22 ayar hurda in the çekmece at the tenant's own 900 milyem, 100 gr of 14 ayar on the
        // shelf. Neither screen that existed before this one could state the pair, and the shelf is the
        // larger half in every real tenant — the fixture the design was checked against runs 30 grams
        // against two kilos.
        var assets = AssetFold.Of(
            null,
            [Scrap(Karat.Karat22, 20m)],
            [],
            [],
            [],
            Board,
            [Shelf(Karat.Karat14, 40, 100m, fine: 68.500m)],
            [],
            0
        );

        Assert.Equal(18.000m, assets.Vault.FineGoldGrams);
        Assert.Equal(68.500m, assets.Shelf.FineCostGoldGrams);
        Assert.Equal(86.500m, assets.FineGoldGrams);
    }

    [Fact]
    public void MetalWalkingBetweenTwoCounters_IsCountedButNotPutInADrawer()
    {
        // A pending transfer left the source the moment it was created and reaches the target only on
        // acceptance, so it sits in neither drawer's balances. The tenant still owns it — leaving it out
        // would make a screen answering "kaç gram altınım var" short by the whole envelope.
        var carried = new[] { (ValuableRef.Gold(Karat.Karat22), 5m) };

        var assets = AssetFold.Of(null, [Scrap(Karat.Karat22, 20m)], [], [], carried, Board, [], [], 0);

        // 20 gr in the çekmece and 5 gr in the envelope, both at the tenant's own 900 milyem.
        Assert.Equal(22.500m, assets.FineGoldGrams);
        Assert.Equal(22.500m, assets.Vault.FineGoldGrams);

        // On its own row, never folded into the drawer's. Added there the screen would print 25 gr
        // where the çekmece card prints 20, and neither figure would be wrong.
        Assert.Equal(20m, Assert.Single(assets.Vault.Rows).Quantity);
        Assert.Equal(5m, Assert.Single(assets.Vault.InTransit).Quantity);
    }

    [Fact]
    public void OneValuableInTwoDrawers_IsOneRow()
    {
        // The screen answers "what does the tenant hold", not "what does each drawer hold" — that is the
        // Kasa screen. A row per balance printed "Çeyrek · 14 adet" and "Çeyrek · 5 adet" one above the
        // other, which reads as two different coins and leaves the owner adding them in their head.
        var ceyrek = ValuableRef.Coin(CeyrekId);

        var assets = AssetFold.Of(
            null,
            [Balance(ceyrek, 14m, vaultId: 1), Balance(ceyrek, 5m, vaultId: 2)],
            [],
            [],
            [],
            Board,
            [],
            [],
            0
        );

        var row = Assert.Single(assets.Vault.Rows);

        Assert.Equal(19m, row.Quantity);
        Assert.Equal(FineMetal.Gold, row.Metal);
        Assert.Equal(30.590m, row.FineGrams);
        Assert.Equal(assets.Vault.FineGoldGrams, row.FineGrams);
    }

    // ── What it refuses to add ────────────────────────────────────────────────

    [Fact]
    public void CashContributesNothingToEitherMetalTotal()
    {
        // ⭐ The most dangerous sum available on this screen, denied at the fold. The position's own
        // "bugünkü değer" converts cash at today's gold price — ₺120.000 lands there as ~17 has — so
        // adding shelf metal to THAT total prints a figure that is part gold and part money under a
        // heading reading "elimdeki altın". This fold's drawer half cannot make that mistake: cash
        // moves no metal figure at all.
        var withCash = AssetFold.Of(
            null,
            [Scrap(Karat.Karat22, 20m), Cash(SettlementUnit.TRY, 120_000m)],
            [],
            [],
            [],
            Board,
            [],
            [],
            0
        );
        var without = AssetFold.Of(null, [Scrap(Karat.Karat22, 20m)], [], [], [], Board, [], [], 0);

        Assert.Equal(without.FineGoldGrams, withCash.FineGoldGrams);
        Assert.Equal(without.FineSilverGrams, withCash.FineSilverGrams);

        // And it is not lost either — it is reported as money, in its own currency.
        Assert.Equal(120_000m, Assert.Single(withCash.Vault.Cash).Amount);
    }

    /// <summary>
    /// Money at the bank is reported, and is never folded into the drawers' cash.
    /// </summary>
    /// <remarks>
    /// <para>Both are the tenant's money — that is the whole reason an account is a vault — but here the
    /// question is what is <i>where</i>: one of these a person opens and counts, the other they read off
    /// a statement. Added together under
    /// "kasadaki para" the figure is one no morning count can ever agree with, and the seller would be
    /// the one holding the difference.</para>
    ///
    /// <para>Stated as an equality against the same fold without the accounts, so it cannot be
    /// satisfied by a bank row that merely happens to sort last.</para>
    /// </remarks>
    [Fact]
    public void MoneyAtTheBank_IsReportedApartFromTheDrawers()
    {
        var garanti = Account(11, "Garanti TL", SettlementUnit.TRY, 1_000m);

        var drawerOnly = AssetFold.Of(null, [Cash(SettlementUnit.TRY, 3_904.60m)], [], [], [], Board, [], [], 0);
        var both = AssetFold.Of(
            null,
            [Cash(SettlementUnit.TRY, 3_904.60m)],
            [garanti.Account],
            [.. garanti.Balances],
            [],
            Board,
            [],
            [],
            0
        );

        Assert.Equal(3_904.60m, Assert.Single(both.Vault.Cash).Amount);
        Assert.Equal(drawerOnly.Vault.Cash, both.Vault.Cash);
        Assert.Equal(1_000m, Assert.Single(both.Bank).Amount);
        Assert.Empty(drawerOnly.Bank);
    }

    /// <summary>
    /// And it moves no metal figure, for the same reason the drawers' cash does not.
    /// </summary>
    /// <remarks>
    /// An account holds only its own money by its own rule, so nothing metal can reach this half at
    /// all — which makes the guard cheap and worth having: it is the headline total on the screen, and
    /// it would be a figure part gold and part money if this ever stopped being true.
    /// </remarks>
    [Fact]
    public void MoneyAtTheBank_ContributesNothingToEitherMetalTotal()
    {
        var garanti = Account(11, "Garanti TL", SettlementUnit.TRY, 500_000m);

        var withBank = AssetFold.Of(
            null,
            [Scrap(Karat.Karat22, 20m)],
            [garanti.Account],
            [.. garanti.Balances],
            [],
            Board,
            [],
            [],
            0
        );
        var without = AssetFold.Of(null, [Scrap(Karat.Karat22, 20m)], [], [], [], Board, [], [], 0);

        Assert.Equal(without.FineGoldGrams, withBank.FineGoldGrams);
        Assert.Equal(without.FineSilverGrams, withBank.FineSilverGrams);
        Assert.Equal(without.Vault.FineGoldGrams, withBank.Vault.FineGoldGrams);
    }

    // ── The money, in has ─────────────────────────────────────────────────────

    /// <summary><see cref="Board"/> with today's has altın rates: ₺3.500 and $100 a gram.</summary>
    private static readonly ValuationBoard Priced = Board with
    {
        GoldRates = new Dictionary<DisplayCurrency, FineRate>
        {
            [DisplayCurrency.TRY] = new(3_500m, PureGoldRateSource.Feed, DateTimeOffset.UnixEpoch),
            [DisplayCurrency.USD] = new(100m, PureGoldRateSource.Feed, DateTimeOffset.UnixEpoch),
        },
    };

    [Fact]
    public void EveryLineOfMoney_IsStatedInHas_AndTheCardAddsThemUp()
    {
        // "Nakitlerin has karşılığı" — the tenant's question, 2026-09-26. The Kasa card always answered it
        // per drawer; this screen stated money in lira only.
        var garanti = Account(11, "Garanti TL", SettlementUnit.TRY, 3_500m);

        var assets = AssetFold.Of(
            null,
            [Cash(SettlementUnit.TRY, 7_000m), Cash(SettlementUnit.USD, 200m)],
            [garanti.Account],
            [.. garanti.Balances],
            [],
            Priced,
            [],
            [],
            0
        );

        Assert.Equal([2.000m, 2.000m], assets.Vault.Cash.Select(c => c.FineGoldGrams));
        Assert.Equal(1.000m, Assert.Single(assets.Bank).FineGoldGrams);

        Assert.Equal(5.000m, assets.MoneyInGold.FineGoldGrams);
        Assert.Equal((4.000m, 1.000m), (assets.MoneyInGold.VaultFineGoldGrams, assets.MoneyInGold.BankFineGoldGrams));
        Assert.True(assets.MoneyInGold.IsComplete);
        Assert.Equal([DisplayCurrency.TRY, DisplayCurrency.USD], assets.MoneyInGold.Rates.Select(r => r.Currency));
        Assert.Equal(3_500m, assets.MoneyInGold.Rates[0].Price);
    }

    [Fact]
    public void MoneyWalkingBetweenTwoCounters_IsOnTheMoneyCard_OnLinesOfItsOwn()
    {
        // ₺7.000 sent from a çekmece to the store kasa and not yet accepted: it left one drawer's balance
        // and reached no other. The metal in an envelope was always counted; the money fell off the card.
        var carried = new[] { (ValuableRef.Cash(SettlementUnit.TRY), 7_000m) };

        var assets = AssetFold.Of(null, [Cash(SettlementUnit.TRY, 3_500m)], [], [], carried, Priced, [], [], 0);

        // Not folded into the drawer's line, for the reason in-transit metal is not.
        Assert.Equal(3_500m, Assert.Single(assets.Vault.Cash).Amount);
        var walking = Assert.Single(assets.Vault.InTransitCash);
        Assert.Equal((7_000m, 2.000m), (walking.Amount, walking.FineGoldGrams));
        Assert.Empty(assets.Vault.InTransit);

        // And in the card's has: one gram in the drawer, two in the envelope.
        Assert.Equal(3.000m, assets.MoneyInGold.VaultFineGoldGrams);
        Assert.Equal(3.000m, assets.MoneyInGold.FineGoldGrams);
    }

    [Fact]
    public void MoneyInHas_NeverReachesTheGoldTotal()
    {
        // ⭐ The ruling was the has beside the money and "elimdeki altın" left alone: five grams of
        // banknotes counted into the gold figure are five grams nobody will find in a drawer.
        var withMoney = AssetFold.Of(
            null,
            [Scrap(Karat.Karat22, 20m), Cash(SettlementUnit.TRY, 7_000m)],
            [],
            [],
            [],
            Priced,
            [],
            [],
            0
        );
        var without = AssetFold.Of(null, [Scrap(Karat.Karat22, 20m)], [], [], [], Priced, [], [], 0);

        Assert.Equal(2.000m, withMoney.MoneyInGold.FineGoldGrams);
        Assert.Equal(without.FineGoldGrams, withMoney.FineGoldGrams);
        Assert.Equal(without.Vault.FineGoldGrams, withMoney.Vault.FineGoldGrams);
    }

    [Fact]
    public void MoneyNoRateCanValue_ReadsUnvalued_AndMarksTheTotalShort()
    {
        // No euro rate today. The euro line has no has figure rather than a nought, the total is the
        // lira alone, and the card is told it is short — a figure missing a line must not read as whole.
        var assets = AssetFold.Of(
            null,
            [Cash(SettlementUnit.TRY, 7_000m), Cash(SettlementUnit.EUR, 50m)],
            [],
            [],
            [],
            Priced,
            [],
            [],
            0
        );

        Assert.Null(assets.Vault.Cash.Single(c => c.Currency == SettlementUnit.EUR).FineGoldGrams);
        Assert.Equal(2.000m, assets.MoneyInGold.FineGoldGrams);
        Assert.False(assets.MoneyInGold.IsComplete);
        Assert.Equal(DisplayCurrency.TRY, Assert.Single(assets.MoneyInGold.Rates).Currency);
    }

    [Fact]
    public void AnAccountAtNought_IsWorthNought_EvenWithNoRate()
    {
        // An account nothing has reached keeps its line. On a quiet feed it must not read "kur yok" and
        // mark the whole card short over money that is not there — nor bring a rate that explains nothing.
        var ziraat = Account(12, "Ziraat TL", SettlementUnit.TRY);

        var assets = AssetFold.Of(null, [], [ziraat.Account], [.. ziraat.Balances], [], Board, [], [], 0);

        Assert.Equal(0m, Assert.Single(assets.Bank).FineGoldGrams);
        Assert.True(assets.MoneyInGold.IsComplete);
        Assert.Empty(assets.MoneyInGold.Rates);
    }

    [Fact]
    public void SilverIsNeverAddedToGold()
    {
        // Two hallmarks, two metals, two totals. A tenant's gümüş counter weighs more than its altın one
        // and is worth a fraction of it; one figure over both would be a number in no unit.
        var assets = AssetFold.Of(
            null,
            [],
            [],
            [],
            [],
            Board,
            [Shelf(Karat.Karat14, 10, 100m, fine: 68.500m), Shelf(Karat.Silver925, 5, 200m, fine: 209.000m)],
            [],
            0
        );

        Assert.Equal(68.500m, assets.FineGoldGrams);
        Assert.Equal(209.000m, assets.FineSilverGrams);

        var silverRow = assets.Shelf.Rows.Single(r => r.Metal == MetalType.Silver);

        Assert.Equal(209.000m, silverRow.FineCostGrams);
    }

    [Fact]
    public void WhatAWatchCost_MovesNoMetalFigure()
    {
        // ⭐ Money beside grams, and never inside them. A watch holds no metal at all, so its cost
        // cannot join either metal figure and cannot be mistaken for part of one. It leaves the
        // response with the shelf's has for a reader who may not see what the tenant paid — both are
        // costs — but that is a visibility rule; this is the arithmetic, and the arithmetic keeps them
        // apart whoever is looking.
        var withWatches = AssetFold.Of(
            null,
            [],
            [],
            [],
            [],
            Board,
            [Shelf(Karat.Karat14, 40, 100m, fine: 68.500m)],
            [Watches(3, 45_000m)],
            0
        );
        var without = AssetFold.Of(null, [], [], [], [], Board, [Shelf(Karat.Karat14, 40, 100m, fine: 68.500m)], [], 0);

        Assert.Equal(without.FineGoldGrams, withWatches.FineGoldGrams);
        Assert.Equal(without.FineSilverGrams, withWatches.FineSilverGrams);

        Assert.Equal(3, withWatches.Shelf.Fixed.ProductCount);
        Assert.Equal(45_000m, Assert.Single(withWatches.Shelf.Fixed.Cost).Amount);
    }

    [Fact]
    public void TwoCurrenciesOfFixedCostStock_StayOnTwoLines()
    {
        // Lira and dollars do not add, here or anywhere else on this screen. Two lines rather than one
        // figure in no currency — the same rule the drawer's cash half already obeys.
        var assets = AssetFold.Of(
            null,
            [],
            [],
            [],
            [],
            Board,
            [],
            [Watches(2, 30_000m), Watches(1, 900m, DisplayCurrency.USD)],
            0
        );

        Assert.Equal(3, assets.Shelf.Fixed.ProductCount);
        Assert.Equal(2, assets.Shelf.Fixed.Cost.Count);
        Assert.Equal(30_000m, assets.Shelf.Fixed.Cost.Single(c => c.Currency == DisplayCurrency.TRY).Amount);
        Assert.Equal(900m, assets.Shelf.Fixed.Cost.Single(c => c.Currency == DisplayCurrency.USD).Amount);
    }

    [Fact]
    public void APieceMissingItsAyar_IsCountedAsAFaultAndNeverAddedToATotal()
    {
        // The other half of what used to be one apologetic number. This one IS missing from the
        // figures: a gram-based chain with no ayar — or no işçilik, now that the has spends it — holds
        // real metal the has above is short by, and the only cure is opening the product and filling
        // the field in. A watch needs no cure, which is why the two no longer share a line.
        var assets = AssetFold.Of(
            null,
            [],
            [],
            [],
            [],
            Board,
            [Shelf(Karat.Karat14, 40, 100m, fine: 68.500m)],
            [Watches(3, 45_000m)],
            incompleteProducts: 2
        );

        Assert.Equal(68.500m, assets.FineGoldGrams);
        Assert.Equal(2, assets.Shelf.IncompleteProductCount);
        Assert.Equal(3, assets.Shelf.Fixed.ProductCount);
    }

    // ── Precision ─────────────────────────────────────────────────────────────

    [Fact]
    public void TotalsRoundOnce_NotOncePerHallmark()
    {
        // Nine hallmarks whose per-row thousandths all round the same way. Rounding each and adding
        // the results drifts, and a tenant reading the headline against its own rows would find them
        // disagreeing with no way to tell which was wrong.
        var groups = Enumerable.Range(0, 9).Select(_ => Shelf(Karat.Karat14, 1, 1.111m, fine: 0.649935m)).ToList();

        var assets = AssetFold.Of(null, [], [], [], [], Board, groups, [], 0);

        // 9 × 1,111 × 0,585 = 5,849415 → 5,849. Row-by-row it would be 9 × 0,650 = 5,850.
        Assert.Equal(5.849m, assets.Shelf.FineCostGoldGrams);
        Assert.Equal(5.849m, assets.FineGoldGrams);
        Assert.NotEqual(assets.Shelf.Rows.Sum(r => r.FineCostGrams), assets.Shelf.FineCostGoldGrams);
    }

    [Fact]
    public void AWatchCost_IsCarriedAtThePrecisionItWasTyped()
    {
        // Kuruş, not folded grams. A jeweler checking this against their own book wants the number
        // they entered, and money has no three-decimal rounding rule to obey here.
        var assets = AssetFold.Of(null, [], [], [], [], Board, [], [Watches(1, 12_345.67m)], 0);

        Assert.Equal(12_345.67m, Assert.Single(assets.Shelf.Fixed.Cost).Amount);
    }

    // ── Empty and edge ────────────────────────────────────────────────────────

    [Fact]
    public void AnEmptiedDrawerRow_IsNotListedButKeepsItsHistoryAddressable()
    {
        // The balance table keeps a row that reached zero — that is what lets the movements screen
        // still answer "nereye gitti". It is not worth a line on a screen listing what the tenant holds.
        var asset = ValuableRef.Gold(Karat.Karat14);
        var emptied = VaultBalance.Open(vaultId: 1, asset);
        emptied.TryApply(VaultMovement.Create(HandTyped(1), asset, 5m, VaultMovementType.OpeningBalance, Context));
        emptied.TryApply(VaultMovement.Create(HandTyped(1), asset, 5m, VaultMovementType.Withdrawal, Context));

        var row = new VaultBalanceRow(1, emptied.Asset, emptied.Quantity);

        var assets = AssetFold.Of(null, [row], [], [], [], Board, [], [], 0);

        Assert.Empty(assets.Vault.Rows);
        Assert.Equal(0m, assets.FineGoldGrams);
    }

    [Fact]
    public void ATenantSellingOnlyWatches_ReportsThemRatherThanReadingAsEmpty()
    {
        // Zero metal is the honest answer for a tenant that stocks no gold, and it must not read as "no
        // stock": the watches are its whole inventory. They are stated, not counted as missing.
        var assets = AssetFold.Of(null, [], [], [], [], Board, [], [Watches(12, 180_000m)], 0);

        Assert.Equal(0m, assets.FineGoldGrams);
        Assert.Empty(assets.Shelf.Rows);
        Assert.Equal(12, assets.Shelf.Fixed.ProductCount);
        Assert.Equal(0, assets.Shelf.IncompleteProductCount);
    }

    [Fact]
    public void ATenantWithNoFixedCostStock_ReportsNoCostLinesAtAll()
    {
        // Nothing to say rather than a zero under a heading — the same rule that keeps a silver line
        // off a tenant that carries no silver.
        var assets = AssetFold.Of(null, [], [], [], [], Board, [Shelf(Karat.Karat14, 40, 100m, fine: 68.500m)], [], 0);

        Assert.Equal(0, assets.Shelf.Fixed.ProductCount);
        Assert.Empty(assets.Shelf.Fixed.Cost);
    }

    // ── Which bank, not just how much ─────────────────────────────────────────

    /// <summary>
    /// Every account gets its own row, named, with the id the screen links on.
    /// </summary>
    /// <remarks>
    /// <para>The block used to fold every account into one figure per currency, and a jeweler reading
    /// "Bankadaki para · Türk Lirası ₺13.242,59" over two accounts could not tell which one held it.
    /// Money at the bank is reconciled against a statement, and a statement is per account — so the
    /// account is the unit this half is read in, the way a drawer is the unit the other half is
    /// counted in.</para>
    ///
    /// <para>The id travels because the name is a link: this screen is admin-only and an account's own
    /// ledger had no door anywhere in the app.</para>
    /// </remarks>
    [Fact]
    public void EachAccount_GetsItsOwnNamedRow()
    {
        var garanti = Account(11, "Garanti TL", SettlementUnit.TRY, 13_242.59m);
        var kuveyt = Account(12, "Kuveyt Turk POS", SettlementUnit.TRY, 4_000m);

        var assets = AssetFold.Of(
            null,
            [],
            [garanti.Account, kuveyt.Account],
            [.. garanti.Balances, .. kuveyt.Balances],
            [],
            Board,
            [],
            [],
            0
        );

        Assert.Collection(
            assets.Bank,
            row =>
            {
                Assert.Equal(11, row.VaultId);
                Assert.Equal("Garanti TL", row.Name);
                Assert.Equal(SettlementUnit.TRY, row.Currency);
                Assert.Equal(13_242.59m, row.Amount);
            },
            row =>
            {
                Assert.Equal(12, row.VaultId);
                Assert.Equal("Kuveyt Turk POS", row.Name);
                Assert.Equal(4_000m, row.Amount);
            }
        );
    }

    /// <summary>
    /// An account nothing has reached yet still has a line, at nought.
    /// </summary>
    /// <remarks>
    /// <para>"Nothing landed here" is an answer somebody reconciling a statement needs, and an account
    /// missing from a list of the tenant's accounts reads as an account that does not exist. It is also
    /// the one case where the currency cannot come from a balance row — there is none — which is why
    /// the account carries its own.</para>
    /// </remarks>
    [Fact]
    public void AnAccountNothingHasReached_StillHasALineAtNought()
    {
        var garanti = Account(11, "Garanti TL", SettlementUnit.TRY, 13_242.59m);
        var untouched = Account(12, "Kuveyt Turk POS", SettlementUnit.TRY);

        var assets = AssetFold.Of(
            null,
            [],
            [garanti.Account, untouched.Account],
            [.. garanti.Balances],
            [],
            Board,
            [],
            [],
            0
        );

        var row = Assert.Single(assets.Bank, r => r.VaultId == 12);

        Assert.Equal(0m, row.Amount);
        Assert.Equal(SettlementUnit.TRY, row.Currency);
    }

    /// <summary>
    /// The accounts still add up to the one figure the currency line used to print.
    /// </summary>
    /// <remarks>
    /// The point of splitting the block is to say <i>where</i>, never to change <i>how much</i>. Stated
    /// as a sum rather than as two literals, so it keeps holding when the fixture changes.
    /// </remarks>
    [Fact]
    public void TheAccountsAddUpToWhatTheOneLineHeld()
    {
        var garanti = Account(11, "Garanti TL", SettlementUnit.TRY, 13_242.59m);
        var kuveyt = Account(12, "Kuveyt Turk POS", SettlementUnit.TRY, 4_000m);

        var assets = AssetFold.Of(
            null,
            [Cash(SettlementUnit.TRY, 3_904.60m)],
            [garanti.Account, kuveyt.Account],
            [.. garanti.Balances, .. kuveyt.Balances],
            [],
            Board,
            [],
            [],
            0
        );

        Assert.Equal(17_242.59m, assets.Bank.Sum(r => r.Amount));

        // And the drawers are untouched by any of it — the sum that must never be made.
        Assert.Equal(3_904.60m, Assert.Single(assets.Vault.Cash).Amount);
    }

    /// <summary>
    /// Two accounts in two currencies stay two rows, and are never added.
    /// </summary>
    /// <remarks>
    /// The same rule the drawers' cash obeys: lira and dollars share no scale, so a total over both is
    /// a number in no unit at all. Grouping by account rather than by currency does not soften it.
    /// </remarks>
    [Fact]
    public void TwoCurrenciesStayTwoAccounts()
    {
        var lira = Account(11, "Garanti TL", SettlementUnit.TRY, 10_000m);
        var dollars = Account(13, "Garanti USD", SettlementUnit.USD, 500m);

        var assets = AssetFold.Of(
            null,
            [],
            [lira.Account, dollars.Account],
            [.. lira.Balances, .. dollars.Balances],
            [],
            Board,
            [],
            [],
            0
        );

        Assert.Equal(2, assets.Bank.Count);
        Assert.Equal(10_000m, Assert.Single(assets.Bank, r => r.Currency == SettlementUnit.TRY).Amount);
        Assert.Equal(500m, Assert.Single(assets.Bank, r => r.Currency == SettlementUnit.USD).Amount);
    }
}
