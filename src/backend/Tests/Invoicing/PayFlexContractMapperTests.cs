using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Infrastructure.Services.Invoicing.PayFlex;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// Our invoice in PayFlex's object model: two lines — the gold at 0%, the workmanship at 20% — whose figures close the
/// way GİB adds them up. An online order's is an exemption invoice (type 4) under 230, named for the product; a counter
/// sale's is a special-base one (type 6) under 805.
/// </summary>
public class PayFlexContractMapperTests
{
    private static readonly PayFlexCredentials Credentials = new(PayFlexEnvironment.Test, 4242, "kuyumcu", "secret");

    private static PayFlexInvoice Composed(
        IkasInvoiceSource order,
        InvoiceKind kind = InvoiceKind.EArchive,
        string? mailbox = null,
        PayFlexEnvironment environment = PayFlexEnvironment.Test
    )
    {
        var draft = OrderInvoiceDraft.Prepare(Settings(), order).Value;
        var claimed = Invoice.Claim(
            InvoiceSource.Order(1, MarketplaceChannel.Ikas, order.Id, order.OrderNumber),
            InvoicingMode.PayFlexTest,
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
        return PayFlexInvoiceComposer.Compose(claimed, draft.Invoice, Account(environment), mailbox, Now);
    }

    /// <summary>A fiş's invoice under <paramref name="plan"/>, as the counter issues it: no order, no site, nothing shipped.</summary>
    private static PayFlexInvoice CounterSale(InvoicePlan plan, InvoiceKind kind = InvoiceKind.EArchive)
    {
        var buyer = new InvoiceBuyer(
            "12345678901",
            null,
            "Mehmet",
            "Demir",
            null,
            "-",
            "-",
            "İstanbul",
            "Türkiye",
            null,
            null
        );
        var draft = new InvoiceDraft(plan, buyer, SoldAt: Now.AddMinutes(-5), Payment: null);
        var claimed = Invoice.Claim(
            InvoiceSource.Sale(1, 42, "2026-00042"),
            InvoicingMode.PayFlexTest,
            new InvoiceAttempt(
                kind,
                false,
                InvoiceOrigin.Manual,
                plan,
                Seller with
                {
                    WebAddress = "",
                },
                new ShippingCarrier(),
                4242,
                Now
            )
        );
        return PayFlexInvoiceComposer.Compose(claimed, draft, Account(), null, Now);
    }

    private static InvoicedItem Sold(string name, decimal? total = null, decimal quantity = 1m) =>
        new()
        {
            Name = name,
            Quantity = quantity,
            Total = total,
        };

    private static SpecialBasePlan Special(TaxScheme scheme = TaxScheme.GoldSpecialBase, decimal vatPercent = 20m) =>
        SpecialBasePlan.Create(scheme, 10_000m, "TRY", 20m, vatPercent, [Sold("Bilezik")]).Value;

    private static IkasInvoiceSource TwoProducts() =>
        Order() with
        {
            Lines = [new IkasInvoiceSourceLine("Yüzük", 2m, "DELIVERED"), new IkasInvoiceSourceLine("Kolye", 1m, "DELIVERED")],
        };

    [Fact]
    public void AnOrdersInvoice_IsAnExemptionOne_InHeaderAndBody()
    {
        var sent = PayFlexContractMapper.ToSendRequest(Credentials, Composed(Order())).Invoices.Single();

        Assert.Equal(4, sent.Header.InvoiceTypeCode);
        Assert.Equal(4, sent.Body.InvoiceTypeCode);
        Assert.Equal("TRY", sent.Body.DocumentCurrencyCode);
    }

    [Fact]
    public void TheLines_AreTheGoldAtNothingUnder230_AndTheWorkmanshipAtTwenty_NamedForTheProduct_HoweverManyWereBought()
    {
        var lines = PayFlexContractMapper
            .ToSendRequest(Credentials, Composed(TwoProducts()))
            .Invoices.Single()
            .Body.InvoiceLine;

        Assert.Collection(
            lines,
            gold =>
            {
                Assert.Equal("Kişiselleştirilebilir takı", gold.Item.Name);
                Assert.Equal(8_000m, gold.LineExtensionAmount.Value);
                var tax = Assert.Single(gold.TaxTotal.TaxSubtotal);
                Assert.Equal(0m, tax.Percent);
                // An exemption is declared on its base, as the vendor's exemption example sends it: the gold's 8.000
                // at no VAT — not nought, which only a special base's metal has.
                Assert.Equal(8_000m, tax.TaxableAmount.Value);
                Assert.Equal(0m, tax.TaxAmount.Value);
                // The gold is what 230 exempts, so it is the line that carries it.
                Assert.Equal("230", tax.TaxCategoryExemptionReasonCode);
            },
            labor =>
            {
                Assert.Equal("Kişiselleştirilebilir takı işçiliği", labor.Item.Name);
                Assert.Equal(1_666.67m, labor.LineExtensionAmount.Value);
                var tax = Assert.Single(labor.TaxTotal.TaxSubtotal);
                Assert.Equal(20m, tax.Percent);
                Assert.Equal(1_666.67m, tax.TaxableAmount.Value);
                Assert.Equal(333.33m, tax.TaxAmount.Value);
                Assert.Null(tax.TaxCategoryExemptionReasonCode);
            }
        );
        Assert.All(
            lines,
            line =>
            {
                Assert.Equal(1m, line.InvoicedQuantityValue);
                Assert.Equal("C62", line.InvoicedQuantityUnitCode);
                Assert.Equal(line.LineExtensionAmount.Value, line.Price.Value);
                var tax = Assert.Single(line.TaxTotal.TaxSubtotal);
                Assert.Equal("0015", tax.TaxCategorySchemeCode);
                Assert.Equal(line.TaxTotal.TaxAmount.Value, tax.TaxAmount.Value);
            }
        );
    }

    [Fact]
    public void TheTotals_CloseTheWayGibAddsThemUp()
    {
        var body = PayFlexContractMapper.ToSendRequest(Credentials, Composed(TwoProducts())).Invoices.Single().Body;
        var invoiceTax = Assert.Single(body.TaxTotal);

        // Both rates, each once, the exempt one under 230: a 0% subtotal without a reason is refused.
        Assert.Equal([0m, 20m], invoiceTax.TaxSubtotal.Select(t => t.Percent));
        Assert.Equal(["230", null], invoiceTax.TaxSubtotal.Select(t => t.TaxCategoryExemptionReasonCode));
        Assert.Equal([8_000m, 1_666.67m], invoiceTax.TaxSubtotal.Select(t => t.TaxableAmount.Value));
        Assert.Equal(333.33m, invoiceTax.TaxAmount.Value);
        Assert.Equal(
            body.InvoiceLine.Sum(l => l.LineExtensionAmount.Value),
            body.LegalMonetaryTotal.LineExtensionAmount.Value
        );
        Assert.Equal(9_666.67m, body.LegalMonetaryTotal.TaxExclusiveAmount.Value);
        Assert.Equal(10_000m, body.LegalMonetaryTotal.TaxInclusiveAmount.Value);
        Assert.Equal(10_000m, body.LegalMonetaryTotal.PayableAmount.Value);
    }

    [Fact]
    public void AnOrdersProducts_AreNotListed_TheLinesNameThemOnce()
    {
        var body = PayFlexContractMapper.ToSendRequest(Credentials, Composed(TwoProducts())).Invoices.Single().Body;

        Assert.Equal(["Sipariş No: ikas-1001"], body.Notes);
    }

    [Fact]
    public void TheTrackNumber_IsTheEttnToo()
    {
        var invoice = Composed(Order());
        var sent = PayFlexContractMapper.ToSendRequest(Credentials, invoice).Invoices.Single();

        Assert.Equal(invoice.TrackNumber.ToString("N"), sent.Header.TrackNumber);
        Assert.Equal(invoice.TrackNumber, sent.Body.UUID);
        Assert.Null(sent.Body.ID);
        Assert.False(sent.Header.IsOverrideWithRetry);
    }

    [Fact]
    public void ATestInvoice_GoesOnPaper_ToNoMailbox()
    {
        var header = PayFlexContractMapper.ToSendRequest(Credentials, Composed(Order())).Invoices.Single().Header;

        Assert.Equal(2, header.InvoiceSendType);
        Assert.Null(header.InvoiceMailList);
    }

    [Fact]
    public void APreview_MailsNobody_EvenAnInvoiceTheSendWouldMail()
    {
        var mailed = Composed(Order()) with { SendByEmail = true };

        var header = PayFlexContractMapper.ToPreviewRequest(Credentials, mailed, viewContentType: 2).Invoice.Header;

        Assert.Equal(1, PayFlexContractMapper.ToSendRequest(Credentials, mailed).Invoices.Single().Header.InvoiceSendType);
        Assert.Equal(2, header.InvoiceSendType);
        Assert.Null(header.InvoiceMailList);
    }

    [Theory]
    [InlineData(InvoiceKind.EArchive, "defaultea")]
    [InlineData(InvoiceKind.EInvoice, "defaultgb")]
    public void AnInvoice_GoesOutUnderTheSenderUnitOfItsKind(InvoiceKind kind, string alias)
    {
        var header = PayFlexContractMapper
            .ToSendRequest(
                Credentials,
                Composed(Order(), kind, mailbox: kind == InvoiceKind.EInvoice ? "urn:mail:pk@parlak.com" : null)
            )
            .Invoices.Single()
            .Header;

        Assert.Equal(alias, header.SenderAlias);
    }

    [Fact]
    public void AnEArchiveInvoice_IsAnInternetSale()
    {
        var header = PayFlexContractMapper.ToSendRequest(Credentials, Composed(Order())).Invoices.Single().Header;

        Assert.Equal(2, header.InvoiceMembershipType);
        Assert.Equal(2, header.InvoiceSaleType);
        Assert.Equal("ARI", header.InvoiceNumberPrefix);
        Assert.Equal("www.altin.example", header.OnlineSaleInfo.WebAddress);
        Assert.Null(header.ReceiverAlias);
    }

    [Fact]
    public void AnEInvoice_GoesToTheCompanysMailbox()
    {
        var order = Order(billing: Address(company: "Parlak AŞ", taxNumber: "9876543210"));
        var sent = PayFlexContractMapper
            .ToSendRequest(Credentials, Composed(order, InvoiceKind.EInvoice, "urn:mail:pk@parlak.com"))
            .Invoices.Single();

        Assert.Equal(1, sent.Header.InvoiceMembershipType);
        Assert.Equal("urn:mail:pk@parlak.com", sent.Header.ReceiverAlias);
        Assert.Equal("KGF", sent.Header.InvoiceNumberPrefix);
        Assert.Null(sent.Header.OnlineSaleInfo);
        var buyer = sent.Body.AccountingCustomerParty.Party;
        Assert.Equal("Parlak AŞ", buyer.PartyName);
        Assert.Equal(
            ("VKN", "9876543210"),
            (buyer.PartyIdentifications[0].SchemeID, buyer.PartyIdentifications[0].Value)
        );
        Assert.Null(buyer.Person);
    }

    [Fact]
    public void ASoleTraderBuying_IsTheBusinessByTitle_AndThePersonItsTcknNames()
    {
        var order = Order(billing: Address(company: "Yılmaz Ticaret", taxNumber: "11223344556"));
        var buyer = PayFlexContractMapper
            .ToSendRequest(Credentials, Composed(order, environment: PayFlexEnvironment.Live))
            .Invoices.Single()
            .Body.AccountingCustomerParty.Party;

        Assert.Equal("Yılmaz Ticaret", buyer.PartyName);
        Assert.Equal(
            ("TCKN", "11223344556"),
            (buyer.PartyIdentifications[0].SchemeID, buyer.PartyIdentifications[0].Value)
        );
        Assert.Equal(("Ayşe", "Yılmaz"), (buyer.Person.FirstName, buyer.Person.FamilyName));
    }

    [Fact]
    public void APersonBuying_IsNamedAsOne()
    {
        var buyer = PayFlexContractMapper
            .ToSendRequest(Credentials, Composed(Order(), environment: PayFlexEnvironment.Live))
            .Invoices.Single()
            .Body.AccountingCustomerParty.Party;

        Assert.Null(buyer.PartyName);
        Assert.Equal(
            ("TCKN", "12345678901"),
            (buyer.PartyIdentifications[0].SchemeID, buyer.PartyIdentifications[0].Value)
        );
        Assert.Equal(("Ayşe", "Yılmaz"), (buyer.Person.FirstName, buyer.Person.FamilyName));
    }

    [Fact]
    public void ThePassword_TravelsOnlyInTheHeader()
    {
        var request = PayFlexContractMapper.ToSendRequest(Credentials, Composed(Order()));

        Assert.Equal(
            ("kuyumcu", "secret", 4242L),
            (request.Header.Username, request.Header.Password, request.Header.InstitutionId)
        );
        Assert.DoesNotContain("secret", Credentials.ToString());
    }

    [Fact]
    public void ACounterEArchiveInvoice_IsANormalSale_WithNoOnlineSaleInfo()
    {
        var sent = PayFlexContractMapper.ToSendRequest(Credentials, CounterSale(Special())).Invoices.Single();

        Assert.Equal(2, sent.Header.InvoiceMembershipType);
        Assert.Equal(1, sent.Header.InvoiceSaleType);
        Assert.Null(sent.Header.OnlineSaleInfo);
        Assert.Equal("KGA", sent.Header.InvoiceNumberPrefix);
        // Still the jeweler's special base: where it was sold changes how it is numbered, not how it is taxed.
        Assert.Equal(6, sent.Header.InvoiceTypeCode);
    }

    [Fact]
    public void ACounterInvoice_NamesItsFis_AndNoOrder()
    {
        var body = PayFlexContractMapper.ToSendRequest(Credentials, CounterSale(Special())).Invoices.Single().Body;

        Assert.Equal(["Fiş No: 2026-00042", "Ürünler: Bilezik × 1"], body.Notes);
        Assert.Null(body.OrderReference);
        Assert.Null(body.AccountingSupplierParty.Party.WebsiteURI);
    }

    [Fact]
    public void AnOrdersInvoice_StillRefersToItsOrder()
    {
        var body = PayFlexContractMapper.ToSendRequest(Credentials, Composed(Order())).Invoices.Single().Body;

        Assert.Equal("ikas-1001", body.OrderReference.ID);
        Assert.Equal("www.altin.example", body.AccountingSupplierParty.Party.WebsiteURI);
    }

    [Fact]
    public void AStandardInvoice_IsASale_WithALinePerPiece_AndOneSubtotalForItsRate()
    {
        var plan = StandardPlan.Create("TRY", 20m, [Sold("Saat", 12_000m), Sold("Kordon", 600m)]).Value;

        var sent = PayFlexContractMapper.ToSendRequest(Credentials, CounterSale(plan)).Invoices.Single();

        Assert.Equal(1, sent.Header.InvoiceTypeCode);
        Assert.Equal(1, sent.Body.InvoiceTypeCode);
        Assert.Equal(["Saat", "Kordon"], sent.Body.InvoiceLine.Select(l => l.Item.Name));
        Assert.Equal([10_000m, 500m], sent.Body.InvoiceLine.Select(l => l.LineExtensionAmount.Value));
        Assert.All(
            sent.Body.InvoiceLine,
            line =>
            {
                var tax = Assert.Single(line.TaxTotal.TaxSubtotal);
                Assert.Equal(20m, tax.Percent);
                // Taxed on all of it: the base is the line itself, and nothing is exempt, so there is no reason to give.
                Assert.Equal(line.LineExtensionAmount.Value, tax.TaxableAmount.Value);
                Assert.Null(tax.TaxCategoryExemptionReasonCode);
                Assert.Null(tax.TaxCategoryExemptionReason);
            }
        );

        // One subtotal per rate on the invoice, however many lines carry it.
        var invoiceTax = Assert.Single(Assert.Single(sent.Body.TaxTotal).TaxSubtotal);
        Assert.Equal(
            (20m, 10_500m, 2_100m),
            (invoiceTax.Percent, invoiceTax.TaxableAmount.Value, invoiceTax.TaxAmount.Value)
        );
        Assert.Null(invoiceTax.TaxCategoryExemptionReasonCode);
        Assert.Equal(10_500m, sent.Body.LegalMonetaryTotal.TaxExclusiveAmount.Value);
        Assert.Equal(12_600m, sent.Body.LegalMonetaryTotal.PayableAmount.Value);
        // The pieces are the lines; the note has no need to list them again.
        Assert.Equal(["Fiş No: 2026-00042"], sent.Body.Notes);
    }

    [Fact]
    public void ASilverInvoice_CarriesCode808_OnItsWorkmanshipAndOnTheInvoice()
    {
        var body = PayFlexContractMapper
            .ToSendRequest(Credentials, CounterSale(Special(TaxScheme.SilverSpecialBase)))
            .Invoices.Single()
            .Body;

        Assert.Equal(6, body.InvoiceTypeCode);
        Assert.Equal(["Gümüş", "İşçilik"], body.InvoiceLine.Select(l => l.Item.Name));
        Assert.Equal(
            [null, "808"],
            body.InvoiceLine.Select(l => l.TaxTotal.TaxSubtotal.Single().TaxCategoryExemptionReasonCode)
        );
        Assert.All(
            Assert.Single(body.TaxTotal).TaxSubtotal,
            t => Assert.Equal("808", t.TaxCategoryExemptionReasonCode)
        );
        Assert.All(
            Assert.Single(body.TaxTotal).TaxSubtotal,
            t => Assert.Equal("Külçe Gümüş ve Gümüşten Mamül Eşya Teslimleri", t.TaxCategoryExemptionReason)
        );
    }

    [Fact]
    public void TheVatRate_IsThePlans()
    {
        var body = PayFlexContractMapper
            .ToSendRequest(Credentials, CounterSale(Special(vatPercent: 10m)))
            .Invoices.Single()
            .Body;

        Assert.Equal([0m, 10m], body.InvoiceLine.Select(l => l.TaxTotal.TaxSubtotal.Single().Percent));
        Assert.Equal([0m, 10m], Assert.Single(body.TaxTotal).TaxSubtotal.Select(t => t.Percent));
        Assert.Equal(181.82m, Assert.Single(body.TaxTotal).TaxAmount.Value);
    }
}
