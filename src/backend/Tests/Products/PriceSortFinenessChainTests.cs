using KuyumSmart.Application.Products.GetProducts;
using KuyumSmart.Domain.Products;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// Pins the fineness ternary chain inside the price-sort expression of
/// <see cref="GetProductsQueryHandler"/> against the <see cref="Karat"/> enum.
/// </summary>
/// <remarks>
/// <para>This is the second hand-written mirror of <see cref="KaratFineness"/> (the first lives in
/// the sales report). A karat missing here does not zero the price — it falls through to the
/// chain's last branch, <c>Silver999Fineness</c>, so a 21K bracelet would sort as if it were
/// 999‰ silver. Wrong order, no error, nothing in the logs.</para>
///
/// <para>Unlike the report chain, this one ends in a real fineness rather than <c>0m</c>: every row
/// reaching it is already known to be GramBased with a purity. That makes the failure mode quieter,
/// which is exactly why it needs a guard.</para>
/// </remarks>
public class PriceSortFinenessChainTests
{
    private static Func<Karat?, decimal> Chain()
    {
        // Rates are irrelevant to the fineness branch; any non-zero values will do.
        var chains = FinenessChains.Extract(
            GetProductsQueryHandler.PriceSortExpression(1m, 1m, 1m, 1m, 1m)
        );

        return Assert.Single(chains);
    }

    public static TheoryData<Karat> AllPurities() => [.. Enum.GetValues<Karat>()];

    [Theory]
    [MemberData(nameof(AllPurities))]
    public void PriceSortChain_ResolvesFineness_ForEveryDeclaredPurity(Karat purity)
    {
        Assert.Equal(purity.GetFineness(), Chain()(purity));
    }
}
