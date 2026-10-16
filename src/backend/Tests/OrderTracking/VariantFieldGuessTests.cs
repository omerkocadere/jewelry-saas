using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>The first guess for a variant type the catalogue meets — checked against the twelve of the first shop's store.</summary>
public class VariantFieldGuessTests
{
    [Theory]
    [InlineData("Zincir Uzunluğu", LineField.Size)]
    [InlineData("Yüzük Ölçüsü ( Kuyumcu Ölçüsü İle Çalışıyoruz )", LineField.Size)]
    [InlineData("Zincir Çeşidi", LineField.ChainType)]
    [InlineData("Figür Çeşitleri", LineField.Figure)]
    [InlineData("Figür Seçenekleri", LineField.Figure)]
    [InlineData("1. CHARM", LineField.Figure)]
    [InlineData("2. CHARM", LineField.Figure)]
    [InlineData("HARF TÜRÜ", LineField.StoneStyle)]
    [InlineData("Harf", LineField.Personalization)]
    [InlineData("Kaplama Seçeneği", LineField.Plating)]
    [InlineData("Kaplama tercihi", LineField.Plating)]
    [InlineData("Tasarım Şablonu", LineField.DesignTemplate)]
    [InlineData("Hediye Kutusu", LineField.Ignored)]
    public void ElistarsVariantTypes_AreFiledWhereTheSheetHasThem(string variantType, LineField field) =>
        Assert.Equal(field, VariantFieldGuess.For(variantType));
}
