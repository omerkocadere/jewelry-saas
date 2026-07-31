using KuyumSmart.Domain.AiStudio.Credits;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>
/// The credit lot is the wallet's unit of account. These lock the DECIMAL money math (spec §13: a premium
/// variation costs 1.5 credits, so a balance can be fractional) and the FIFO consume/refund/expire mechanics
/// the wallet service relies on.
/// </summary>
public class CreditLotTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static CreditLot Lot(decimal credits) =>
        CreditLot.Create(
            tenantId: 1,
            credits,
            Now,
            Now.AddDays(365),
            CreditSource.Purchase,
            new CreditLotSnapshot("Test", UnitPrice: 0.5m)
        );

    [Fact]
    public void Create_SetsInitialAndRemaining_Active()
    {
        var lot = Lot(50m);

        Assert.Equal(50m, lot.InitialCredits);
        Assert.Equal(50m, lot.RemainingCredits);
        Assert.Equal(CreditLotStatus.Active, lot.Status);
    }

    [Fact]
    public void ConsumeUpTo_WithinBalance_ReturnsAmount_AndStaysActive()
    {
        var lot = Lot(10m);

        var taken = lot.ConsumeUpTo(1.5m);

        Assert.Equal(1.5m, taken);
        Assert.Equal(8.5m, lot.RemainingCredits);
        Assert.Equal(CreditLotStatus.Active, lot.Status);
    }

    [Fact]
    public void PremiumSpend_FromTwoCredits_LeavesHalfCredit()
    {
        // The whole reason the ledger is decimal: 2.0 − 1.5 (one premium variation) = 0.5, not 0 or 1.
        var lot = Lot(2m);

        lot.ConsumeUpTo(1.5m);

        Assert.Equal(0.5m, lot.RemainingCredits);
        Assert.Equal(CreditLotStatus.Active, lot.Status);
    }

    [Fact]
    public void ConsumeUpTo_MoreThanRemaining_CapsAtRemaining_AndDepletes()
    {
        var lot = Lot(1.5m);

        var taken = lot.ConsumeUpTo(2m);

        Assert.Equal(1.5m, taken);
        Assert.Equal(0m, lot.RemainingCredits);
        Assert.Equal(CreditLotStatus.Depleted, lot.Status);
    }

    [Fact]
    public void ConsumeUpTo_ExactlyRemaining_Depletes()
    {
        var lot = Lot(1.5m);

        lot.ConsumeUpTo(1.5m);

        Assert.Equal(0m, lot.RemainingCredits);
        Assert.Equal(CreditLotStatus.Depleted, lot.Status);
    }

    [Fact]
    public void ConsumeUpTo_ZeroOrNegative_Throws()
    {
        var lot = Lot(5m);

        Assert.Throws<ArgumentOutOfRangeException>(() => lot.ConsumeUpTo(0m));
        Assert.Throws<ArgumentOutOfRangeException>(() => lot.ConsumeUpTo(-1m));
    }

    [Fact]
    public void Refund_OnDepletedLot_AddsBack_AndReactivates()
    {
        var lot = Lot(1.5m);
        lot.ConsumeUpTo(1.5m); // now Depleted, 0 remaining

        lot.Refund(1m);

        Assert.Equal(1m, lot.RemainingCredits);
        Assert.Equal(CreditLotStatus.Active, lot.Status);
    }

    [Fact]
    public void Refund_OnActiveLot_JustAdds()
    {
        var lot = Lot(1m);

        lot.Refund(0.5m);

        Assert.Equal(1.5m, lot.RemainingCredits);
        Assert.Equal(CreditLotStatus.Active, lot.Status);
    }

    [Fact]
    public void Expire_ForfeitsRemaining_ReturnsForfeitedAmount()
    {
        var lot = Lot(3.5m);

        var forfeited = lot.Expire();

        Assert.Equal(3.5m, forfeited);
        Assert.Equal(0m, lot.RemainingCredits);
        Assert.Equal(CreditLotStatus.Expired, lot.Status);
    }

    [Fact]
    public void Create_ZeroOrNegativeCredits_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Lot(0m));
        Assert.Throws<ArgumentOutOfRangeException>(() => Lot(-5m));
    }

    [Fact]
    public void Create_ExpiryNotAfterPurchase_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CreditLot.Create(1, 10m, Now, Now, CreditSource.Purchase, new CreditLotSnapshot("Test", 0m))
        );
    }

    [Fact]
    public void CreateRefundLot_CarriesAmount_AndRefundSource()
    {
        var lot = CreditLot.CreateRefundLot(tenantId: 1, amount: 1.5m, Now);

        Assert.Equal(1.5m, lot.InitialCredits);
        Assert.Equal(1.5m, lot.RemainingCredits);
        Assert.Equal(CreditSource.Refund, lot.Source);
        Assert.Equal(CreditLotStatus.Active, lot.Status);
    }
}
