using KuyumSmart.Application.Invoicing.Common;

namespace KuyumSmart.Tests.Invoicing;

public class PayFlexCodesTests
{
    [Theory]
    [InlineData("Kontrol başarısız. Gönderici Etiketi hatalı girilmiştir.")]
    [InlineData("KONTROL BAŞARISIZ. GÖNDERİCİ ETİKETİ HATALI GİRİLMİŞTİR.")]
    public void A1050ThatBlamesTheSenderUnit_IsTheAccountsFault(string reason)
    {
        var code = PayFlexCodes.OfRefusal("1050", reason);

        Assert.Equal(PayFlexCodes.SenderUnitRefused, code);
        Assert.Contains(code!, PayFlexCodes.AccountFault);
    }

    [Fact]
    public void A1050ThatBlamesTheInvoice_KeepsPayFlexsCode_AndIsTheSalesFault()
    {
        // Same code, the invoice's fault: the 0 % gold line sent without its exemption reason (PAYFLEX-EINVOICE-NOTES §9.0).
        var code = PayFlexCodes.OfRefusal("1050", "Kontrol başarısız. vergi muafiyeti girilmelidir.");

        Assert.Equal("1050", code);
        Assert.DoesNotContain(code!, PayFlexCodes.AccountFault);
    }

    [Theory]
    [InlineData("1375", "Girdiğiniz bilgiler hatalıdır.")]
    [InlineData("1388", "Belge ön eki bulunamadı.")]
    [InlineData(null, "Gönderici Etiketi hatalı girilmiştir.")]
    [InlineData("1050", null)]
    public void AnyOtherRefusal_KeepsPayFlexsCodeAsItCame(string? code, string? reason) =>
        Assert.Equal(code, PayFlexCodes.OfRefusal(code, reason));

    [Fact]
    public void AnEnvelopeTheSenderUnitMayNotSend_IsTheAccountsFault() =>
        Assert.Contains(PayFlexCodes.SenderPermissionMissing, PayFlexCodes.AccountFault);

    [Fact]
    public void AnEnvelopeState_IsFiledUnderOurMark_AndShownAsItsNumber()
    {
        Assert.Equal(PayFlexCodes.SenderPermissionMissing, PayFlexCodes.OfEnvelope(26));
        Assert.Equal("26", PayFlexCodes.AsGiven(PayFlexCodes.OfEnvelope(26)));
    }

    [Theory]
    [InlineData(PayFlexCodes.SenderUnitRefused, "1050")]
    [InlineData("1375", "1375")]
    [InlineData("E", "E")]
    public void ACode_IsShownAsPayFlexGaveIt(string filed, string shown) =>
        Assert.Equal(shown, PayFlexCodes.AsGiven(filed));

    [Theory]
    [InlineData("1375", "Invoicing.PayFlex.CredentialsRejected")]
    [InlineData(PayFlexCodes.SenderUnitRefused, "Invoicing.PayFlex.SenderUnitRejected")]
    [InlineData(PayFlexCodes.SenderPermissionMissing, "Invoicing.PayFlex.SenderUnitRejected")]
    [InlineData(PayFlexCodes.UnknownPrefix, "Invoicing.PayFlex.UnknownPrefix")]
    [InlineData("1050", "Invoicing.PayFlex.Rejected")]
    public void ARefusal_SaysWhoseFaultItIs(string code, string error) =>
        Assert.Equal(error, PayFlexCodes.ErrorOf(code, "-", "defaultea", "ARI").Code);

    [Fact]
    public void ARefusalInPayFlexsWords_NeverCarriesTheBuyersIdentityNumber()
    {
        var error = PayFlexCodes.ErrorOf("1050", "Alıcı 12345678901 için vergi muafiyeti girilmelidir.", "defaultea", "ARI");

        Assert.Equal("Invoicing.PayFlex.Rejected", error.Code);
        Assert.DoesNotContain("12345678901", (string)error.MessageArgs!.Single());
    }
}
