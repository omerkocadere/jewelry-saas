using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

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
        bool hasCounterparty = true,
        DisplayCurrency currency = DisplayCurrency.TRY,
        ValuableKind?[]? items = null,
        ValuableKind[]? tenders = null
    ) => new(status, hasCounterparty, currency, items ?? [Piece], tenders ?? [ValuableKind.Cash]);

    [Fact]
    public void APlainSale_IsInvoiced() => Assert.Null(SaleInvoiceRules.Refusal(ASale()));

    [Theory]
    [InlineData(ValuableKind.GoldCoin)]
    [InlineData(ValuableKind.Gold)]
    [InlineData(ValuableKind.SilverBar)]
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
        Assert.Equal(InvoicingErrors.SaleCounterpartyRequired, SaleInvoiceRules.Refusal(ASale(hasCounterparty: false)));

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
    [InlineData(ValuableKind.Gold)]
    [InlineData(ValuableKind.GoldCoin)]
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
            hasCounterparty: false,
            DisplayCurrency.USD,
            [ValuableKind.Cash],
            [ValuableKind.Gold]
        );

        Assert.Equal(InvoicingErrors.SaleCancelled, SaleInvoiceRules.Refusal(everythingWrong));
        Assert.Equal(
            InvoicingErrors.SaleCounterpartyRequired,
            SaleInvoiceRules.Refusal(everythingWrong with { Status = SaleDocumentStatus.Completed })
        );
    }

    // ── The header half, as the fiş list's query runs it ──────────────────────

    public static TheoryData<SaleDocumentStatus, bool, DisplayCurrency> EveryHeader()
    {
        var headers = new TheoryData<SaleDocumentStatus, bool, DisplayCurrency>();

        foreach (var status in Enum.GetValues<SaleDocumentStatus>())
        {
            foreach (var currency in Enum.GetValues<DisplayCurrency>())
            {
                headers.Add(status, true, currency);
                headers.Add(status, false, currency);
            }
        }

        return headers;
    }

    /// <summary>
    /// The list reads lines only for the fişler <see cref="SaleInvoiceRules.HeaderAllows"/> lets through, so that
    /// predicate and the rule have to agree on every header there is. Stricter than the rule, it would take the
    /// offer to invoice away from a fiş the issue would accept; looser, it only reads lines it did not need. Held
    /// over the enums themselves, so a status or a currency added later is asked of both.
    /// </summary>
    [Theory]
    [MemberData(nameof(EveryHeader))]
    public void WhatTheHeaderAllowsInAQuery_IsWhatTheRuleAllowsOfThatHeader(
        SaleDocumentStatus status,
        bool hasCounterparty,
        DisplayCurrency currency
    )
    {
        var at = new DateTimeOffset(2026, 10, 6, 9, 0, 0, TimeSpan.Zero);
        var fis = SaleDocument.Complete(
            "2026-00001",
            storeId: 1,
            vaultId: 1,
            counterpartyId: hasCounterparty ? 5 : null,
            currency,
            SaleKind.Gold,
            items: [],
            tenders: [],
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(7_000m, PureGoldRateSource.Feed, null, 0m),
            new SaleDocumentContext(at, null, "Ayşe"),
            IdentificationStamps.Small
        );

        if (status == SaleDocumentStatus.Cancelled)
            fis.Cancel(at, userId: null, "Ayşe");

        Assert.Equal(status, fis.Status);

        // The lines of a plain sale, so nothing but the header is left to refuse it.
        var asAPlainSale = SaleInvoiceFacts.Of(fis) with
        {
            ItemKinds = [Piece],
            TenderKinds = [ValuableKind.Cash],
        };

        Assert.Equal(SaleInvoiceRules.Refusal(asAPlainSale) is null, SaleInvoiceRules.HeaderAllows.Compile()(fis));
    }
}
