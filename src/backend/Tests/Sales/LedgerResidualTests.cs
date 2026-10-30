using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// Pins the register a fiş leaves its residual in — the difference between owing 20.000 lira and
/// owing 20 grams, which is the difference between who carries the price risk.
/// </summary>
public class LedgerResidualTests
{
    [Fact]
    public void MoneyResidual_IsCarriedAsIs()
    {
        var residual = LedgerResidual.InMoney(SettlementUnit.TRY, 20_000m);

        Assert.Equal(SettlementUnit.TRY, residual.Unit);
        Assert.Equal(20_000m, residual.Amount);

        // No conversion happened, so there is no rate to record. A rate stored here would read as a
        // conversion that never took place.
        Assert.Null(residual.RateUsed);
        Assert.False(residual.IsMetal);
    }

    [Fact]
    public void MetalResidual_IsTheMoneyDividedByTheFineGramRate()
    {
        // 20.000 lira at 6.625,67/g of fine gold.
        var residual = LedgerResidual.InMetal(SettlementUnit.PureGoldGram, 20_000m, 6_625.67m);

        Assert.Equal(SettlementUnit.PureGoldGram, residual.Unit);
        Assert.Equal(3.019m, residual.Amount);
        Assert.Equal(6_625.67m, residual.RateUsed);
        Assert.True(residual.IsMetal);
    }

    [Fact]
    public void AConvertedResidualKeepsItsDirection()
    {
        // Negative means the tenant owes — it took metal in and has not paid for it. Dropping the sign
        // in the conversion turns a debt the tenant owes into one it is owed, and the result is a
        // perfectly valid number that nothing downstream can catch.
        var residual = LedgerResidual.InMetal(SettlementUnit.PureGoldGram, -20_000m, 6_625.67m);

        Assert.Equal(-3.019m, residual.Amount);
    }

    [Fact]
    public void TheRateIsSnapshotted_NotReDerivable()
    {
        // The rate is what makes the gram figure mean anything, and it is gone the moment the market
        // moves. A statement two months later has to be able to say what 3,019 g was agreed against.
        var residual = LedgerResidual.InMetal(SettlementUnit.PureGoldGram, 20_000m, 6_625.67m);

        Assert.Equal(6_625.67m, residual.RateUsed);
    }

    [Fact]
    public void AMoneyUnitCannotBeAskedForAsMetal()
    {
        Assert.Throws<ArgumentException>(() => LedgerResidual.InMetal(SettlementUnit.TRY, 20_000m, 6_625.67m));
    }

    [Fact]
    public void AZeroRateIsRefused()
    {
        // Not merely a bad divisor: a tenant with no rate in hand must refuse the sale rather than
        // invent a debt in the wrong size.
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            LedgerResidual.InMetal(SettlementUnit.PureGoldGram, 20_000m, 0m)
        );
    }

    [Fact]
    public void FineGramsRoundToThreeDecimals()
    {
        // Three, like every other fine-gram figure. Weighing is two decimals; this is a quotient and
        // nobody put it on a scale.
        Assert.Equal(1.509m, ValuationMath.FineGramsOf(10_000m, 6_625.67m));
    }

    /// <summary>
    /// The fiş keeps a gram debt to the milligram and the ledger to the centigram. Money that converts to less than
    /// half a centigram would be posted as 0,00 — a debt the fiş states and the statement cannot — so the residual
    /// says so, and the sale is refused before the fiş exists (<c>SaleErrors.ResidualTooSmallForMetal</c>).
    /// </summary>
    [Theory]
    [InlineData(20, true)] // 0,003 g at 6.625,67
    [InlineData(-20, true)]
    [InlineData(33.12, false)] // 0,005 g: the first figure the ledger keeps, as 0,01
    [InlineData(20_000, false)]
    public void AConvertedDebtUnderHalfACentigram_IsNothingOnTheLedger(decimal money, bool nothing)
    {
        var residual = LedgerResidual.InMetal(SettlementUnit.PureGoldGram, money, 6_625.67m);

        Assert.Equal(nothing, residual.IsNothingOnTheLedger);
    }

    [Fact]
    public void ASettledResidual_IsNotADebtTheLedgerLost()
    {
        // Nothing owed is not a figure rounded away: there is no entry to refuse.
        Assert.False(LedgerResidual.InMoney(SettlementUnit.TRY, 0m).IsNothingOnTheLedger);
    }

    [Fact]
    public void ASettledDocumentCannotCarryAResidual()
    {
        // A register recorded against nothing is the first thing to mislead a statement.
        Assert.Throws<InvalidOperationException>(() =>
            SaleDocument.Complete(
                "FIS-2026-00002",
                storeId: 1,
                vaultId: 2,
                counterpartyId: 4,
                currency: DisplayCurrency.TRY,
                kind: SaleKind.Gold,
                items: [FisLines.Given(100_000m)],
                tenders: [FisLines.Taken(100_000m)],
                residual: LedgerResidual.InMetal(SettlementUnit.PureGoldGram, 20_000m, 6_625.67m),
                seal: new SaleSeal(null, null, null, CurrentAccountFineValue: 3.019m),
                context: new SaleDocumentContext(DateTimeOffset.UnixEpoch, 7, "Test"),
                identification: IdentificationStamps.Small
            )
        );
    }

    [Fact]
    public void ADocumentRecordsTheRegisterItCarried()
    {
        var document = SaleDocument.Complete(
            "FIS-2026-00003",
            storeId: 1,
            vaultId: 2,
            counterpartyId: 4,
            currency: DisplayCurrency.TRY,
            kind: SaleKind.Gold,
            items: [FisLines.Given(100_000m)],
            tenders: [FisLines.Taken(80_000m)],
            residual: LedgerResidual.InMetal(SettlementUnit.PureGoldGram, 20_000m, 6_625.67m),
            seal: new SaleSeal(null, null, null, CurrentAccountFineValue: 3.019m),
            context: new SaleDocumentContext(DateTimeOffset.UnixEpoch, 7, "Test"),
            identification: IdentificationStamps.Small
        );

        // The money residual is the balance invariant and stays money whatever the debt was carried
        // in — ItemsTotal minus TendersTotal has to keep adding up on the fiş the customer holds.
        Assert.Equal(20_000m, document.CurrentAccountAmount);

        Assert.Equal(SettlementUnit.PureGoldGram, document.CurrentAccountUnit);
        Assert.Equal(3.019m, document.CurrentAccountUnitAmount);
        Assert.Equal(6_625.67m, document.CurrentAccountRate);

        // A debt carried in has is its own has value, sealed beside it as a receivable.
        Assert.Equal(3.019m, document.CurrentAccountFineValue);
    }
}
