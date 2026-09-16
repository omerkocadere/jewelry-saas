using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// The one arithmetic that binds the fiş to the drawer: metal taken in and later sold must earn,
/// across the two events, exactly what the whole trade earned and not a milligram more.
/// </summary>
/// <remarks>
/// <para><b>Why this file exists.</b> A purchase books its gain over two screens — once on the fiş, as
/// the hurda's has at the shop's own milyem less the has paid out for it, and once in the drawer, as
/// whatever the metal fetches above what the drawer carried it at. The two only add up because the drawer
/// carries the metal at <i>the same standard the fiş measured against</i>. Nothing in the type system
/// says so, both figures look independently reasonable, and getting it wrong changes no behaviour a
/// screen or a build would notice.</para>
///
/// <para><b>The two ways it gets broken, both by someone being helpful:</b></para>
/// <list type="bullet">
///   <item>Carrying at <b>what was paid</b> — the ordinary instinct that stock is held at cost. The
///   fiş already booked the gain, so the sale books it a second time and a purchase reports roughly
///   twice what it made.</item>
///   <item>Carrying at the metal's <b>fine content</b> — reasoning that a drawer should hold what is
///   physically in it. The shop's own margin then never converts to profit at all.</item>
/// </list>
///
/// <para>Figures are Muhammet Bey's own worked example (2,60 g of 14K at a 570 standard against a 585
/// hallmark), so a jeweler can check this file by hand.</para>
/// </remarks>
public class MetalRoundTripTests
{
    private const decimal Rate = 7000m;

    /// <summary>2,60 g of 14K hurda: 585 in the metal, 570 the shop's standing rule.</summary>
    private const decimal Grams = 2.60m;
    private const decimal StandardAmount = 10_374m; // 2,60 × 0,570 × 7.000
    private const decimal Paid = 10_000m; // what the counter actually agreed

    /// <summary>The shop's board: has at 7.000, and 14K counted at its 570 standard.</summary>
    private static readonly FineSettlement Gold = new(
        FineMetal.Gold,
        new ValuationBoard
        {
            GoldRates = new Dictionary<DisplayCurrency, FineRate>
            {
                [DisplayCurrency.TRY] = new(Rate, PureGoldRateSource.Feed, DateTimeOffset.UnixEpoch),
            },
            SilverRates = new Dictionary<DisplayCurrency, FineRate>(),
            ScrapPureFineness = new Dictionary<Karat, decimal> { [Karat.Karat14] = 0.570m },
            CoinPureGold = new Dictionary<int, decimal>(),
        }
    );

    /// <summary>
    /// The fiş's half — the purchase itself: the hurda in at the shop's has milyem, less the lira
    /// counted out for it.
    /// </summary>
    private static decimal BuyProfit()
    {
        var scrap = SaleDocumentTender.Take(
            TenderKind.ScrapGold,
            ValuableRef.ScrapGold(Karat.Karat14),
            LinePricing.Of(PriceBasis.Lot, Grams, Paid),
            pureGoldGrams: PureMetal.GoldGrams(Karat.Karat14, Grams),
            Gold,
            standardAmount: StandardAmount
        );

        var payout = SaleDocumentItem.ForValuable(
            ValuableRef.Cash(SettlementUnit.TRY),
            LinePricing.Of(PriceBasis.PerUnit, Paid, 1m),
            pureGoldGrams: 0m,
            Gold.Of(ValuableRef.Cash(SettlementUnit.TRY), Paid)
        );

        var fis = SaleDocument.Complete(
            "F-2026-000001",
            storeId: 1,
            vaultId: 1,
            customerId: null,
            DisplayCurrency.TRY,
            SaleKind.Gold,
            new SaleTotals(Paid, Paid, 0m, scrap.PureGoldGrams),
            [payout],
            [scrap],
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(Rate, PureGoldRateSource.Feed, null, CurrentAccountFineValue: 0m),
            new SaleDocumentContext(DateTimeOffset.UnixEpoch, 1, "Test Seller")
        );

        return Assert.Single(fis.Profits).Amount;
    }

    /// <summary>The drawer's half — what the metal fetched above what the drawer held it at.</summary>
    private static decimal SellProfit(decimal costBasisPureGold, decimal fetchedPureGold)
    {
        var bought = new PositionEntry(
            1,
            DateTimeOffset.UnixEpoch,
            VaultMovementType.SaleTender,
            VaultSourceKind.Manual,
            Grams,
            costBasisPureGold
        );

        var sold = new PositionEntry(
            2,
            DateTimeOffset.UnixEpoch.AddDays(90),
            VaultMovementType.SaleItemOut,
            VaultSourceKind.Manual,
            -Grams,
            null
        );

        // The gain belongs to the movement that earned it, so it is asked of the step rather than
        // of the position: what the metal fetched, less what the drawer was relieved of.
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [bought]);
        var step = VaultPositionMath.Apply(held, sold);

        return fetchedPureGold - step.Relieved!.Value.PureGoldGrams;
    }

    [Fact]
    public void BuyingAndThenSellingTheSameMetal_EarnsExactlyWhatTheWholeTradeEarned()
    {
        // Paid 10.000 ₺ (1,4286 has) for metal that later fetches 10.647 ₺ (1,521 has — its own fine
        // content). The trade made 0,0924 has, and the two screens must divide that, never restate it.
        var paidInHas = ValuationMath.FineGramsOf(Paid, Rate);
        var standardInHas = ValuationMath.FineGramsOf(StandardAmount, Rate);
        var fetched = PureMetal.GoldGrams(Karat.Karat14, Grams); // 1,521

        var whole = fetched - paidInHas;
        var split = BuyProfit() + SellProfit(costBasisPureGold: standardInHas, fetchedPureGold: fetched);

        Assert.Equal(whole, split);
    }

    [Fact]
    public void TheDrawersCostIsTheSameStandardTheFisMeasuredAgainst_AndOnlyThatValueBalances()
    {
        // The invariant stated as the equation it comes from:
        //     (standard − paid) + (fetched − basis) == fetched − paid   ⟺   basis == standard
        // Every other basis leaves a residue, and the two below are the ones a reader reaches for.
        var paidInHas = ValuationMath.FineGramsOf(Paid, Rate); // 1,429
        var standardInHas = ValuationMath.FineGramsOf(StandardAmount, Rate); // 1,482
        var metalInHas = PureMetal.GoldGrams(Karat.Karat14, Grams); // 1,521
        var whole = metalInHas - paidInHas;

        Assert.Equal(whole, BuyProfit() + SellProfit(standardInHas, metalInHas));

        // Held at what was paid: the fiş's 0,053 is banked, then banked again by the sale.
        Assert.Equal(whole + BuyProfit(), BuyProfit() + SellProfit(paidInHas, metalInHas));

        // Held at the metal's own content: the shop's 15-milyem margin never becomes profit.
        Assert.Equal(whole - (metalInHas - standardInHas), BuyProfit() + SellProfit(metalInHas, metalInHas));
    }

    [Fact]
    public void AStampedPurchase_CarriesTheStandardAsItsCost_NotWhatWasPaid()
    {
        // The seam where the two halves are actually joined: VaultPosting resolves
        // MovementBasis.AtStandard into this seal, and Stamp only falls back to what was paid when no
        // standard came with it. Collapsing that fallback to "always what was paid" is the one-line
        // edit that produces the double count, and it reads like a simplification.
        var movement = VaultMovement.Create(
            vaultId: 1,
            ValuableRef.ScrapGold(Karat.Karat14),
            Grams,
            VaultMovementType.SaleTender,
            new VaultMovementContext(
                DateTimeOffset.UnixEpoch,
                ActorId: 1,
                ActorFullName: "Test Seller",
                Amount: Paid,
                Currency: SettlementUnit.TRY
            )
        );

        movement.Stamp(new MovementSeal(Rate, VaultMovement.InPureGold(StandardAmount, Rate)));

        Assert.Equal(1.429m, movement.PureGoldValue); // 10.000 ₺ — what the drawer handed over
        Assert.Equal(1.482m, movement.CostBasisPureGold); // 10.374 ₺ — what it is carried at
    }

    [Fact]
    public void AMovementWithNoStandard_FallsBackToWhatWasPaid()
    {
        // Cash, a coin at the market quote, anything the shop did not value for itself: paid and cost
        // are the same figure and there is no first half to avoid counting twice.
        var movement = VaultMovement.Create(
            vaultId: 1,
            ValuableRef.Cash(SettlementUnit.TRY),
            Paid,
            VaultMovementType.SaleTender,
            new VaultMovementContext(
                DateTimeOffset.UnixEpoch,
                ActorId: 1,
                ActorFullName: "Test Seller",
                Amount: Paid,
                Currency: SettlementUnit.TRY
            )
        );

        movement.Stamp(new MovementSeal(Rate, CostBasisPureGold: null));

        Assert.Equal(movement.PureGoldValue, movement.CostBasisPureGold);
    }

    [Fact]
    public void MetalSoldForLessThanItsContent_LosesTheDifference_NotTheWholeMargin()
    {
        // What melting actually costs shows up here and nowhere earlier: the drawer held 1,482 and the
        // refinery's cheque was worth 1,450. The shop keeps the fiş's gain and eats the shortfall,
        // which is the whole reason the margin is not banked at purchase.
        var standardInHas = ValuationMath.FineGramsOf(StandardAmount, Rate);

        Assert.Equal(-0.032m, SellProfit(standardInHas, fetchedPureGold: 1.450m));
    }
}
