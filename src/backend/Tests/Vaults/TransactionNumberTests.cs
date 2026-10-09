using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// The "Hareket No" a drawer's history prints beside each transaction.
/// </summary>
/// <remarks>
/// A fiş is read back by the number printed on the paper in the customer's hand; everything else has
/// no paper, so it gets a fixed letter and its own id. No numbering entity stands behind any of it.
/// </remarks>
public class TransactionNumberTests
{
    [Fact]
    public void AFis_IsNumberedByTheNumberPrintedOnIt()
    {
        Assert.Equal("2026-00418", TransactionNumber.For(VaultSourceKind.SaleDocument, 418, "2026-00418"));
    }

    [Theory]
    [InlineData(VaultSourceKind.VaultTransfer, 12, "T12")]
    [InlineData(VaultSourceKind.VaultCount, 7, "S7")]
    [InlineData(VaultSourceKind.CurrentAccountEntry, 305, "C305")]
    [InlineData(VaultSourceKind.Manual, 9001, "M9001")]
    public void EverythingElse_IsALetterAndItsOwnId(VaultSourceKind kind, int id, string expected)
    {
        Assert.Equal(expected, TransactionNumber.For(kind, id, documentNo: null));
    }

    [Fact]
    public void OnlyAFis_ReadsTheDocumentNumber()
    {
        // A transfer handed a document number by mistake is still a transfer.
        Assert.Equal("T12", TransactionNumber.For(VaultSourceKind.VaultTransfer, 12, "2026-00418"));
    }

    [Fact]
    public void EverySourceKind_HasANumber()
    {
        // Total on purpose: a counted drawer writes no movement today, but a kind the switch forgets would
        // throw on the one screen that lists them all.
        Assert.All(
            Enum.GetValues<VaultSourceKind>(),
            kind => Assert.False(string.IsNullOrWhiteSpace(TransactionNumber.For(kind, 1, "2026-00001")))
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void AFisWithoutItsNumber_IsRefused(string? documentNo)
    {
        // A letter would be a number no paper carries; the caller has the document or it has a bug.
        Assert.ThrowsAny<ArgumentException>(() => TransactionNumber.For(VaultSourceKind.SaleDocument, 418, documentNo));
    }

    [Fact]
    public void EveryKindButAFis_IsReadBackIntoItself()
    {
        // The letters are read off `For`, so a kind added tomorrow is read back without anyone listing
        // its letter a second time — and this fails if one ever stops being.
        var kinds = Enum.GetValues<VaultSourceKind>().Where(kind => kind != VaultSourceKind.SaleDocument).ToList();

        Assert.NotEmpty(kinds);
        Assert.All(
            kinds,
            kind =>
            {
                var number = TransactionNumber.For(kind, 42, documentNo: null);

                Assert.True(TransactionNumber.TryReadSource(number, out var readKind, out var readId), number);
                Assert.Equal(kind, readKind);
                Assert.Equal(42, readId);
            }
        );
    }

    [Theory]
    [InlineData("T14", VaultSourceKind.VaultTransfer, 14)]
    [InlineData("A21", VaultSourceKind.StockPurchase, 21)]
    [InlineData("M199", VaultSourceKind.Manual, 199)]
    [InlineData("E3", VaultSourceKind.Product, 3)]
    // Typed from a slip or over the phone: any case, any stray space.
    [InlineData("t14", VaultSourceKind.VaultTransfer, 14)]
    [InlineData("  m199 ", VaultSourceKind.Manual, 199)]
    public void ANumberAsPrinted_IsReadBack(string typed, VaultSourceKind kind, int id)
    {
        Assert.True(TransactionNumber.TryReadSource(typed, out var readKind, out var readId));
        Assert.Equal(kind, readKind);
        Assert.Equal(id, readId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("T")] // a letter alone is no number
    [InlineData("X5")] // no kind leads with it
    [InlineData("T0")] // no row has id 0
    [InlineData("T-1")]
    [InlineData("T1x")] // a tail is not part of any number
    [InlineData("T 14")]
    [InlineData("T99999999999")] // too large to be an id: names nothing, and is not an error
    [InlineData("2026-00418")] // a fiş's number is not a letter and an id
    [InlineData("14")]
    public void Anything_ThatIsNotALetterAndAnId_IsNotAnIdentity(string? typed)
    {
        Assert.False(TransactionNumber.TryReadSource(typed, out _, out _));
    }
}
