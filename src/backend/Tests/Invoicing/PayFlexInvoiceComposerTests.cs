using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// An invoice put into PayFlex's terms. Outside live invoicing it reaches no real person: not mailed, and a person
/// buying stands in as GİB's unidentified person.
/// </summary>
public class PayFlexInvoiceComposerTests
{
    private static PayFlexInvoice Compose(
        PayFlexEnvironment environment,
        IkasInvoiceSource? order = null,
        InvoiceKind kind = InvoiceKind.EArchive,
        string? mailbox = null
    )
    {
        order ??= Order();
        var draft = OrderInvoiceDraft.Prepare(Settings(), order).Value;
        var invoice = Invoice.Claim(
            InvoiceSource.Order(1, MarketplaceChannel.Ikas, order.Id, order.OrderNumber),
            environment == PayFlexEnvironment.Live ? InvoicingMode.PayFlexLive : InvoicingMode.PayFlexTest,
            new InvoiceAttempt(
                kind,
                draft.Buyer.IsCompany,
                InvoiceOrigin.Manual,
                draft.Plan,
                Seller,
                Carrier,
                Account(environment).InstitutionId,
                Now
            )
        );

        return PayFlexInvoiceComposer.Compose(invoice, draft, Account(environment), order, mailbox, Now);
    }

    [Fact]
    public void ATestInvoice_NamesNoRealPerson_AndIsMailedToNobody()
    {
        var invoice = Compose(PayFlexEnvironment.Test);

        Assert.Equal(InvoiceBuyer.UnidentifiedPerson, invoice.Buyer.IdentityNumber);
        Assert.Equal(("TEST", "ALICI"), (invoice.Buyer.FirstName, invoice.Buyer.FamilyName));
        Assert.Null(invoice.Buyer.Email);
        Assert.Null(invoice.Buyer.Phone);
        Assert.Equal("İstanbul", invoice.Buyer.City);
        Assert.False(invoice.SendByEmail);
    }

    [Fact]
    public void ATestInvoice_ToACompany_KeepsTheCompany_ButMailsNobody()
    {
        var invoice = Compose(PayFlexEnvironment.Test, Order(billing: Address(company: "Parlak AŞ", taxNumber: "9876543210")));

        Assert.Equal("9876543210", invoice.Buyer.IdentityNumber);
        Assert.Equal("Parlak AŞ", invoice.Buyer.Title);
        Assert.False(invoice.SendByEmail);
    }

    [Fact]
    public void ATestInvoice_ToASoleTrader_NamesNoRealPersonEither()
    {
        // The TCKN a sole trader is taxed under is personal data, whatever title it bills under.
        var invoice = Compose(PayFlexEnvironment.Test, Order(billing: Address(company: "Yılmaz Ticaret", taxNumber: "11223344556")));

        Assert.Equal(InvoiceBuyer.UnidentifiedPerson, invoice.Buyer.IdentityNumber);
        Assert.False(invoice.Buyer.IsCompany);
    }

    [Fact]
    public void ALiveInvoice_IsTheBuyers_AndMailedToThem()
    {
        var invoice = Compose(PayFlexEnvironment.Live);

        Assert.Equal("12345678901", invoice.Buyer.IdentityNumber);
        Assert.Equal("ayse@example.com", invoice.Buyer.Email);
        Assert.True(invoice.SendByEmail);
    }

    [Fact]
    public void AnEArchiveInvoice_IsNumberedFromItsPrefix_AndNamesTheSaleOnline()
    {
        var invoice = Compose(PayFlexEnvironment.Test);

        Assert.Equal("ARI", invoice.Prefix);
        Assert.Null(invoice.ReceiverAlias);
        Assert.NotNull(invoice.OnlineSale);
        Assert.Equal("https://altin.example", invoice.OnlineSale.WebAddress);
        Assert.Equal("KREDIKARTI/BANKAKARTI", invoice.OnlineSale.PaymentType);
        Assert.Equal("iyzico", invoice.OnlineSale.PaymentAgent);
    }

    [Fact]
    public void AnEInvoice_GoesToTheBuyersMailbox_UnderItsOwnPrefix()
    {
        var invoice = Compose(
            PayFlexEnvironment.Test,
            Order(billing: Address(company: "Parlak AŞ", taxNumber: "9876543210")),
            InvoiceKind.EInvoice,
            "urn:mail:defaultpk@parlak.com"
        );

        Assert.Equal("KGF", invoice.Prefix);
        Assert.Equal("urn:mail:defaultpk@parlak.com", invoice.ReceiverAlias);
        Assert.Null(invoice.OnlineSale);
    }

    [Theory]
    [InlineData("CREDIT_CARD", "KREDIKARTI/BANKAKARTI", null)]
    [InlineData("MONEY_ORDER", "EFT/HAVALE", null)]
    [InlineData("CASH_ON_DELIVERY", "KAPIDAODEME", null)]
    [InlineData("APP_PAYMENT", "ODEMEARACISI", null)]
    [InlineData("GIFT_CARD", "DIGER", "GIFT_CARD")]
    public void ThePayment_IsNamedInPayFlexsWords(string ikasType, string payFlexType, string? explanation)
    {
        var sale = PayFlexInvoiceComposer.OnlineSaleOf(Order(payments: [new IkasPaymentDto(ikasType, null, 10m)]), Seller, Carrier, Now);

        Assert.Equal(payFlexType, sale.PaymentType);
        Assert.Equal(explanation, sale.OtherExplanation);
    }
}
