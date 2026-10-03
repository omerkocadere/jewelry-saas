using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Sales.Invoicing;

/// <summary>
/// Which fişler can be invoiced. A fiş has no type — sale, purchase and exchange are one shape — so "is this a sale" is
/// read off what crossed the counter: goods went out, and nothing but money came in.
/// </summary>
public class SaleInvoiceRulesTests
{
    /// <summary>A barcoded piece: the line names no valuable.</summary>
    private static readonly ValuableKind? Piece = null;

    /// <summary>A ring sold to a customer for lira — the plain sale every other case departs from.</summary>
    private static SaleInvoiceFacts ASale(
        SaleDocumentStatus status = SaleDocumentStatus.Completed,
        bool hasCustomer = true,
        DisplayCurrency currency = DisplayCurrency.TRY,
        ValuableKind?[]? items = null,
        ValuableKind[]? tenders = null
    ) => new(status, hasCustomer, currency, items ?? [Piece], tenders ?? [ValuableKind.Cash]);

    [Fact]
    public void APlainSale_IsInvoiced() => Assert.Null(SaleInvoiceRules.Refusal(ASale()));

    [Theory]
    [InlineData(ValuableKind.GoldCoin)]
    [InlineData(ValuableKind.GoldBar)]
    [InlineData(ValuableKind.SilverBar)]
    [InlineData(ValuableKind.ScrapGold)]
    public void WhatIsSoldOutOfTheDrawer_IsASaleToo(ValuableKind sold) =>
        Assert.Null(SaleInvoiceRules.Refusal(ASale(items: [sold])));

    [Fact]
    public void ASaleOnAccount_IsASale() =>
        // Veresiye: nothing was handed over at all. What is owed is not what was sold.
        Assert.Null(SaleInvoiceRules.Refusal(ASale(tenders: [])));

    [Fact]
    public void ChangeHandedBack_DoesNotStopASale() =>
        // Money leaving the drawer is an item line, and a sale with change given is still a sale.
        Assert.Null(SaleInvoiceRules.Refusal(ASale(items: [Piece, ValuableKind.Cash])));

    [Fact]
    public void ACancelledFis_IsNotInvoiced() =>
        Assert.Equal(
            InvoicingErrors.SaleCancelled,
            SaleInvoiceRules.Refusal(ASale(status: SaleDocumentStatus.Cancelled))
        );

    [Fact]
    public void AFisWithNoCustomer_IsNotInvoiced() =>
        Assert.Equal(InvoicingErrors.SaleCustomerRequired, SaleInvoiceRules.Refusal(ASale(hasCustomer: false)));

    [Theory]
    [InlineData(DisplayCurrency.USD, "USD")]
    [InlineData(DisplayCurrency.EUR, "EUR")]
    public void AFisInAnotherCurrency_IsNotInvoiced(DisplayCurrency currency, string code)
    {
        var refusal = SaleInvoiceRules.Refusal(ASale(currency: currency));

        Assert.Equal(InvoicingErrors.UnsupportedCurrency(code).Code, refusal!.Code);
        Assert.Equal([code], refusal.MessageArgs);
    }

    [Theory]
    [InlineData(ValuableKind.ScrapGold)]
    [InlineData(ValuableKind.GoldCoin)]
    [InlineData(ValuableKind.GoldBar)]
    [InlineData(ValuableKind.SilverBar)]
    public void AFisThatTookGoodsIn_IsNotAPlainSale(ValuableKind handedOver)
    {
        // An exchange — a ring against the customer's hurda and some cash — and a purchase alike.
        Assert.Equal(
            InvoicingErrors.SaleNotASale,
            SaleInvoiceRules.Refusal(ASale(tenders: [ValuableKind.Cash, handedOver]))
        );
        Assert.Equal(
            InvoicingErrors.SaleNotASale,
            SaleInvoiceRules.Refusal(ASale(items: [ValuableKind.Cash], tenders: [handedOver]))
        );
    }

    [Fact]
    public void AFisOfNothingButMoney_SoldNothing() =>
        // Dollars changed for lira: money both ways.
        Assert.Equal(InvoicingErrors.SaleNothingSold, SaleInvoiceRules.Refusal(ASale(items: [ValuableKind.Cash])));

    [Fact]
    public void TheFirstReason_IsTheOneGiven()
    {
        var everythingWrong = ASale(
            SaleDocumentStatus.Cancelled,
            hasCustomer: false,
            DisplayCurrency.USD,
            [ValuableKind.Cash],
            [ValuableKind.ScrapGold]
        );

        Assert.Equal(InvoicingErrors.SaleCancelled, SaleInvoiceRules.Refusal(everythingWrong));
        Assert.Equal(
            InvoicingErrors.SaleCustomerRequired,
            SaleInvoiceRules.Refusal(everythingWrong with { Status = SaleDocumentStatus.Completed })
        );
    }
}
