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
}
