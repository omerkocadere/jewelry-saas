using KuyumSmart.Domain.Products;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// Guards the <see cref="Karat"/> fineness table. Every gold karat the trade quotes must resolve
/// to a fineness — a missing entry makes <see cref="KaratExtensions.GetFineness"/> throw at runtime
/// and silently zeroes the pure-gold column in the EF ternary chains that mirror it.
/// </summary>
public class KaratTests
{
    [Fact]
    public void Karat21_ResolvesToHallmarkFineness875()
    {
        // 21 ayar is standard in the Gulf trade and turns up in Turkish scrap (hurda) buying.
        // Hallmark mark is 875‰.
        Assert.Equal(0.875m, Karat.Karat21.GetFineness());
    }

    [Fact]
    public void Karat21_IsGold_SoPurityValidationAcceptsItOnGoldProducts()
    {
        // FrozenSet implements both ISet<T> and IReadOnlySet<T>, so the Assert.Contains overload is
        // ambiguous without a cast.
        Assert.Contains(Karat.Karat21, (IReadOnlySet<Karat>)KaratFineness.GoldKarats);
        Assert.True(Karat.Karat21.IsValidFor(MetalType.Gold));
        Assert.False(Karat.Karat21.IsValidFor(MetalType.Silver));
    }

    [Fact]
    public void Karat21_DisplaysAsKaratWithMark()
    {
        Assert.Equal("21K (875)", Karat.Karat21.GetDisplayString());
        Assert.Equal("21K", Karat.Karat21.ToLabelString());
    }

    [Theory]
    [InlineData(Karat.Karat8)]
    [InlineData(Karat.Karat10)]
    [InlineData(Karat.Karat14)]
    [InlineData(Karat.Karat18)]
    [InlineData(Karat.Karat21)]
    [InlineData(Karat.Karat22)]
    [InlineData(Karat.Karat24)]
    [InlineData(Karat.Silver800)]
    [InlineData(Karat.Silver835)]
    [InlineData(Karat.Silver925)]
    [InlineData(Karat.Silver999)]
    public void EveryDeclaredKarat_HasAFineness(Karat karat)
    {
        // GetFineness throws on an unmapped member. Adding an enum member without a fineness entry
        // is the exact regression this catches.
        Assert.InRange(karat.GetFineness(), 0.001m, 1.000m);
    }

    [Fact]
    public void EveryEnumMember_IsClassifiedAsGoldOrSilver()
    {
        // A karat in neither set fails IsValidFor for BOTH metals, which reads as "no valid purity"
        // on the product form rather than as a missing entry.
        foreach (var karat in Enum.GetValues<Karat>())
        {
            var classified =
                KaratFineness.GoldKarats.Contains(karat) || KaratFineness.SilverKarats.Contains(karat);

            Assert.True(classified, $"{karat} belongs to neither GoldKarats nor SilverKarats.");
        }
    }
}
