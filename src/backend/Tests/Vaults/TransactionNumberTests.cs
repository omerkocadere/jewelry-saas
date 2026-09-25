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
}
