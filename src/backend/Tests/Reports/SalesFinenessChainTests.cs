using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Domain.Products;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// Pins the two fineness ternary chains inside <see cref="GetSalesReportQueryHandler.Measure"/>
/// against the <see cref="Karat"/> enum.
/// </summary>
/// <remarks>
/// The chains hand-mirror <see cref="KaratFineness"/> because <c>GetFineness()</c> is a dictionary
/// lookup EF cannot translate. Adding a karat to the enum and forgetting a chain compiles clean and
/// silently reports <c>0</c> pure metal for those rows — under-reporting every gram total on the
/// sales report, the pulse panel and the category ranking. This is the guard for that.
/// </remarks>
public class SalesFinenessChainTests
{
    /// <summary>Gold chain first, silver second — the order they appear in the projection.</summary>
    private static (Func<Karat?, decimal> Gold, Func<Karat?, decimal> Silver) Chains()
    {
        var chains = FinenessChains.Extract(
            GetSalesReportQueryHandler.Measure(Array.Empty<Product>().AsQueryable()).Expression
        );

        Assert.Equal(2, chains.Count);
        return (chains[0], chains[1]);
    }

    public static TheoryData<Karat> GoldKarats() => [.. KaratFineness.GoldKarats];

    public static TheoryData<Karat> SilverKarats() => [.. KaratFineness.SilverKarats];

    [Theory]
    [MemberData(nameof(GoldKarats))]
    public void GoldChain_ResolvesFineness_ForEveryGoldKarat(Karat purity)
    {
        var (gold, _) = Chains();

        Assert.Equal(purity.GetFineness(), gold(purity));
    }

    [Theory]
    [MemberData(nameof(SilverKarats))]
    public void SilverChain_ResolvesFineness_ForEverySilverPurity(Karat purity)
    {
        var (_, silver) = Chains();

        Assert.Equal(purity.GetFineness(), silver(purity));
    }

    [Theory]
    [MemberData(nameof(SilverKarats))]
    public void GoldChain_ContributesZero_ForSilverPurities(Karat purity)
    {
        var (gold, _) = Chains();

        // A silver row must add nothing to the gold total, even though MetalType already guards it —
        // the chain's own fall-through is the second line of defence.
        Assert.Equal(0m, gold(purity));
    }

    [Theory]
    [MemberData(nameof(GoldKarats))]
    public void SilverChain_ContributesZero_ForGoldKarats(Karat purity)
    {
        var (_, silver) = Chains();

        Assert.Equal(0m, silver(purity));
    }

    [Fact]
    public void BothChains_ContributeZero_WhenPurityIsNull()
    {
        var (gold, silver) = Chains();

        // FixedCost products carry no purity.
        Assert.Equal(0m, gold(null));
        Assert.Equal(0m, silver(null));
    }
}
