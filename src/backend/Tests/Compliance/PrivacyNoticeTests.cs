using KuyumSmart.Application.Compliance.Identification;

namespace KuyumSmart.Tests.Compliance;

public class PrivacyNoticeTests
{
    [Fact]
    public void TheNotice_NamesTheShopAndTheLegalGround()
    {
        var text = PrivacyNotice.Compose(
            new ShopIdentity("Örnek Kuyumculuk", "Kapalıçarşı 1, Fatih/İstanbul", "0212 000 00 00", "a@b.c")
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
    public void AShopWithoutAnAddress_SaysSoPlainly()
    {
        var text = PrivacyNotice.Compose(new ShopIdentity("Örnek Kuyumculuk", null, null, null));

        Assert.Contains("adres: mağazadan öğrenilebilir", text);
        Assert.DoesNotContain("Adres: ", text);
    }
}
