using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>What an ikas order's invoice would be — or why it gets none.</summary>
public class OrderInvoiceDraftTests
{
    [Fact]
    public void APaidOrder_IsFiguredByTheTenantsShare()
    {
        var draft = OrderInvoiceDraft.Prepare(Settings(), Order()).Value;
        var plan = Assert.IsType<SpecialBasePlan>(draft.Plan);

        Assert.Equal(10_000m, plan.Total);
        Assert.Equal(1_666.67m, plan.SpecialBase);
        Assert.Equal(333.33m, plan.Vat);
        Assert.True(draft.IsPaid);
    }

    [Fact]
    public void TheOwnersShare_IsTheOneFigured()
    {
        var plan = Assert.IsType<SpecialBasePlan>(OrderInvoiceDraft.Prepare(Settings(), Order(), 15m).Value.Plan);

        Assert.Equal(
            (TaxScheme.GoldExempt, 15m, 1_250m, 250m),
            (plan.Scheme, plan.LaborSharePercent, plan.SpecialBase, plan.Vat)
        );
    }

    [Fact]
    public void AtNoShare_TheOrderIsAPlainSale_AsIkasSellsIt()
    {
        // 10.000 paid: one line, 8.333,33 and 20 % VAT on it, 1.666,67 — no gold line, no exemption, no workmanship.
        var plan = OrderInvoiceDraft.Prepare(Settings(), Order(), 0m).Value.Plan;

        Assert.Equal(TaxScheme.Standard, plan.Scheme);
        var line = Assert.Single(plan.Lines);
        Assert.Equal(
            (InvoiceLineKind.Goods, 8_333.33m, 20m, 1_666.67m),
            (line.Kind, line.Amount, line.VatPercent, line.Vat)
        );
        Assert.Equal((10_000m, 1_666.67m), (plan.Total, plan.Vat));
        Assert.Null(plan.Scheme.ReasonCode());
    }

    [Fact]
    public void AnUnpaidOrder_IsStillFigured_AndSaysSo() =>
        Assert.False(OrderInvoiceDraft.Prepare(Settings(), Order(paymentStatus: "WAITING")).Value.IsPaid);

    [Fact]
    public void ATenantThatSetNothing_IssuesNothing() =>
        Assert.Equal(
            InvoicingErrors.SettingsIncomplete,
            OrderInvoiceDraft.Prepare(new InvoicingSettings(), Order()).Error
        );

    [Theory]
    [InlineData("CANCELLED", null, "PAID")]
    [InlineData("CREATED", "REFUND_REQUESTED", "PAID")]
    [InlineData("CREATED", "DELIVERED", "REFUNDED")]
    public void ACancelledOrRefundedOrder_IsNotInvoiced(string status, string? parcel, string payment) =>
        Assert.Equal(
            InvoicingErrors.OrderCancelled,
            OrderInvoiceDraft
                .Prepare(Settings(), Order(status: status, packageStatus: parcel, paymentStatus: payment))
                .Error
        );

    [Theory]
    [InlineData("CREATED", "PARTIALLY_CANCELLED", "PAID")]
    [InlineData("PARTIALLY_REFUNDED", "PARTIALLY_REFUNDED", "OVER_PAID")]
    public void AnOrderClosedInPart_IsNotInvoiced_AndSaysItIsOnlyPartly(string status, string parcel, string payment) =>
        Assert.Equal(
            InvoicingErrors.OrderPartlyClosed,
            OrderInvoiceDraft
                .Prepare(Settings(), Order(status: status, packageStatus: parcel, paymentStatus: payment))
                .Error
        );

    [Theory]
    [InlineData("CREATED", "DELIVERED", "PAID", true)]
    [InlineData("CREATED", "PARTIALLY_CANCELLED", "PAID", true)]
    [InlineData("PARTIALLY_REFUNDED", "DELIVERED", "OVER_PAID", true)]
    [InlineData("CREATED", "PARTIALLY_REFUNDED", "OVER_PAID", true)]
    [InlineData("CREATED", "DELIVERED", "OVER_PAID", false)]
    [InlineData("CREATED", "DELIVERED", "WAITING", false)]
    [InlineData("PARTIALLY_REFUNDED", "DELIVERED", "WAITING", false)]
    [InlineData("REFUNDED", "REFUNDED", "OVER_PAID", false)]
    [InlineData("PARTIALLY_REFUNDED", "CANCELLED", "PAID", false)]
    [InlineData("CREATED", "CANCEL_REQUESTED", "PAID", false)]
    [InlineData("CREATED", "DELIVERED", "REFUNDED", false)]
    [InlineData("CREATED", "PARTIALLY_FULFILLED", "PARTIALLY_PAID", false)]
    public void TheAutomaticRun_ReadsAPaidOrder_AndOneClosedInPart_ButNoneClosedWhole(
        string status,
        string parcel,
        string payment,
        bool read
    ) => Assert.Equal(read, OrderInvoiceDraft.IsReadByTheRun(Change(status, parcel, payment)));

    [Theory]
    [InlineData("PARTIALLY_PAID", "CANCELLED", true)]
    [InlineData("PAID", "CANCELLED", true)]
    [InlineData("OVER_PAID", "REFUNDED", true)]
    [InlineData("WAITING", "CANCELLED", false)]
    public void TheAutomaticRun_ReadsAnOrderALineOfWhichIkasClosed_ThoughTheOrderStillLooksOpen(
        string payment,
        string lineStatus,
        bool read
    )
    {
        // Verified in the ikas dev store: a cancel of a paid order's line leaves the order CREATED, its parcel as it was
        // and the payment PARTIALLY_PAID — only the line says so. Passed over, the part that stands would go unseen.
        var order = Change("CREATED", "PARTIALLY_FULFILLED", payment) with
        {
            Lines = [new IkasLineState("FULFILLED", 1m), new IkasLineState(lineStatus, 1m)],
        };

        Assert.Equal(read, OrderInvoiceDraft.IsReadByTheRun(order));
    }

    [Fact]
    public void TheAutomaticRun_PassesOverAnOrderEveryLineOfWhichIkasClosed() =>
        Assert.False(
            OrderInvoiceDraft.IsReadByTheRun(
                Change("CREATED", "PARTIALLY_FULFILLED", "PARTIALLY_PAID") with
                {
                    Lines = [new IkasLineState("CANCELLED", 1m), new IkasLineState("CANCELLED", 2m)],
                }
            )
        );

    private static IkasOrderChange Change(string status, string parcel, string payment) =>
        new("order-1", Now, status, payment, parcel, CancelledAt: null, Lines: [new IkasLineState("DELIVERED", 1m)], 0);

    [Theory]
    [InlineData("CANCELLED")]
    [InlineData("REFUNDED")]
    public void AnOrderWithALineIkasClosed_IsNotInvoiced_ThoughTheOrderStillLooksOpen(string lineStatus)
    {
        // ikas leaves a line cancel at CREATED and the order's total as it was: invoiced, the closed line would be on it.
        var order = Order() with
        {
            Lines =
            [
                new IkasInvoiceSourceLine("Yüzük", 1m, "DELIVERED"),
                new IkasInvoiceSourceLine("Kolye", 1m, lineStatus),
            ],
        };

        Assert.Equal(InvoicingErrors.OrderPartlyClosed, OrderInvoiceDraft.Prepare(Settings(), order).Error);
    }

    [Theory]
    [InlineData("CANCELLED")]
    [InlineData("REFUNDED")]
    public void AnOrderWithEveryLineIkasClosed_IsClosedWhole(string lineStatus)
    {
        // Still CREATED in ikas, but nothing of it stands: no invoice is needed, here or anywhere.
        var order = Order() with
        {
            Lines =
            [
                new IkasInvoiceSourceLine("Yüzük", 1m, lineStatus),
                new IkasInvoiceSourceLine("Kolye", 2m, lineStatus),
            ],
        };

        Assert.Equal(InvoicingErrors.OrderCancelled, OrderInvoiceDraft.Prepare(Settings(), order).Error);
    }

    [Fact]
    public void AnOrderIkasCancelledButStillWaitingForPayment_IsNotInvoiced() =>
        Assert.Equal(
            InvoicingErrors.OrderCancelled,
            OrderInvoiceDraft.Prepare(Settings(), Order(paymentStatus: "WAITING", cancelledAt: Now)).Error
        );

    [Fact]
    public void AnOrderWithAnInvoiceInIkas_WasInvoicedElsewhere() =>
        Assert.Equal(
            InvoicingErrors.InvoicedInIkas,
            OrderInvoiceDraft.Prepare(Settings(), Order(invoiceCount: 1)).Error
        );

    [Fact]
    public void ABuyerWithATaxNumber_IsTheCompany()
    {
        var buyer = OrderInvoiceDraft
            .Prepare(Settings(), Order(billing: Address(company: "Parlak AŞ", taxNumber: "987 654 3210")))
            .Value.Buyer;

        Assert.True(buyer.IsCompany);
        Assert.False(buyer.IsPerson);
        Assert.Equal("9876543210", buyer.IdentityNumber);
        Assert.Equal("Parlak AŞ", buyer.Title);
        Assert.Equal("Beşiktaş", buyer.TaxOffice);
    }

    [Fact]
    public void ASoleTraderBilledUnderATckn_IsTheBusiness_AndThePersonBehindIt()
    {
        var buyer = OrderInvoiceDraft
            .Prepare(Settings(), Order(billing: Address(company: "Yılmaz Ticaret", taxNumber: "11223344556")))
            .Value.Buyer;

        Assert.True(buyer.IsCompany);
        Assert.True(buyer.IsPerson);
        Assert.Equal(("11223344556", "Yılmaz Ticaret"), (buyer.IdentityNumber, buyer.Title));
        Assert.Equal(("Ayşe", "Yılmaz"), (buyer.FirstName, buyer.FamilyName));
    }

    [Fact]
    public void APerson_IsNamedByTheirTckn()
    {
        var buyer = OrderInvoiceDraft.Prepare(Settings(), Order()).Value.Buyer;

        Assert.False(buyer.IsCompany);
        Assert.True(buyer.IsPerson);
        Assert.Equal("12345678901", buyer.IdentityNumber);
        Assert.Null(buyer.Title);
        Assert.Equal(("Ayşe", "Yılmaz"), (buyer.FirstName, buyer.FamilyName));
        Assert.Equal("Bağdat Cad. 10 Daire 3", buyer.AddressLine);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1234")]
    public void APersonWithoutAValidTckn_IsGibsUnidentifiedPerson(string? identity) =>
        Assert.Equal(
            InvoiceBuyer.UnidentifiedPerson,
            OrderInvoiceDraft
                .Prepare(Settings(), Order(billing: Address(identityNumber: identity)))
                .Value.Buyer.IdentityNumber
        );

    [Fact]
    public void ABillWithoutAName_TakesTheAccounts_SplitAtItsLastSpace()
    {
        var buyer = OrderInvoiceDraft
            .Prepare(Settings(), Order(billing: Address(firstName: null, lastName: null)))
            .Value.Buyer;

        Assert.Equal(("Ayşe", "Yılmaz"), (buyer.FirstName, buyer.FamilyName));
    }

    [Fact]
    public void TheDraftTheIssuerTakes_IsTheOrders_SoldWhenItWasPlaced_AndPaidAsIkasSays()
    {
        var order = Order(orderedAt: Now.AddHours(-3));

        var prepared = OrderInvoiceDraft.Prepare(Settings(), order).Value;
        var draft = prepared.Invoice;

        Assert.Same(prepared.Plan, draft.Plan);
        Assert.Equal(TaxScheme.GoldExempt, draft.Plan.Scheme);
        Assert.Equal(prepared.Buyer, draft.Buyer);
        Assert.Equal(Now.AddHours(-3), draft.SoldAt);
        Assert.Equal(new OnlinePayment("KREDIKARTI/BANKAKARTI", Now.AddHours(-3), "iyzico", null), draft.Payment);
    }

    [Fact]
    public void WhateverWasBought_TheInvoiceNamesTheTenantsOwnWordForIt_OnceOnEachLine()
    {
        var order = Order() with
        {
            Lines =
            [
                new IkasInvoiceSourceLine("Yüzük", 2m, "DELIVERED"),
                new IkasInvoiceSourceLine("Kolye", 1m, "DELIVERED"),
            ],
        };
        var settings = Settings();
        settings.UpdateRule(20m, "  Özel tasarım takı ", Seller, Carrier);

        var plan = OrderInvoiceDraft.Prepare(settings, order).Value.Plan;

        Assert.Equal(["Özel tasarım takı", "Özel tasarım takı işçiliği"], plan.Lines.Select(l => l.Name));
        Assert.Equal("Özel tasarım takı", Assert.Single(plan.Items).Name);
    }

    [Fact]
    public void TheOrder_IsItsInvoicesSource()
    {
        var source = OrderInvoiceDraft.SourceOf(7, Order());

        Assert.Equal(
            (InvoiceSourceKind.ChannelOrder, 7, "o-1", "1001"),
            (source.Kind, source.TenantId, source.ExternalOrderId, source.Number)
        );
    }

    [Fact]
    public void APaymentTakenAfterTheOrder_IsDatedWhenIkasSawItComplete()
    {
        // Sun Jewel 4155: ordered 9 October, paid by card on delivery on the 20th.
        var order = Order(
            orderedAt: Now.AddDays(-11),
            paidAt: Now.AddHours(-1),
            payments: [new IkasPaymentDto("CREDIT_CARD_ON_DELIVERY", null, 10_000m)]
        );

        var payment = OrderInvoiceDraft.PaymentOf(order);

        Assert.Equal(("KAPIDAODEME", Now.AddHours(-1)), (payment.PaymentType, payment.PaymentDate));
    }

    [Theory]
    [InlineData("CREDIT_CARD", "KREDIKARTI/BANKAKARTI", null)]
    [InlineData("MONEY_ORDER", "EFT/HAVALE", null)]
    [InlineData("CASH_ON_DELIVERY", "KAPIDAODEME", null)]
    [InlineData("APP_PAYMENT", "ODEMEARACISI", null)]
    [InlineData("GIFT_CARD", "DIGER", "GIFT_CARD")]
    public void ThePayment_IsNamedInPayFlexsWords(string ikasType, string payFlexType, string? explanation)
    {
        var payment = OrderInvoiceDraft.PaymentOf(Order(payments: [new IkasPaymentDto(ikasType, null, 10m)]));

        Assert.Equal(payFlexType, payment.PaymentType);
        Assert.Equal(explanation, payment.OtherExplanation);
    }
}
