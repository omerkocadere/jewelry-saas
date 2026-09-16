using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// The laws the cost model may never break, checked over sequences nobody chose by hand.
/// </summary>
/// <remarks>
/// <para><b>Why laws rather than worked examples.</b> An example test passes when the figure written
/// into it happens to match what the code produces — so it only ever guards the scenario its author
/// thought of, and it agrees with a wrong implementation as readily as a right one if the author's
/// arithmetic was wrong too. A law is checked against nothing: it says a quantity is conserved, and a
/// run that creates fine gold anywhere fails it whatever the figures were.</para>
///
/// <para><b>These sit beside <c>VaultPositionMathTests</c>, not instead of it.</b> That file's worked
/// examples are what a jeweler can check by hand, and they are how the model is explained; this one is
/// how it is defended. <c>CyclingTheDrawersOwnMoney_OnlyEverRealisesTheGainThatAlreadyStood</c> is the
/// same law as <see cref="NoSequenceOfMovements_CreatesFineGold"/>, written once with figures a person
/// can follow — kept there for exactly that reason.</para>
///
/// <para><b>Seeded, not random.</b> A failing run has to be reproducible from its own name, so the
/// seeds are the <c>InlineData</c> and the generator is <see cref="Random"/> with no other entropy.
/// Adding a seed is how this file grows; a failure names the seed that found it.</para>
/// </remarks>
public class MoneyConservationTests
{
    /// <summary>Grams of fine gold one lira buys at 6.250 ₺ — exact in decimal, so the noise floor is division alone.</summary>
    private const decimal WorthPerLira = 0.00016m;

    /// <summary>
    /// The tolerance, and why it is not zero.
    /// </summary>
    /// <remarks>
    /// <see cref="VaultPosition.UnitCostPureGold"/> divides, and a decimal division of figures that do
    /// not divide evenly truncates at the type's 28-29 significant digits. Nothing else here rounds.
    /// A hundred movements accumulate that error to around 1e-25 grams; this floor sits fifteen orders
    /// of magnitude above it and fifteen below the milligram the module reports in. A real leak — a
    /// movement whose cost is booked twice, or a transfer counted as trade — moves the figure by grams.
    /// </remarks>
    private const decimal NoiseFloor = 0.0000000001m;

    private static PositionEntry In(int id, decimal quantity, decimal cost) =>
        new(
            id,
            DateTimeOffset.UnixEpoch.AddMinutes(id),
            VaultMovementType.SaleTender,
            VaultSourceKind.Manual,
            quantity,
            cost
        );

    private static PositionEntry Out(int id, decimal quantity) =>
        new(
            id,
            DateTimeOffset.UnixEpoch.AddMinutes(id),
            VaultMovementType.SaleItemOut,
            VaultSourceKind.Manual,
            -quantity,
            null
        );

    private static PositionEntry TransferOut(int id, decimal quantity) =>
        new(
            id,
            DateTimeOffset.UnixEpoch.AddMinutes(id),
            VaultMovementType.TransferOut,
            VaultSourceKind.VaultTransfer,
            -quantity,
            null
        );

    private static PositionEntry TransferIn(int id, decimal quantity) =>
        new(
            id,
            DateTimeOffset.UnixEpoch.AddMinutes(id),
            VaultMovementType.TransferIn,
            VaultSourceKind.VaultTransfer,
            quantity,
            null
        );

    /// <summary>What is still to be earned on what the shop is holding, at today's rate.</summary>
    private static decimal Standing(VaultPosition position) => position.Quantity * WorthPerLira - position.PureGoldCost;

    /// <summary>
    /// <b>Law one: money cannot be created.</b> Whatever the shop does with its own lira — pays some
    /// out, takes some in, in any order and any amount — what it books as earned plus what is still
    /// waiting on the money it holds comes to exactly what was waiting before it started.
    /// </summary>
    /// <remarks>
    /// <para>This is the whole defence of giving cash a cost in gold. A jeweler's first objection to it
    /// is that paying out lira "earns" something, and that a counter could therefore run money in and
    /// out all afternoon and print gold. It cannot: realised and unrealised are one pot with a line
    /// through it, and a movement only moves the line.</para>
    ///
    /// <para><b>It never asks where the money was.</b> The position is keyed by valuable and tenant,
    /// never by drawer, so this law already holds across every place the shop keeps lira — which is why
    /// money at a bank can join the same pot without the arithmetic changing. Nothing here had to be
    /// written for that; it is the property being relied on.</para>
    /// </remarks>
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(42)]
    [InlineData(1907)]
    [InlineData(20260910)]
    public void NoSequenceOfMovements_CreatesFineGold(int seed)
    {
        var rng = new Random(seed);

        // What the shop was already holding when the day began, at whatever it paid over the years.
        var opening = new VaultPosition(rng.Next(10_000, 500_000), rng.Next(1, 80), UnsealedMovementCount: 0);
        var standingAtStart = Standing(opening);

        var position = opening;
        var earned = 0m;
        var id = 0;

        for (var step = 0; step < 100; step++)
        {
            var takingIn = position.Quantity <= 0m || rng.Next(2) == 0;

            if (takingIn)
            {
                var arriving = rng.Next(1, 50_000);
                position = VaultPositionMath.Apply(position, In(++id, arriving, arriving * WorthPerLira)).Position;
                continue;
            }

            // Never more than is there: a drawer that cannot go negative is the shape being modelled.
            var leaving = Math.Min(rng.Next(1, 50_000), position.Quantity);
            var fetched = leaving * WorthPerLira;
            var payout = VaultPositionMath.Apply(position, Out(++id, leaving));

            earned += fetched - payout.Relieved!.Value.PureGoldGrams;
            position = payout.Position;
        }

        var leaked = standingAtStart - (earned + Standing(position));

        Assert.True(
            Math.Abs(leaked) < NoiseFloor,
            $"{id} movements created {leaked:N12} grams of fine gold out of nothing. "
                + $"Standing at the start {standingAtStart:N6}; earned {earned:N6}; still standing {Standing(position):N6}."
        );
    }

    /// <summary>
    /// <b>Law two: carrying money from one of the shop's own places to another changes nothing.</b>
    /// Dropping every transfer leg out of a history leaves the identical position and the identical
    /// earnings.
    /// </summary>
    /// <remarks>
    /// <para>Stated as an equivalence rather than as "a transfer books zero", because zero is what a
    /// leg that was skipped and a leg that was applied-and-cancelled both report, and only one of those
    /// leaves the average where it was. Replaying the same day twice — once with the walk and once
    /// without — cannot be satisfied by a leg that quietly moved the average and moved it back.</para>
    ///
    /// <para>This is what will carry the drawer-to-bank and bank-to-bank moves the shop is about to
    /// get: they are transfers, and a transfer is neutral because it is a transfer — the skip is on
    /// <c>SourceKind</c>, so the refusal leg, which is spelled <c>Reversal</c>, is neutral too.</para>
    /// </remarks>
    [Theory]
    [InlineData(3)]
    [InlineData(11)]
    [InlineData(99)]
    [InlineData(20260910)]
    public void MovingMoneyBetweenTheShopsOwnPlaces_ChangesNeitherCostNorEarnings(int seed)
    {
        var rng = new Random(seed);
        var opening = new VaultPosition(rng.Next(10_000, 500_000), rng.Next(1, 80), UnsealedMovementCount: 0);

        var trade = new List<PositionEntry>();
        var withWalking = new List<PositionEntry>();
        var id = 0;
        var held = opening.Quantity;

        for (var step = 0; step < 60; step++)
        {
            if (rng.Next(3) == 0)
            {
                // A walk between two of the shop's own places. Both legs land in the tenant's history;
                // neither belongs in the one that never happened.
                var carried = Math.Min(rng.Next(1, 20_000), held);
                withWalking.Add(TransferOut(++id, carried));
                withWalking.Add(TransferIn(++id, carried));
                continue;
            }

            var entry =
                held <= 0m || rng.Next(2) == 0
                    ? In(++id, rng.Next(1, 50_000), 0m)
                    : Out(++id, Math.Min(rng.Next(1, 50_000), held));

            // The arriving legs are priced at today's rate; the figure matters only in that both
            // replays see the same one.
            if (entry.Quantity > 0m)
                entry = In(entry.Id, entry.Quantity, entry.Quantity * WorthPerLira);
            else
                entry = Out(entry.Id, -entry.Quantity);

            held += entry.Quantity;
            trade.Add(entry);
            withWalking.Add(entry);
        }

        var withoutTheWalk = VaultPositionMath.Replay(opening, trade);
        var withTheWalk = VaultPositionMath.Replay(opening, withWalking);

        Assert.Equal(withoutTheWalk, withTheWalk);
    }

    /// <summary>
    /// <b>Law three: a position is the sum of its movements.</b> The quantity a replay arrives at is
    /// the signed total of everything that moved, transfers excepted — which is the identity that lets
    /// one tenant-wide cost sit over balances kept drawer by drawer.
    /// </summary>
    /// <remarks>
    /// <c>VaultPositionMath.CarryingUnitCost</c> refuses outright when the replay and the summed
    /// <c>VaultBalance</c> rows disagree, so this identity is what keeps every cash figure on the
    /// position screen from going blank. Transfers are excluded on both sides of it: they are skipped
    /// here, and across the whole tenant their two legs cancel.
    /// </remarks>
    [Theory]
    [InlineData(5)]
    [InlineData(13)]
    [InlineData(20260910)]
    public void WhatAReplayHolds_IsWhatTheMovementsAddUpTo(int seed)
    {
        var rng = new Random(seed);
        var opening = new VaultPosition(rng.Next(10_000, 500_000), rng.Next(1, 80), UnsealedMovementCount: 0);

        var entries = new List<PositionEntry>();
        var id = 0;
        var held = opening.Quantity;

        for (var step = 0; step < 60; step++)
        {
            if (rng.Next(4) == 0)
            {
                var carried = Math.Min(rng.Next(1, 20_000), held);
                entries.Add(TransferOut(++id, carried));
                entries.Add(TransferIn(++id, carried));
                continue;
            }

            if (held <= 0m || rng.Next(2) == 0)
            {
                var arriving = rng.Next(1, 50_000);
                entries.Add(In(++id, arriving, arriving * WorthPerLira));
                held += arriving;
                continue;
            }

            var leaving = Math.Min(rng.Next(1, 50_000), held);
            entries.Add(Out(++id, leaving));
            held -= leaving;
        }

        var position = VaultPositionMath.Replay(opening, entries);

        var ledger =
            opening.Quantity
            + entries.Where(e => e.SourceKind is not VaultSourceKind.VaultTransfer).Sum(e => e.Quantity);

        Assert.Equal(ledger, position.Quantity);
        Assert.Equal(held, position.Quantity);
    }

    /// <summary>
    /// <b>Law four: who pays the bank's cut cannot change where the shop ends up.</b> The same ring at
    /// the same price leaves the same money, held at the same cost, whichever way the commission was
    /// settled.
    /// </summary>
    /// <remarks>
    /// <para><b>Why this is a law and not a preference.</b> The two bearers are a negotiation about the
    /// bank's fee, and the trade settles them differently — the customer covers it on the terminal, or
    /// the shop takes less and collects the difference in cash. Either way the shop ends the sale
    /// holding the ring's price. A model that lands them anywhere else is saying the shop earned or
    /// lost something by how it was paid, which is the one thing this module promises cannot happen.</para>
    ///
    /// <para><b>The trap it exists to catch.</b> A settling tender's <c>Quantity</c> is the goods
    /// figure the seller typed, and its <c>NetAmount</c> is what the bank deposits; on a store-borne
    /// card those differ by the cut. Posting the movement with the first — the obvious reading, and the
    /// one this plan was originally written with — inflates the balance by the commission on every card
    /// sale and books the shop the same lira at a lower cost, quietly improving the average. It reads
    /// correctly, it balances, and only this equality catches it.</para>
    ///
    /// <para>Figures chosen so every division is exact in has: at 6.000 ₺ a gram, ₺12.000 is 2,000 and
    /// the 2% split is 1,960 and 0,040. Nothing here leans on a rounding coincidence.</para>
    /// </remarks>
    [Fact]
    public void BothBearers_LeaveTheShopInTheSamePosition()
    {
        const decimal hasRate = 6_000m;
        const decimal price = 12_000m;

        var customerPays = Settles(Card(price, CommissionBearer.Customer, hasRate));

        // The shop takes less from the terminal, so the fiş stands open by the cut and the counter
        // collects it in cash — which is the whole of what "the shop bears it" means at a till.
        var shopBears = Card(price, CommissionBearer.Store, hasRate);
        var shortfall = price - shopBears.NetAmount;
        var shopPays = Settles(shopBears, Cash(shortfall, hasRate));

        // The law is only a law while the two figures differ. Pinned so it cannot quietly become a
        // tautology the day something makes SettledQuantity fall back to the typed figure.
        Assert.Equal(240m, shortfall);
        Assert.Equal(11_760m, shopBears.SettledQuantity);
        Assert.NotEqual(shopBears.Quantity, shopBears.SettledQuantity);

        Assert.Equal(customerPays, shopPays);
        Assert.Equal(82_000m, customerPays.Quantity);
        Assert.Equal(12m, customerPays.PureGoldCost);
    }

    /// <summary>Posts each tender the way <c>VaultPosting</c> does, and reports where the shop stands.</summary>
    /// <remarks>
    /// The quantity is the figure that <i>reaches a holder</i> and the cost is the shop's own valuation
    /// of it, sealed at the fiş's rate — <c>MovementBasis.AtStandard</c>, through the module's one
    /// rounding. Spelled out here rather than mocked so the law is checked against the same two
    /// conversions the handler performs.
    /// </remarks>
    private static VaultPosition Settles(params SaleDocumentTender[] tenders)
    {
        var opening = new VaultPosition(70_000m, 10m, UnsealedMovementCount: 0);
        var id = 0;

        return tenders.Aggregate(
            opening,
            (position, tender) =>
                VaultPositionMath
                    .Apply(
                        position,
                        In(
                            ++id,
                            tender.SettledQuantity,
                            VaultMovement.InPureGold(tender.StandardAmount!.Value, tender.RateUsed!.Value)
                        )
                    )
                    .Position
        );
    }

    /// <summary>
    /// No register at all: these pins are about what a drawer is relieved and sealed at, which reads
    /// the tender's money figures and never its has value.
    /// </summary>
    private static readonly FineSettlement NoHas = new(
        null,
        new ValuationBoard
        {
            GoldRates = new Dictionary<DisplayCurrency, FineRate>(),
            SilverRates = new Dictionary<DisplayCurrency, FineRate>(),
            ScrapPureFineness = new Dictionary<Karat, decimal>(),
            CoinPureGold = new Dictionary<int, decimal>(),
        }
    );

    private static SaleDocumentTender Card(decimal price, CommissionBearer bearer, decimal hasRate) =>
        SaleDocumentTender.Take(
            TenderKind.CreditCard,
            ValuableRef.Cash(SettlementUnit.TRY),
            LinePricing.Of(PriceBasis.PerUnit, price, 1m),
            pureGoldGrams: 0m,
            NoHas,
            standardAmount: price,
            rateUsed: hasRate,
            new SaleTenderCardTerms(1, 2m, bearer),
            bankAccountId: 1
        );

    private static SaleDocumentTender Cash(decimal amount, decimal hasRate) =>
        SaleDocumentTender.Take(
            TenderKind.Cash,
            ValuableRef.Cash(SettlementUnit.TRY),
            LinePricing.Of(PriceBasis.PerUnit, amount, 1m),
            pureGoldGrams: 0m,
            NoHas,
            standardAmount: amount,
            rateUsed: hasRate
        );
}
