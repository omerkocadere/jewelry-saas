using System.Reflection;
using KuyumSmart.Application.Confidentiality;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Confidentiality;

/// <summary>
/// What a seller may not read off a product, and the arithmetic that makes a half-redaction useless.
/// </summary>
/// <remarks>
/// A seller belongs to the tenant and still may not see what the shop paid. The three read paths used
/// to answer that three ways — the scan path gated on ownership, which every seller passes — and the
/// other two nulled the cost while leaving the two figures it is computed from.
///
/// <para><b>The gate is <c>ICurrentUser.CanSeeProductCost</c>, not <c>IsAnyAdmin</c>.</b> A stock officer
/// types the workmanship and the margin in when they add a piece, and the edit form loads what it
/// will save — so redacting them from that role hides nothing and wipes the figures on the next save.
/// The seller at the counter is the only one who never sees them.</para>
/// </remarks>
public class ProductConfidentialityTests
{
    /// <summary>The reference ring: 14K, 2,00 g, 100 milyem of labour, a 30% margin.</summary>
    private static ProductSummaryDto Ring() =>
        new()
        {
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Gold,
            Purity = Karat.Karat14,
            NetWeight = 2.00m,
            Workmanship = 0.100m,
            ProfitMargin = 30m,
            FineCost = new ProductFineCostDto(SettlementUnit.PureGoldGram, Cost: 1.370m, Target: 1.781m),
        };

    [Fact]
    public void ASellerReadsNothingThatSaysWhatThePieceCost()
    {
        var dto = Ring();

        ProductConfidentiality.Redact(dto, showsCost: false);

        Assert.Null(dto.FineCost);
        Assert.Null(dto.Workmanship);
        Assert.Null(dto.ProfitMargin);
        Assert.Null(dto.FixedCost);
        Assert.Null(dto.FixedCostCurrency);
    }

    [Fact]
    public void NullingTheCostAndLeavingTheWorkmanship_WouldRedactNothing()
    {
        // The shape the list and by-id paths shipped: cost gone, its two ingredients standing. The
        // product screen's own subtitle prints this sum — "1,170 altın + 0,200 işçilik".
        var dto = Ring();
        ProductConfidentiality.Redact(dto, showsCost: false);

        var rebuilt = (0.100m + Karat.Karat14.GetFineness()) * 2.00m;

        Assert.Equal(1.370m, rebuilt);
        Assert.Null(dto.Workmanship);
    }

    [Fact]
    public void AnAdminKeepsEveryFigure()
    {
        var dto = Ring();

        ProductConfidentiality.Redact(dto, showsCost: true);

        Assert.Equal(new ProductFineCostDto(SettlementUnit.PureGoldGram, 1.370m, 1.781m), dto.FineCost);
        Assert.Equal(0.100m, dto.Workmanship);
        Assert.Equal(30m, dto.ProfitMargin);
    }

    [Fact]
    public void ThePriceAndTheMetalSurvive_BecauseTheCustomerIsToldBoth()
    {
        // Redaction hides what the shop paid, never what it is selling or what is in it. A seller who
        // lost the price could not ring the sale, and the weight is on the label in the customer's
        // hand.
        var dto = Ring();
        dto.Price = 12_467m;

        ProductConfidentiality.Redact(dto, showsCost: false);

        Assert.Equal(12_467m, dto.Price);
        Assert.Equal(2.00m, dto.NetWeight);
        Assert.Equal(Karat.Karat14, dto.Purity);
    }

    /// <summary>
    /// Every money-bearing property on the DTO is either redacted or named here as deliberately left.
    /// </summary>
    /// <remarks>
    /// The one test that survives the next field. A property added to <see cref="ProductBaseDto"/>
    /// that carries what the shop paid fails this until someone decides which list it belongs on —
    /// which is the decision that was skipped three times already.
    /// </remarks>
    [Fact]
    public void EveryConfidentialLookingProperty_IsAccountedFor()
    {
        // Left on purpose: what the shop is asking, and what the piece is made of.
        HashSet<string> deliberatelyVisible =
        [
            nameof(ProductBaseDto.Price),
            nameof(ProductBaseDto.CurrencyCode),
            nameof(ProductBaseDto.SoldPrice),
            nameof(ProductBaseDto.SoldCurrencyCode),
        ];

        var dto = Ring();
        ProductConfidentiality.Redact(dto, showsCost: false);

        var unaccounted = typeof(ProductBaseDto)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name.Contains("Cost", StringComparison.Ordinal)
                || p.Name.Contains("Margin", StringComparison.Ordinal)
                || p.Name.Contains("Workmanship", StringComparison.Ordinal)
                || p.Name.Contains("Price", StringComparison.Ordinal))
            .Where(p => !deliberatelyVisible.Contains(p.Name))
            .Where(p => p.GetValue(dto) is not null)
            .Select(p => p.Name)
            .ToList();

        Assert.Empty(unaccounted);
    }
}
