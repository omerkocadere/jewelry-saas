using KuyumSmart.Domain.AiStudio.Credits;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>
/// Minting a lot (purchase / welcome / gift) must produce a lot AND a matching ledger entry whose type is
/// derived from the source — so a mismatched pair can never be constructed — and whose amount equals the
/// granted credits (no ×2 "unit" conversion). Packages/welcome/grant define WHOLE credits; the lot stores that
/// same decimal amount directly.
/// </summary>
public class CreditGrantTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_Purchase_MintsLotAndPurchaseEntry_SameAmount()
    {
        var (lot, transaction) = CreditGrant.Create(
            tenantId: 1,
            credits: 50m,
            Now,
            validityDays: 365,
            CreditSource.Purchase,
            new CreditLotSnapshot("Studio Starter", UnitPrice: 0.5m)
        );

        Assert.Equal(50m, lot.InitialCredits);
        Assert.Equal(50m, lot.RemainingCredits);
        Assert.Equal(CreditSource.Purchase, lot.Source);
        Assert.Equal(CreditTransactionType.Purchase, transaction.Type);
        Assert.Equal(50m, transaction.Amount); // positive grant, minted 1:1 (no unit ×2)
    }

    [Theory]
    [InlineData(CreditSource.Purchase, CreditTransactionType.Purchase)]
    [InlineData(CreditSource.Promo, CreditTransactionType.PromoGrant)]
    [InlineData(CreditSource.Refund, CreditTransactionType.Refund)]
    [InlineData(CreditSource.ManualAdjustment, CreditTransactionType.ManualAdjustment)]
    public void Create_DerivesLedgerTypeFromSource(CreditSource source, CreditTransactionType expectedType)
    {
        var (_, transaction) = CreditGrant.Create(
            tenantId: 1,
            credits: 100m,
            Now,
            validityDays: 30,
            source,
            new CreditLotSnapshot("Hoş geldin hediyesi", UnitPrice: 0m)
        );

        Assert.Equal(expectedType, transaction.Type);
    }
}
