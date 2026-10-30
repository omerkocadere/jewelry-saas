using KuyumSmart.Application.Compliance.Identification;

namespace KuyumSmart.Tests.Compliance;

public class PrivacyNoticeTests
{
    [Fact]
    public void TheNotice_NamesTheTenantAndTheLegalGround()
    {
        var text = PrivacyNotice.Compose(
            new TenantIdentity("Örnek Kuyumculuk", "Kapalıçarşı 1, Fatih/İstanbul", "0212 000 00 00", "a@b.c")
        );

        Assert.Contains("Örnek Kuyumculuk", text);
        Assert.Contains("Kapalıçarşı 1, Fatih/İstanbul", text);
        Assert.Contains("5549", text);
        Assert.Contains("8 yıl", text);
        Assert.Contains("md. 11", text);
        Assert.Contains("açık rızanız alınmaz", text);
        // Every placeholder is filled in: nothing of the interpolation is left in the text.
        Assert.DoesNotContain("{", text);
    }

    [Fact]
    public void TheNotice_SaysTheDocumentsImagesMayBeTaken_WithoutAskingForAWish()
    {
        var text = PrivacyNotice.Compose(new TenantIdentity("Örnek Kuyumculuk", null, null, null));

        // Listed among the data processed, and said where the way of collecting is told. It says "may be taken": the seller
        // decides, the customer is told — nothing in it reads as a consent being asked, which a notice must not.
        Assert.Contains("ön ve arka yüz görüntüsü", text);
        Assert.Contains("görüntüsü de alınabilir", text);
        Assert.DoesNotContain("dilerseniz", text);
    }

    [Fact]
    public void TheVersion_MovedWithTheText() => Assert.Equal("2026-10-13", PrivacyNotice.Version);

    [Fact]
    public void ATenantWithoutAnAddress_SaysSoPlainly()
    {
        var text = PrivacyNotice.Compose(new TenantIdentity("Örnek Kuyumculuk", null, null, null));

        Assert.Contains("adres: mağazadan öğrenilebilir", text);
        Assert.DoesNotContain("Adres: ", text);
    }
}
