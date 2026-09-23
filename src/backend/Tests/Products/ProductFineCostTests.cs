using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// The product card prints a piece's cost in the has its fiş counts it in, and no has at all for a
/// fixed-cost piece.
/// </summary>
/// <remarks>
/// A silver bracelet and a watch used to have their money cost divided by the gold rate, so the card
/// showed a has altın figure for goods that hold no gold — 45 g of 925 at ₺60 read as 0,386 has while
/// its fiş counts it at 45,000 has gümüş.
/// </remarks>
public class ProductFineCostTests
{
    private static ProductSummaryDto Enriched(ProductSummaryDto dto)
    {
        ProductEnrichment.EnrichFineCost(dto, dto.ProfitMargin ?? 0);
        return dto;
    }

    [Fact]
    public void AGoldPiece_IsCostedInHasAltin()
    {
        var ring = Enriched(
            new()
            {
                PricingMode = PricingMode.GramBased,
                MetalType = MetalType.Gold,
                Purity = Karat.Karat14,
                NetWeight = 2.00m,
                Workmanship = 0.100m,
                ProfitMargin = 30m,
            }
        );

        // 0,585 × 2,00 = 1,170 of it is the gold in the ring; the 0,200 left is its işçilik.
        Assert.Equal(
            new ProductFineCostDto(
                SettlementUnit.PureGoldGram,
                Cost: 1.370m,
                Target: 1.781m,
                Metal: 1.170m,
                Workmanship: 0.200m
            ),
            ring.FineCost
        );
    }

    [Fact]
    public void ASilverPiece_IsCostedInHasGumus_NeverInGold()
    {
        var bracelet = Enriched(
            new()
            {
                PricingMode = PricingMode.GramBased,
                MetalType = MetalType.Silver,
                Purity = Karat.Silver925,
                NetWeight = 45.00m,
                Workmanship = 0.075m,
                ProfitMargin = 10m,
            }
        );

        Assert.Equal(
            new ProductFineCostDto(
                SettlementUnit.PureSilverGram,
                Cost: 45.000m,
                Target: 49.500m,
                Metal: 41.625m,
                Workmanship: 3.375m
            ),
            bracelet.FineCost
        );
    }

    [Fact]
    public void AFixedCostPiece_HasNoHasAtAll()
    {
        var watch = Enriched(
            new()
            {
                PricingMode = PricingMode.FixedCost,
                FixedCost = 100m,
                FixedCostCurrency = DisplayCurrency.EUR,
                ProfitMargin = 100m,
            }
        );

        Assert.Null(watch.FineCost);
    }

    [Fact]
    public void APieceMissingAField_HasNoCost_RatherThanAZeroOne()
    {
        var ring = Enriched(
            new()
            {
                PricingMode = PricingMode.GramBased,
                MetalType = MetalType.Gold,
                Purity = Karat.Karat14,
                NetWeight = 2.00m,
                Workmanship = null,
            }
        );

        Assert.Null(ring.FineCost);
    }
}
