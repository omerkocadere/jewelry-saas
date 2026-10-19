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

        return PayFlexInvoiceComposer.Compose(invoice, draft.Invoice, Account(environment), mailbox, Now);
    }

    private static readonly InvoiceBuyer CounterBuyer = new(
        "12345678901",
        Title: null,
        "Mehmet",
        "Demir",
        TaxOffice: null,
        "-",
        "-",
        "İstanbul",
        "Türkiye",
        Email: null,
        Phone: null
    );

    /// <summary>A fiş rung up at the counter, on its way to PayFlex: no order behind it, nothing shipped, no site.</summary>
    private static PayFlexInvoice ComposeCounterSale(
        InvoiceKind kind = InvoiceKind.EArchive,
        InvoiceBuyer? buyer = null,
        string? mailbox = null
    )
    {
        var draft = new InvoiceDraft(
            SpecialBasePlan
                .Create(
                    TaxScheme.GoldSpecialBase,
                    10_000m,
                    "TRY",
                    20m,
                    20m,
                    [new InvoicedItem { Name = "Bilezik", Quantity = 1m }]
                )
                .Value,
            buyer ?? CounterBuyer,
            SoldAt: Now.AddMinutes(-5),
            Payment: null
        );
        var invoice = Invoice.Claim(
            InvoiceSource.Sale(1, 42, "2026-00042"),
            InvoicingMode.PayFlexTest,
            new InvoiceAttempt(
                kind,
                draft.Buyer.IsCompany,
                InvoiceOrigin.Manual,
                draft.Plan,
                Seller with
                {
                    WebAddress = "",
                },
                new ShippingCarrier(),
                4242,
                Now
            )
        );

        return PayFlexInvoiceComposer.Compose(invoice, draft, Account(PayFlexEnvironment.Test), mailbox, Now);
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
        var invoice = Compose(
            PayFlexEnvironment.Test,
            Order(billing: Address(company: "Parlak AŞ", taxNumber: "9876543210"))
        );

        Assert.Equal("9876543210", invoice.Buyer.IdentityNumber);
        Assert.Equal("Parlak AŞ", invoice.Buyer.Title);
        Assert.False(invoice.SendByEmail);
    }

    [Fact]
    public void ATestInvoice_ToASoleTrader_NamesNoRealPersonEither()
    {
        // The TCKN a sole trader is taxed under is personal data, whatever title it bills under.
        var invoice = Compose(
            PayFlexEnvironment.Test,
            Order(billing: Address(company: "Yılmaz Ticaret", taxNumber: "11223344556"))
        );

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
        Assert.Equal("www.altin.example", invoice.OnlineSale.WebAddress);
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

    [Fact]
    public void AnOnlineOrder_IsNamedByItsNumber_AndWhenItWasPlaced()
    {
        var order = Order(orderedAt: Now.AddHours(-3));

        var invoice = Compose(PayFlexEnvironment.Test, order);

        Assert.Equal(
            (InvoiceSourceKind.ChannelOrder, "ikas-1001", Now.AddHours(-3)),
            (invoice.Source, invoice.NumberOnInvoice, invoice.SoldAt)
        );
        Assert.Equal(Carrier, invoice.OnlineSale!.Carrier);
        Assert.Equal(Now.AddHours(-3), invoice.OnlineSale.PaymentDate);
    }

    [Fact]
    public void ACounterSale_NamesNoSiteNoCarrier_AndIsNumberedFromTheCounterPrefix()
    {
        var invoice = ComposeCounterSale();

        Assert.Equal("KGA", invoice.Prefix);
        Assert.Null(invoice.OnlineSale);
        Assert.Equal(
            (InvoiceSourceKind.SaleDocument, "2026-00042", Now.AddMinutes(-5)),
            (invoice.Source, invoice.NumberOnInvoice, invoice.SoldAt)
        );
        // A test invoice names no real person, wherever the sale was made.
        Assert.Equal(InvoiceBuyer.UnidentifiedPerson, invoice.Buyer.IdentityNumber);
    }

    [Fact]
    public void ACounterSaleToARegisteredCompany_IsAnEInvoice_UnderTheOnePrefixEFaturaHas()
    {
        var company = CounterBuyer with { IdentityNumber = "9876543210", Title = "Parlak AŞ", TaxOffice = "Beşiktaş" };

        var invoice = ComposeCounterSale(InvoiceKind.EInvoice, company, "urn:mail:defaultpk@parlak.com");

        Assert.Equal("KGF", invoice.Prefix);
        Assert.Equal("urn:mail:defaultpk@parlak.com", invoice.ReceiverAlias);
        Assert.Null(invoice.OnlineSale);
    }
}
