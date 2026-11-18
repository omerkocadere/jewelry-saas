using FluentValidation.TestHelper;
using KuyumSmart.Application.StockPurchases.RecordStockPurchase;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.StockPurchases;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.StockPurchases;

/// <summary>
/// A delivery of finished jewellery is made at an alloyed hallmark. 24 ayar is gram altın, which the tenant
/// buys another way and holds as gold — there is no 24-ayar piece to label out of a delivery.
/// </summary>
public class StockPurchaseKaratTests
{
    private static RecordStockPurchaseCommand Purchase(Karat purity) =>
        new(
            CounterpartyId: 1,
            VaultId: 1,
            Lines:
            [
                new StockPurchaseLineInput(purity, 10m, 150m, SettlementUnit.TRY, PieceCount: null, Description: null),
            ],
            OccurredAt: null,
            Notes: null
        );

    private static TestValidationResult<RecordStockPurchaseCommand> Validate(Karat purity) =>
        new RecordStockPurchaseCommandValidator(new FakeLocalizer(), TimeProvider.System).TestValidate(
            Purchase(purity)
        );

    [Theory]
    [InlineData(Karat.Karat22)]
    [InlineData(Karat.Karat14)]
    [InlineData(Karat.Karat8)]
    public void AnAlloyedHallmark_IsAccepted(Karat purity)
    {
        Validate(purity).ShouldNotHaveValidationErrorFor("Lines[0].Purity");
    }

    [Theory]
    [InlineData(Karat.Karat24)]
    [InlineData(Karat.Silver925)]
    public void GramGoldAndSilver_AreRefusedOnTheLinesPurityField(Karat purity)
    {
        Validate(purity)
            .ShouldHaveValidationErrorFor("Lines[0].Purity")
            .WithErrorMessage("StockPurchase.Purity.NotJewelry");
    }

    [Fact]
    public void TheDomainRefusesGramGold_WhateverTheValidatorSaid()
    {
        Assert.Throws<ArgumentException>(() =>
            StockPurchaseLine.Create(KaratFineness.GramGoldKarat, 10m, 150m, SettlementUnit.TRY)
        );
    }
}
