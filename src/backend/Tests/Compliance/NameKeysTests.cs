using KuyumSmart.Application.Compliance.FreezeList;

namespace KuyumSmart.Tests.Compliance;

public class NameKeysTests
{
    [Theory]
    [InlineData("Mehmet Yılmaz", "MEHMET YILMAZ")]
    [InlineData("YILMAZ MEHMET", "MEHMET YILMAZ")]
    [InlineData("  mehmet   yilmaz ", "MEHMET YILMAZ")]
    [InlineData("Şükrü Öğüt Çelik", "CELIK OGUT SUKRU")]
    [InlineData("İSMAİL IŞIK", "ISIK ISMAIL")]
    [InlineData("AL-'UYAYRI, ABD", "ABD AL UYAYRI")]
    public void TheKey_FoldsTurkishLetters_CaseAndPunctuation_AndIgnoresWordOrder(string name, string expected) =>
        Assert.Equal(expected, NameKeys.Of(name));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  -  ")]
    public void ANameWithNoLetters_HasAnEmptyKey(string? name) => Assert.Equal(string.Empty, NameKeys.Of(name));
}
