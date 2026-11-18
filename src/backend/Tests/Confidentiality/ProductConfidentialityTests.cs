using System.Reflection;
using KuyumSmart.Application.Assets.Common;
using KuyumSmart.Application.Confidentiality;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Confidentiality;

/// <summary>
/// What a seller may not read off a product, and the arithmetic that makes a half-redaction useless.
/// </summary>
/// <remarks>
/// A seller belongs to the tenant and still may not see what the tenant paid. The three read paths used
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
    /// <summary>
    /// The reference ring: 14K, 2,00 g, 100 milyem of labour, a 30% margin — sold, at a has of its own.
    /// </summary>
    /// <remarks>
    /// <b>Every member of <see cref="ProductBaseDto"/> carries something</b>, so a withheld one is
    /// visibly gone rather than indistinguishable from a field nobody filled in — the promise
    /// <see cref="ASeller_ReadsExactlyTheAllowedFieldsOnACard"/> rests on, and the same one
    /// <c>EarningsConfidentialityTests</c>'s fixture makes. That includes the fields no real row holds
    /// together, such as a fixed cost on a gram-based piece.
    /// </remarks>
    private static ProductSummaryDto Ring() =>
        new()
        {
            Id = 7,
            Code = "YUZ-0001",
            ProductName = "Tektaş Yüzük",
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Gold,
            Purity = Karat.Karat14,
            GrossWeight = 2.10m,
            NetWeight = 2.00m,
            Workmanship = 0.100m,
            ProfitMargin = 30m,
            FixedCost = 45_000m,
            FixedCostCurrency = DisplayCurrency.EUR,
            CategoryId = 3,
            CategoryCode = "YUZ",
            CategoryName = "Yüzük",
            State = ProductState.Sold,
            IsPublic = true,
            Price = 12_467m,
            CurrencyCode = DisplayCurrency.TRY,
            FineCost = new ProductFineCostDto(
                SettlementUnit.PureGoldGram,
                Cost: 1.370m,
                Target: 1.781m,
                Metal: 1.170m,
                Workmanship: 0.200m
            ),
            ShortCode = "ab12c",
            CustomBarcode = "9781234567897",
            StoreId = 3,
            StoreName = "Avcılar",
            TenantName = "Goldman",
            SoldPrice = 12_000m,
            SoldFineValue = 1.370m,
            SoldCurrencyCode = DisplayCurrency.TRY,
            SoldAt = new DateTimeOffset(2026, 9, 15, 10, 0, 0, TimeSpan.Zero),
            SoldByUserId = 4,
            SoldByUserFullName = "Ayşe Yılmaz",
            SoldByUserIsDeleted = true,
            MeasurementValue = 17m,
            CategoryMeasurementType = CategoryMeasurementType.Size,
            CategoryMeasurementMin = 8m,
            CategoryMeasurementMax = 30m,
        };

    [Fact]
    public void ASellerReadsNothingThatSaysWhatThePieceCost()
    {
        var dto = Ring();

        ProductConfidentiality.Redact(dto, showsCost: false);

        Assert.Null(dto.FineCost);
        Assert.Null(dto.SoldFineValue);
        Assert.Null(dto.Workmanship);
        Assert.Null(dto.ProfitMargin);
        Assert.Null(dto.FixedCost);
        Assert.Null(dto.FixedCostCurrency);
    }

    [Fact]
    public void TheHasASaleSealed_IsTheCostAndGoesWithIt()
    {
        // It is called a has and it is a cost: (işçilik + milyem) × net gram. The weight and the
        // hallmark stay visible — they are on the label in the customer's hand — so leaving this would
        // hand back the işçilik by one division, on every piece the seller has ever rung up.
        var dto = Ring();

        ProductConfidentiality.Redact(dto, showsCost: false);

        Assert.Null(dto.SoldFineValue);
        Assert.Equal(2.00m, dto.NetWeight);
        Assert.Equal(Karat.Karat14, dto.Purity);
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

        Assert.Equal(new ProductFineCostDto(SettlementUnit.PureGoldGram, 1.370m, 1.781m, 1.170m, 0.200m), dto.FineCost);
        Assert.Equal(1.370m, dto.SoldFineValue);
        Assert.Equal(0.100m, dto.Workmanship);
        Assert.Equal(30m, dto.ProfitMargin);
    }

    [Fact]
    public void ThePriceAndTheMetalSurvive_BecauseTheCustomerIsToldBoth()
    {
        // Redaction hides what the tenant paid, never what it is selling or what is in it. A seller who
        // lost the price could not ring the sale, and the weight is on the label in the customer's
        // hand.
        var dto = Ring();
        dto.Price = 12_467m;

        ProductConfidentiality.Redact(dto, showsCost: false);

        Assert.Equal(12_467m, dto.Price);
        Assert.Equal(2.00m, dto.NetWeight);
        Assert.Equal(Karat.Karat14, dto.Purity);
    }

    /// <summary>What a seller reads off a product card, by name. Everything else on it is withheld.</summary>
    /// <remarks>
    /// <para><b>An allow-list, not a list of suspicious names.</b> This used to match on "Cost",
    /// "Margin", "Workmanship" and "Price", which let a cost through by being called something else —
    /// and that is exactly how the next one arrived: <see cref="ProductBaseDto.SoldFineValue"/> is a
    /// has. A member added to the card is now either named here, because somebody decided a seller may
    /// read it, or withheld; one that is neither fails until somebody decides.</para>
    ///
    /// <para>The same shape <see cref="VisibleOnAssets"/> uses, for the same reason, and it reaches the
    /// base rather than a leaf: <c>ProductSummaryDto</c>'s own members are the audit stamps and the
    /// image, which carry no money.</para>
    /// </remarks>
    public static TheoryData<string[]> VisibleOnACard() =>
        new()
        {
            new[]
            {
                // Identity and what the piece is — the label in the customer's hand says all of it.
                nameof(ProductBaseDto.Id),
                nameof(ProductBaseDto.Code),
                nameof(ProductBaseDto.ProductName),
                nameof(ProductBaseDto.PricingMode),
                nameof(ProductBaseDto.MetalType),
                nameof(ProductBaseDto.Purity),
                nameof(ProductBaseDto.GrossWeight),
                nameof(ProductBaseDto.NetWeight),
                nameof(ProductBaseDto.MeasurementValue),
                nameof(ProductBaseDto.CategoryMeasurementType),
                nameof(ProductBaseDto.CategoryMeasurementMin),
                nameof(ProductBaseDto.CategoryMeasurementMax),
                nameof(ProductBaseDto.ShortCode),
                nameof(ProductBaseDto.CustomBarcode),
                // Where it lives and who owns it — the tenant's own facts, which ownership decides.
                nameof(ProductBaseDto.CategoryId),
                nameof(ProductBaseDto.CategoryCode),
                nameof(ProductBaseDto.CategoryName),
                nameof(ProductBaseDto.StoreId),
                nameof(ProductBaseDto.StoreName),
                nameof(ProductBaseDto.TenantName),
                nameof(ProductBaseDto.State),
                nameof(ProductBaseDto.IsPublic),
                // What the tenant is asking. A seller who lost this could not ring the sale.
                nameof(ProductBaseDto.Price),
                nameof(ProductBaseDto.CurrencyCode),
                // What it went out for, and who rang it. The seller was standing there.
                nameof(ProductBaseDto.SoldPrice),
                nameof(ProductBaseDto.SoldCurrencyCode),
                nameof(ProductBaseDto.SoldAt),
                nameof(ProductBaseDto.SoldByUserId),
                nameof(ProductBaseDto.SoldByUserFullName),
                nameof(ProductBaseDto.SoldByUserIsDeleted),
            },
        };

    [Theory]
    [MemberData(nameof(VisibleOnACard))]
    public void ASeller_ReadsExactlyTheAllowedFieldsOnACard(string[] visible)
    {
        var properties = typeof(ProductBaseDto).GetProperties(BindingFlags.Public | BindingFlags.Instance);

        // The list names real members — a rename cannot leave a stale entry quietly allowing nothing.
        Assert.Empty(visible.Except(properties.Select(p => p.Name)));

        var original = Ring();
        var redacted = Ring();
        ProductConfidentiality.Redact(redacted, showsCost: false);

        // The fixture's own promise: every member says something, so a withheld one is visibly gone.
        Assert.All(properties, p => Assert.True(Says(p.GetValue(original)), $"ProductBaseDto.{p.Name} was left empty"));

        foreach (var property in properties)
        {
            var after = property.GetValue(redacted);

            if (visible.Contains(property.Name))
                Assert.True(Says(after), $"ProductBaseDto.{property.Name} was withheld from a seller");
            else
                Assert.False(Says(after), $"ProductBaseDto.{property.Name} reaches a seller");
        }
    }

    // ── Varlıklarım ───────────────────────────────────────────────────────────

    /// <summary>The fixture tenant: one drawer holding hurda and lira, one shelf of 14K, three watches.</summary>
    /// <remarks>
    /// Every member of all three shapes carries something, so a withheld one is visibly gone rather than
    /// indistinguishable from a field nobody filled in — the same promise
    /// <c>EarningsConfidentialityTests</c>'s fixture makes.
    /// </remarks>
    private static AssetsDto Tenant() =>
        new(
            StoreId: 3,
            FineGoldGrams: 86.820m,
            FineSilverGrams: 209.000m,
            Vault: new VaultAssetsDto(
                FineGoldGrams: 18.320m,
                FineSilverGrams: 0m,
                IsFineGoldComplete: true,
                IsFineSilverComplete: true,
                Cash: [new CashBalanceDto(SettlementUnit.TRY, 120_000m, FineGoldGrams: 34.286m)],
                Rows:
                [
                    new VaultAssetRowDto(
                        ValuableRefDto.From(ValuableRef.Gold(Karat.Karat22)),
                        Quantity: 20m,
                        FineMetal.Gold,
                        FineGrams: 18.320m
                    ),
                ],
                InTransit:
                [
                    new VaultAssetRowDto(
                        ValuableRefDto.From(ValuableRef.Gold(Karat.Karat14)),
                        Quantity: 5m,
                        FineMetal.Gold,
                        FineGrams: 2.925m
                    ),
                ],
                InTransitCash: []
            ),
            Bank: [new BankBalanceDto(11, "Garanti TL", SettlementUnit.TRY, 500_000m, FineGoldGrams: 142.857m)],
            MoneyInGold: new MoneyInGoldDto(
                FineGoldGrams: 177.143m,
                VaultFineGoldGrams: 34.286m,
                BankFineGoldGrams: 142.857m,
                IsComplete: true,
                Rates:
                [
                    new PureGoldRateQuoteDto(
                        DisplayCurrency.TRY,
                        3_500m,
                        DateTimeOffset.UnixEpoch,
                        PureGoldRateSource.Feed
                    ),
                ]
            ),
            Shelf: new ShelfAssetsDto(
                FineCostGoldGrams: 68.500m,
                FineCostSilverGrams: 209.000m,
                Rows:
                [
                    new ShelfAssetRowDto(
                        MetalType.Gold,
                        Karat.Karat14,
                        ProductCount: 40,
                        NetWeightGrams: 100m,
                        FineCostGrams: 68.500m
                    ),
                ],
                Fixed: new FixedCostStockDto(3, [new StockCostDto(DisplayCurrency.TRY, 45_000m)]),
                IncompleteProductCount: 2
            )
        );

    [Fact]
    public void ASeller_ReadsNoHasOnTheShelfAndNoneOnTheTotalThatContainsIt()
    {
        var assets = ProductConfidentiality.Redact(Tenant(), showsCost: false);

        // The shelf's has spends each piece's işçilik, which is what the piece cost.
        Assert.Null(assets.Shelf.FineCostGoldGrams);
        Assert.Null(assets.Shelf.FineCostSilverGrams);
        Assert.All(
            assets.Shelf.Rows,
            row =>
            {
                Assert.Null(row.FineCostGrams);
            }
        );

        // And the headline with it: it is the drawers plus the shelves, and the drawers stay visible —
        // so leaving it would hand the hidden half back as one subtraction.
        Assert.Null(assets.FineGoldGrams);
        Assert.Null(assets.FineSilverGrams);

        // What a watch cost is a cost outright.
        Assert.Empty(assets.Shelf.Fixed.Cost);
    }

    [Fact]
    public void ASeller_StillReadsEverythingTheTenantHolds()
    {
        var assets = ProductConfidentiality.Redact(Tenant(), showsCost: false);

        // The drawers are whole: hurda, sarrafiye, külçe and cash carry no labour, so there is no cost
        // in them to withhold — spec §1.6, and the reason the Kasa screen shows has to every role.
        Assert.Equal(18.320m, assets.Vault.FineGoldGrams);
        Assert.Equal(18.320m, Assert.Single(assets.Vault.Rows).FineGrams);
        Assert.Equal(2.925m, Assert.Single(assets.Vault.InTransit).FineGrams);
        Assert.Equal(120_000m, Assert.Single(assets.Vault.Cash).Amount);

        // Money in has is money at a rate — no labour in it, so nothing to withhold.
        Assert.Equal(34.286m, Assert.Single(assets.Vault.Cash).FineGoldGrams);
        Assert.Equal(177.143m, assets.MoneyInGold.FineGoldGrams);

        // The shelf keeps what the tenant is holding — how many pieces, at which hallmark, weighing what —
        // and none of it is a way back to a piece's işçilik, which varies piece by piece.
        var row = Assert.Single(assets.Shelf.Rows);
        Assert.Equal(40, row.ProductCount);
        Assert.Equal(100m, row.NetWeightGrams);
        Assert.Equal(Karat.Karat14, row.Purity);
        Assert.Equal(3, assets.Shelf.Fixed.ProductCount);
        Assert.Equal(2, assets.Shelf.IncompleteProductCount);
    }

    [Fact]
    public void AnAdminReadsTheWholeTenant_Unchanged()
    {
        var original = Tenant();

        Assert.Same(original, ProductConfidentiality.Redact(original, showsCost: true));
    }

    /// <summary>
    /// What a seller reads off the Varlıklarım contract, by name. Everything else on it is withheld.
    /// </summary>
    /// <remarks>
    /// <b>An allow-list, not a list of suspicious names</b>, for the reason
    /// <c>EarningsConfidentialityTests</c> gives: a member added to any of these shapes is either named
    /// here — somebody decided a seller may read it — or withheld, and one that is neither fails until
    /// somebody decides. Matching on names like "Cost" would let a figure through by being called
    /// something else, which is exactly how this figure arrived: it is called a has.
    /// </remarks>
    public static TheoryData<Type, string[]> VisibleOnAssets() =>
        new()
        {
            {
                typeof(AssetsDto),
                [
                    // Which branch the screen is showing. A seller's own, always.
                    nameof(AssetsDto.StoreId),
                    // Physical metal and money — see ASeller_StillReadsEverythingTheTenantHolds.
                    nameof(AssetsDto.Vault),
                    // Empty for anyone with a store; an account stands in no branch.
                    nameof(AssetsDto.Bank),
                    // Money at today's rate. Money carries no labour, so its has is no cost.
                    nameof(AssetsDto.MoneyInGold),
                    nameof(AssetsDto.Shelf),
                ]
            },
            {
                typeof(ShelfAssetsDto),
                [
                    nameof(ShelfAssetsDto.Rows),
                    nameof(ShelfAssetsDto.Fixed),
                    nameof(ShelfAssetsDto.IncompleteProductCount),
                ]
            },
            {
                typeof(ShelfAssetRowDto),
                [
                    nameof(ShelfAssetRowDto.Metal),
                    nameof(ShelfAssetRowDto.Purity),
                    nameof(ShelfAssetRowDto.ProductCount),
                    // The scale reading. Physics, and no divisor recovers a per-piece işçilik from it.
                    nameof(ShelfAssetRowDto.NetWeightGrams),
                ]
            },
            {
                typeof(FixedCostStockDto),
                // How many watches, never what they cost.
                [nameof(FixedCostStockDto.ProductCount)]
            },
        };

    [Theory]
    [MemberData(nameof(VisibleOnAssets))]
    public void ASeller_ReadsExactlyTheAllowedFieldsOnAssets(Type type, string[] visible)
    {
        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);

        // The list names real members — a rename cannot leave a stale entry quietly allowing nothing.
        Assert.Empty(visible.Except(properties.Select(p => p.Name)));

        var original = Find(type, Tenant());
        var redacted = Find(type, ProductConfidentiality.Redact(Tenant(), showsCost: false));

        // The fixture's own promise: every member says something, so a withheld one is visibly gone.
        Assert.All(properties, p => Assert.True(Says(p.GetValue(original)), $"{type.Name}.{p.Name} was left empty"));

        foreach (var property in properties)
        {
            var after = property.GetValue(redacted);

            if (visible.Contains(property.Name))
                Assert.True(Says(after), $"{type.Name}.{property.Name} was withheld from a seller");
            else
                Assert.False(Says(after), $"{type.Name}.{property.Name} reaches a seller");
        }
    }

    /// <summary>The instance of <paramref name="type"/> inside <paramref name="assets"/>.</summary>
    private static object Find(Type type, AssetsDto assets)
    {
        if (type == typeof(AssetsDto))
            return assets;

        if (type == typeof(ShelfAssetsDto))
            return assets.Shelf;

        if (type == typeof(ShelfAssetRowDto))
            return assets.Shelf.Rows[0];

        if (type == typeof(FixedCostStockDto))
            return assets.Shelf.Fixed;

        throw new ArgumentOutOfRangeException(nameof(type), type, "No fixture reaches this shape.");
    }

    /// <summary>Whether a value carries information — null, an empty list and a nought all do not.</summary>
    /// <remarks>
    /// A withheld figure and a withheld list arrive differently (<c>null</c> and <c>[]</c>), so one test
    /// cannot ask "is it null"; and a nought would be a figure no tenant with stock is ever at, stated as
    /// though it were true.
    /// </remarks>
    private static bool Says(object? value) =>
        value switch
        {
            null => false,
            System.Collections.ICollection list => list.Count > 0,
            decimal number => number != 0m,
            int number => number != 0,
            _ => true,
        };
}
