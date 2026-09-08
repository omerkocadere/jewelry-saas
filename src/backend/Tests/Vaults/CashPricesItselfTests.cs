using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// <b>Money is its own price</b>, and a drawer movement that forgot it cost every later payout its
/// profit.
/// </summary>
/// <remarks>
/// <para>A hand-posted cash collection reached the drawer with no <c>Amount</c>. <c>Stamp</c> returns
/// without sealing a movement it cannot value, an unsealed <i>arrival</i> marks the whole position for
/// that currency incomplete, and from that moment <c>CarryingUnitCost</c> refuses to answer — so every
/// cash payout out of that drawer counted as an uncosted line and booked nothing.</para>
///
/// <para><b>What made it hard to see:</b> the drawer ledger went on working. It relieved cost at the
/// average and stamped each payout with its own realised profit, so the movement row read
/// <c>+0,405 Has</c> while the fiş that produced it read <c>0,000</c>. Two answers to one question,
/// found by walking a jeweler through buying scrap with cash.</para>
///
/// <para>The rule is in the factory rather than at the six call sites because there is no judgement to
/// make: for cash the quantity <i>is</i> the money. A caller that omits it is not withholding an
/// opinion, and the position it breaks cannot be repaired without a cost reset.</para>
/// </remarks>
public class CashPricesItselfTests
{
    private const int VaultId = 7;

    private static readonly VaultMovementContext Bare = new(
        DateTimeOffset.UnixEpoch,
        ActorId: 1,
        ActorFullName: "Test Seller"
    );

    [Fact]
    public void CashWithNoAmount_IsPricedAtItself()
    {
        var movement = VaultMovement.Create(
            VaultId,
            ValuableRef.Cash(SettlementUnit.TRY),
            5_000m,
            VaultMovementType.Deposit,
            Bare
        );

        Assert.Equal(1m, movement.UnitPrice);
        Assert.Equal(5_000m, movement.Amount);
        Assert.Equal(SettlementUnit.TRY, movement.ValuationCurrency);
    }

    [Fact]
    public void SoPricedItCanBeSealed_WhichIsTheWholePoint()
    {
        var movement = VaultMovement.Create(
            VaultId,
            ValuableRef.Cash(SettlementUnit.TRY),
            5_000m,
            VaultMovementType.Deposit,
            Bare
        );

        movement.Stamp(new MovementSeal(PureGoldRate: 7_000m, CostBasisPureGold: null, RealizedProfitPureGold: null));

        // Sealed, so the arrival leaves the drawer's cash position complete. Left unstamped it would
        // have been the one row that stops every later payout from booking anything.
        Assert.NotNull(movement.CostBasisPureGold);
        Assert.Equal(0.714m, movement.PureGoldValue);
    }

    [Fact]
    public void ForeignCash_IsPricedInItsOwnCurrency()
    {
        var movement = VaultMovement.Create(
            VaultId,
            ValuableRef.Cash(SettlementUnit.USD),
            100m,
            VaultMovementType.Withdrawal,
            Bare
        );

        Assert.Equal(SettlementUnit.USD, movement.ValuationCurrency);
        Assert.Equal(100m, movement.Amount);
    }

    [Fact]
    public void AnAmountTheCallerNamed_IsLeftAlone()
    {
        // A fiş prices its own cash lines and may have charged a card fee on top; the factory must not
        // overwrite a figure somebody worked out.
        var movement = VaultMovement.Create(
            VaultId,
            ValuableRef.Cash(SettlementUnit.TRY),
            5_000m,
            VaultMovementType.SaleTender,
            Bare with
            {
                UnitPrice = 1m,
                Amount = 5_050m,
                Currency = SettlementUnit.TRY,
            }
        );

        Assert.Equal(5_050m, movement.Amount);
    }

    [Fact]
    public void Metal_IsNeverPricedForTheCaller()
    {
        // 20 grams of scrap is not 20 lira. Metal has a price only somebody who weighed and negotiated
        // it can supply, and inventing one here would book a whole drawer of hurda at face value.
        var movement = VaultMovement.Create(
            VaultId,
            ValuableRef.ScrapGold(Karat.Karat22),
            20m,
            VaultMovementType.Deposit,
            Bare
        );

        Assert.Null(movement.Amount);
        Assert.Null(movement.UnitPrice);
        Assert.Null(movement.ValuationCurrency);
    }

    [Fact]
    public void ACoin_IsNeverPricedForTheCaller()
    {
        var movement = VaultMovement.Create(
            VaultId,
            ValuableRef.Coin(goldCoinId: 3),
            5m,
            VaultMovementType.Deposit,
            Bare
        );

        Assert.Null(movement.Amount);
    }

    /// <summary>
    /// A seal carries where its rate came from as surely as it carries the rate — otherwise a typed
    /// figure cannot be told apart from one the feed gave.
    /// </summary>
    [Fact]
    public void ASealCarriesWhereItsRateCameFrom()
    {
        var movement = VaultMovement.Create(
            VaultId,
            ValuableRef.Cash(SettlementUnit.TRY),
            5_000m,
            VaultMovementType.Deposit,
            Bare
        );

        movement.Stamp(new MovementSeal(7_000m, null, null, PureGoldRateSource.Entered));

        Assert.Equal(PureGoldRateSource.Entered, movement.PureGoldRateSource);
    }

    /// <summary>
    /// A movement that cannot be sealed carries no source either: a rate that was never applied has
    /// no provenance to record.
    /// </summary>
    [Fact]
    public void AnUnsealedMovementCarriesNoSourceEither()
    {
        var movement = VaultMovement.Create(
            VaultId,
            ValuableRef.ScrapGold(Karat.Karat22),
            20m,
            VaultMovementType.Deposit,
            Bare
        );

        movement.Stamp(new MovementSeal(7_000m, null, null, PureGoldRateSource.Feed));

        Assert.Null(movement.PureGoldRateSource);
    }
}
