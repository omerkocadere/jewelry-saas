using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Pins the drawer's sign convention and the one invariant a physical drawer has that a ledger does
/// not: <b>it cannot hold less than nothing</b>.
/// </summary>
/// <remarks>
/// <para>A current account may go either way — a customer can owe the shop or the shop the customer.
/// A drawer cannot. You cannot hand over a çeyrek that is not there, and a balance that says you can
/// is a balance the morning count will contradict with no way to explain the difference.</para>
///
/// <para>So the two guards are split by who made the mistake. A movement for the wrong drawer or the
/// wrong valuable is a programmer error and throws. Not enough in the drawer is a <i>business</i>
/// condition the seller can see and fix, so it comes back as a refusal the handler turns into 409.</para>
/// </remarks>
public class VaultLedgerTests
{
    private const int VaultId = 7;

    private static readonly ValuableRef Ceyrek = ValuableRef.Coin(goldCoinId: 3);
    private static readonly ValuableRef Lira = ValuableRef.Cash(SettlementUnit.TRY);
    private static readonly ValuableRef Scrap22 = ValuableRef.ScrapGold(Karat.Karat22);

    private static readonly VaultMovementContext Context = new(
        DateTimeOffset.UnixEpoch,
        ActorId: 1,
        ActorFullName: "Test Seller"
    );

    private static VaultMovement Movement(
        VaultMovementType type,
        decimal quantity,
        ValuableRef? asset = null,
        VaultDirection? direction = null,
        int vaultId = VaultId
    ) => VaultMovement.Create(vaultId, asset ?? Ceyrek, quantity, type, Context, direction);

    private static VaultBalance Balance(ValuableRef? asset = null, int vaultId = VaultId) =>
        VaultBalance.Open(vaultId, asset ?? Ceyrek);

    // ── Sign convention ───────────────────────────────────────────────────────

    [Fact]
    public void SaleTender_PutsValueIntoTheDrawer()
    {
        // The customer handed something over. It is in the drawer now.
        Assert.Equal(1, VaultMovementType.SaleTender.NaturalSign());
    }

    [Fact]
    public void SaleItemOut_TakesValueOutOfTheDrawer()
    {
        // A çeyrek sold, or the cash paid out for the scrap a customer brought in.
        Assert.Equal(-1, VaultMovementType.SaleItemOut.NaturalSign());
    }

    [Fact]
    public void Transfer_MovesOppositeWaysAtItsTwoEnds()
    {
        Assert.Equal(1, VaultMovementType.TransferIn.NaturalSign());
        Assert.Equal(-1, VaultMovementType.TransferOut.NaturalSign());
    }

    [Fact]
    public void CountAdjustment_HasNoNaturalSign()
    {
        // The whole point of a count is that the drawer may hold more or less than the book says.
        Assert.Null(VaultMovementType.CountAdjustment.NaturalSign());
    }

    [Fact]
    public void EveryMovementType_IsClassified()
    {
        // A type nobody assigned a sign to would slip past the factory guard entirely.
        foreach (var type in Enum.GetValues<VaultMovementType>())
        {
            var sign = type.NaturalSign();
            Assert.True(sign is null or 1 or -1, $"{type} has an impossible natural sign: {sign}");
        }
    }

    // ── The factory guard ─────────────────────────────────────────────────────

    [Fact]
    public void Create_StoresTheQuantitySignedByTheType()
    {
        Assert.Equal(2m, Movement(VaultMovementType.SaleTender, 2m).Quantity);
        Assert.Equal(-2m, Movement(VaultMovementType.SaleItemOut, 2m).Quantity);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(0)]
    public void Create_RejectsAnythingButAPositiveMagnitude(decimal quantity)
    {
        // Direction never travels in the sign — that is what the direction argument is for. A zero
        // movement moves no balance and only adds a line to the drawer's history.
        Assert.Throws<ArgumentOutOfRangeException>(() => Movement(VaultMovementType.SaleTender, quantity));
    }

    [Theory]
    [InlineData(VaultDirection.In, 2)]
    [InlineData(VaultDirection.Out, -2)]
    public void Create_LetsACountAdjustmentGoEitherWay(VaultDirection direction, decimal expected)
    {
        Assert.Equal(expected, Movement(VaultMovementType.CountAdjustment, 2m, direction: direction).Quantity);
    }

    [Fact]
    public void Create_RefusesACountAdjustmentWithNoDirection()
    {
        // Neither way is the safe guess for a count difference: one direction writes off metal that is
        // there, the other invents metal that is not.
        Assert.Throws<ArgumentNullException>(() => Movement(VaultMovementType.CountAdjustment, 2m));
    }

    [Fact]
    public void Create_IgnoresADirectionOnATypeThatHasItsOwn()
    {
        // The type wins. A caller passing the wrong direction alongside a tender cannot flip it.
        Assert.Equal(2m, Movement(VaultMovementType.SaleTender, 2m, direction: VaultDirection.Out).Quantity);
    }

    [Fact]
    public void Create_RefusesAValuableThatDescribesNothing()
    {
        // 22-karat US dollars. Nothing downstream — pricing, has conversion, the count sheet — has an
        // answer for it, so it must not reach a drawer in the first place.
        var nonsense = new ValuableRef { Kind = ValuableKind.Cash, Purity = Karat.Karat22 };

        Assert.Throws<ArgumentException>(() => Movement(VaultMovementType.SaleTender, 1m, nonsense));
    }

    [Fact]
    public void Create_SnapshotsWhoMovedIt()
    {
        // The drawer's history has to keep reading after the seller leaves and their user row goes.
        Assert.Equal("Test Seller", Movement(VaultMovementType.SaleTender, 1m).ActorFullName);
    }

    // ── Applying to a balance ─────────────────────────────────────────────────

    [Fact]
    public void Balance_StartsAtZero()
    {
        Assert.Equal(0m, Balance().Quantity);
    }

    [Fact]
    public void Balance_AccumulatesMovementsInOrder()
    {
        var balance = Balance();

        Assert.True(balance.TryApply(Movement(VaultMovementType.OpeningBalance, 5m)));
        Assert.True(balance.TryApply(Movement(VaultMovementType.SaleTender, 2m)));
        Assert.True(balance.TryApply(Movement(VaultMovementType.SaleItemOut, 3m)));

        Assert.Equal(4m, balance.Quantity);
    }

    [Fact]
    public void Balance_RefusesToGoNegative()
    {
        // You cannot hand over a çeyrek that is not in the drawer.
        var balance = Balance();

        Assert.True(balance.TryApply(Movement(VaultMovementType.OpeningBalance, 2m)));
        Assert.False(balance.TryApply(Movement(VaultMovementType.SaleItemOut, 3m)));
    }

    [Fact]
    public void Balance_IsUnchangedByARefusedMovement()
    {
        // A refusal must not half-apply. The handler turns false into a 409 and the drawer stands.
        var balance = Balance();
        balance.TryApply(Movement(VaultMovementType.OpeningBalance, 2m));

        balance.TryApply(Movement(VaultMovementType.SaleItemOut, 3m));

        Assert.Equal(2m, balance.Quantity);
    }

    [Fact]
    public void Balance_MayBeEmptiedExactly()
    {
        // The boundary is zero, and zero is allowed — an empty drawer is an ordinary drawer.
        var balance = Balance();
        balance.TryApply(Movement(VaultMovementType.OpeningBalance, 2m));

        Assert.True(balance.TryApply(Movement(VaultMovementType.SaleItemOut, 2m)));
        Assert.Equal(0m, balance.Quantity);
    }

    [Fact]
    public void Balance_RefusesAMovementForAnotherDrawer()
    {
        var balance = Balance(vaultId: 99);

        Assert.Throws<InvalidOperationException>(() => balance.TryApply(Movement(VaultMovementType.SaleTender, 1m)));
    }

    [Fact]
    public void Balance_RefusesAMovementForAnotherValuable()
    {
        // Two çeyrek and 2 g of 22K scrap are not interchangeable, and the row that mixes them is one
        // no count can ever reconcile.
        var balance = Balance(Scrap22);

        Assert.Throws<InvalidOperationException>(
            () => balance.TryApply(Movement(VaultMovementType.SaleTender, 1m, Ceyrek))
        );
    }

    [Fact]
    public void Balance_KeepsCashAndCoinsApart()
    {
        // Same drawer, same quantity, different things. Equality is by the valuable, not by the number.
        var cash = Balance(Lira);

        Assert.Throws<InvalidOperationException>(
            () => cash.TryApply(Movement(VaultMovementType.SaleTender, 1m, Ceyrek))
        );
    }

    [Fact]
    public void Balance_AddressesItselfByAssetKey()
    {
        // The key groups a drawer's rows and names them in payloads — the same spelling the movement
        // uses, or the two can never be matched up.
        Assert.Equal("SCRAP:22", Balance(Scrap22).Asset.AssetKey);
    }
}
