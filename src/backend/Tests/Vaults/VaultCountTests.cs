using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Pins how a count sheet settles — the two rules that decide whether counting a drawer corrects it or
/// quietly destroys it.
/// </summary>
public class VaultCountTests
{
    private static readonly ValuableRef Scrap22 = ValuableRef.From(ValuableKind.ScrapGold, null, Karat.Karat22, null);

    private static readonly DateTimeOffset Morning = new(2026, 8, 23, 9, 0, 0, TimeSpan.Zero);

    private static (VaultCount Sheet, VaultCountLine Line) SheetHolding(decimal expected)
    {
        var line = VaultCountLine.Open(Scrap22, expected);
        var sheet = VaultCount.Open(vaultId: 1, Morning, notes: null, [line]);

        return (sheet, line);
    }

    [Fact]
    public void ADifferenceIsMeasuredAgainstTheLiveBalance_NotTheFrozenExpectation()
    {
        // The trap. The sheet opened saying 30 g; a sale settled 10 g out while it was open, so the
        // drawer now holds 20; the seller physically counted 20 and is right. Measuring against the
        // frozen 30 would write −10 and undo the sale — the drawer would end up holding what it held
        // before the customer walked in, and both figures would look perfectly plausible.
        var (sheet, line) = SheetHolding(expected: 30m);
        line.Record(20m);

        Assert.Null(sheet.Settle(line, liveQuantity: 20m));
    }

    [Fact]
    public void AnUncountedLine_SettlesToNothing()
    {
        // Null means "nobody looked", never "none there". A drawer carries thirty asset rows and a
        // seller counts the ten that matter; reading the rest as zero writes off the whole drawer on
        // the strength of what nobody touched.
        var (sheet, line) = SheetHolding(expected: 30m);

        Assert.Null(sheet.Settle(line, liveQuantity: 30m));
        Assert.Null(line.AppliedDifference);
    }

    [Fact]
    public void ALineCountedAsZero_WritesTheRowOff()
    {
        // The other half of the same rule: an explicit zero is a fact the seller asserted, and it has
        // to empty the row. If this ever collapses into "uncounted", a genuinely emptied drawer keeps
        // claiming metal that is not there.
        var (sheet, line) = SheetHolding(expected: 30m);
        line.Record(0m);

        Assert.Equal(-30m, sheet.Settle(line, liveQuantity: 30m));
        Assert.Equal(-30m, line.AppliedDifference);
    }

    [Fact]
    public void ASurplusLine_AdjustsUpFromNothing()
    {
        var (sheet, _) = SheetHolding(expected: 30m);
        var found = sheet.AddSurplusLine(ValuableRef.From(ValuableKind.GoldCoin, null, null, 3));
        found.Record(2m);

        Assert.Equal(2m, sheet.Settle(found, liveQuantity: 0m));
    }

    [Fact]
    public void SettlingALineFromAnotherSheet_Throws()
    {
        var (sheet, _) = SheetHolding(expected: 30m);
        var stranger = VaultCountLine.Open(Scrap22, 5m);

        Assert.Throws<InvalidOperationException>(() => sheet.Settle(stranger, liveQuantity: 0m));
    }

    [Fact]
    public void ASheetClosesOnce()
    {
        var (sheet, _) = SheetHolding(expected: 30m);

        Assert.True(sheet.Close(userId: 4, Morning));

        // Two sellers sharing a drawer both tap "kapat". The second is a 409, not a second set of
        // adjustments — which would double every difference.
        Assert.False(sheet.Close(userId: 5, Morning));
        Assert.Equal(VaultCountStatus.Closed, sheet.Status);
    }

    [Fact]
    public void ACancelledSheetTakesNoMoreFigures()
    {
        var (sheet, _) = SheetHolding(expected: 30m);

        Assert.True(sheet.Cancel(userId: 4, Morning));
        Assert.False(sheet.Close(userId: 4, Morning));
        Assert.Equal(VaultCountStatus.Cancelled, sheet.Status);
    }

    [Fact]
    public void ANegativeCount_IsRefused()
    {
        var (_, line) = SheetHolding(expected: 30m);

        Assert.Throws<ArgumentOutOfRangeException>(() => line.Record(-1m));
    }
}
