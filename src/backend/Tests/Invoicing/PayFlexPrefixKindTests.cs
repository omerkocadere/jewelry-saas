using KuyumSmart.Infrastructure.Services.Invoicing.PayFlex;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// What a PayFlex prefix numbers, read off the labels PayFlex types it with. It decides which invoices an account can
/// issue at all: PayFlex refuses an invoice numbered from a prefix of the wrong kind, so a prefix is refused when the
/// account is saved rather than when a customer is waiting for the invoice.
/// </summary>
/// <remarks>The kind travels as its name: the enum is internal to Infrastructure, and a test's parameters are public.</remarks>
public class PayFlexPrefixKindTests
{
    private static string KindOf(string? type, string? subType) => PayFlexPrefixKinds.Of(type, subType).ToString();

    [Theory]
    [InlineData("E-Arşiv Ön Eki", "Internet Satış", nameof(PayFlexPrefixKind.InternetEArchive))]
    [InlineData("E-Arşiv Ön Eki", "Normal Satış", nameof(PayFlexPrefixKind.CounterEArchive))]
    [InlineData("E-Fatura Ön Eki", null, nameof(PayFlexPrefixKind.EInvoice))]
    [InlineData("E-Fatura Ön Eki", "", nameof(PayFlexPrefixKind.EInvoice))]
    public void APrefix_IsWhatPayFlexTypesItAs(string? type, string? subType, string kind) => Assert.Equal(kind, KindOf(type, subType));

    [Theory]
    [InlineData("E-ARŞİV ÖN EKİ", "İNTERNET SATIŞ", nameof(PayFlexPrefixKind.InternetEArchive))]
    [InlineData("e-arsiv on eki", "normal satis", nameof(PayFlexPrefixKind.CounterEArchive))]
    [InlineData("E-FATURA ÖN EKİ", null, nameof(PayFlexPrefixKind.EInvoice))]
    public void TheLabels_AreReadWhateverTheirCaseAndLetters(string type, string? subType, string kind) =>
        Assert.Equal(kind, KindOf(type, subType));

    [Fact]
    public void AnEArchivePrefix_IsNeverTakenForAnEInvoiceOne() =>
        // "E-Arşiv Fatura Ön Eki" would carry the word "fatura" too: the archive is asked first.
        Assert.Equal(nameof(PayFlexPrefixKind.CounterEArchive), KindOf("E-Arşiv Fatura Ön Eki", "Normal Satış"));

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "Internet Satış")]
    [InlineData("İrsaliye Ön Eki", null)]
    public void APrefixOfAnotherKind_IsNeither(string? type, string? subType) =>
        Assert.Equal(nameof(PayFlexPrefixKind.Other), KindOf(type, subType));

    /// <summary>
    /// An e-Arşiv prefix numbers counter sales only when PayFlex says "normal": taken as a counter prefix for lacking the
    /// word "internet", it was saved, and every fiş invoice was then refused at send.
    /// </summary>
    [Theory]
    [InlineData("E-Arşiv Ön Eki", null)]
    [InlineData("E-Arşiv Ön Eki", "")]
    [InlineData("E-Arşiv Ön Eki", "İhracat")]
    public void AnEArchivePrefixWithNoKnownSubType_NumbersNeither(string type, string? subType) =>
        Assert.Equal(nameof(PayFlexPrefixKind.Other), KindOf(type, subType));
}
