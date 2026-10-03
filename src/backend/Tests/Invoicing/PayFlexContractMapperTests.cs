using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Infrastructure.Services.Invoicing.PayFlex;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// Our invoice in PayFlex's object model: a special-base invoice (type 6) of two lines under code 805 — the gold at 0%,
/// the workmanship at 20% — whose figures close the way GİB adds them up.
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
        return PayFlexInvoiceComposer.Compose(claimed, draft, Account(environment), order, mailbox, Now);
    }

    private static IkasInvoiceSource TwoProducts() =>
        Order() with
        {
            Lines = [new IkasInvoiceSourceLine("Yüzük", 2m), new IkasInvoiceSourceLine("Kolye", 1m)],
        };

    [Fact]
    public void TheInvoice_IsASpecialBaseOne_InHeaderAndBody()
    {
        var sent = PayFlexContractMapper.ToSendRequest(Credentials, Composed(Order())).Invoices.Single();

        Assert.Equal(6, sent.Header.InvoiceTypeCode);
        Assert.Equal(6, sent.Body.InvoiceTypeCode);
        Assert.Equal("TRY", sent.Body.DocumentCurrencyCode);
    }

    [Fact]
    public void TheLines_AreTheGoldAtNothing_AndTheWorkmanshipAtTwenty_HoweverManyProducts()
    {
        var lines = PayFlexContractMapper.ToSendRequest(Credentials, Composed(TwoProducts())).Invoices.Single().Body.InvoiceLine;

        Assert.Collection(
            lines,
            gold =>
            {
                Assert.Equal("Altın", gold.Item.Name);
                Assert.Equal(8_000m, gold.LineExtensionAmount.Value);
                var tax = Assert.Single(gold.TaxTotal.TaxSubtotal);
                Assert.Equal(0m, tax.Percent);
                Assert.Equal(0m, tax.TaxableAmount.Value);
                Assert.Equal(0m, tax.TaxAmount.Value);
                // No special base, no reason for one: PayFlex prints the 805 reason once per line that carries it.
                Assert.Null(tax.TaxCategoryExemptionReasonCode);
            },
            labor =>
            {
                Assert.Equal("İşçilik", labor.Item.Name);
                Assert.Equal(1_666.67m, labor.LineExtensionAmount.Value);
                var tax = Assert.Single(labor.TaxTotal.TaxSubtotal);
                Assert.Equal(20m, tax.Percent);
                Assert.Equal(1_666.67m, tax.TaxableAmount.Value);
                Assert.Equal(333.33m, tax.TaxAmount.Value);
                Assert.Equal("805", tax.TaxCategoryExemptionReasonCode);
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

        // Both rates, each once and each under 805: a 0% subtotal without a reason is refused.
        Assert.Equal([0m, 20m], invoiceTax.TaxSubtotal.Select(t => t.Percent));
        Assert.All(invoiceTax.TaxSubtotal, t => Assert.Equal("805", t.TaxCategoryExemptionReasonCode));
        Assert.Equal([0m, 1_666.67m], invoiceTax.TaxSubtotal.Select(t => t.TaxableAmount.Value));
        Assert.Equal(333.33m, invoiceTax.TaxAmount.Value);
        Assert.Equal(body.InvoiceLine.Sum(l => l.LineExtensionAmount.Value), body.LegalMonetaryTotal.LineExtensionAmount.Value);
        Assert.Equal(9_666.67m, body.LegalMonetaryTotal.TaxExclusiveAmount.Value);
        Assert.Equal(10_000m, body.LegalMonetaryTotal.TaxInclusiveAmount.Value);
        Assert.Equal(10_000m, body.LegalMonetaryTotal.PayableAmount.Value);
    }

    [Fact]
    public void TheProducts_AreNamedInTheNote()
    {
        var body = PayFlexContractMapper.ToSendRequest(Credentials, Composed(TwoProducts())).Invoices.Single().Body;

        Assert.Equal(["Sipariş No: 1001", "Ürünler: Yüzük × 2, Kolye × 1"], body.Notes);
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
    public void AnEArchiveInvoice_IsAnInternetSale()
    {
        var header = PayFlexContractMapper.ToSendRequest(Credentials, Composed(Order())).Invoices.Single().Header;

        Assert.Equal(2, header.InvoiceMembershipType);
        Assert.Equal(2, header.InvoiceSaleType);
        Assert.Equal("ARI", header.InvoiceNumberPrefix);
        Assert.Equal("https://altin.example", header.OnlineSaleInfo.WebAddress);
        Assert.Null(header.ReceiverAlias);
    }

    [Fact]
    public void AnEInvoice_GoesToTheCompanysMailbox()
    {
        var order = Order(billing: Address(company: "Parlak AŞ", taxNumber: "9876543210"));
        var sent = PayFlexContractMapper.ToSendRequest(Credentials, Composed(order, InvoiceKind.EInvoice, "urn:mail:pk@parlak.com"))
            .Invoices.Single();

        Assert.Equal(1, sent.Header.InvoiceMembershipType);
        Assert.Equal("urn:mail:pk@parlak.com", sent.Header.ReceiverAlias);
        Assert.Equal("KGF", sent.Header.InvoiceNumberPrefix);
        Assert.Null(sent.Header.OnlineSaleInfo);
        var buyer = sent.Body.AccountingCustomerParty.Party;
        Assert.Equal("Parlak AŞ", buyer.PartyName);
        Assert.Equal(("VKN", "9876543210"), (buyer.PartyIdentifications[0].SchemeID, buyer.PartyIdentifications[0].Value));
        Assert.Null(buyer.Person);
    }

    [Fact]
    public void ASoleTraderBuying_IsTheBusinessByTitle_AndThePersonItsTcknNames()
    {
        var order = Order(billing: Address(company: "Yılmaz Ticaret", taxNumber: "11223344556"));
        var buyer = PayFlexContractMapper.ToSendRequest(Credentials, Composed(order, environment: PayFlexEnvironment.Live))
            .Invoices.Single().Body.AccountingCustomerParty.Party;

        Assert.Equal("Yılmaz Ticaret", buyer.PartyName);
        Assert.Equal(("TCKN", "11223344556"), (buyer.PartyIdentifications[0].SchemeID, buyer.PartyIdentifications[0].Value));
        Assert.Equal(("Ayşe", "Yılmaz"), (buyer.Person.FirstName, buyer.Person.FamilyName));
    }

    [Fact]
    public void APersonBuying_IsNamedAsOne()
    {
        var buyer = PayFlexContractMapper.ToSendRequest(Credentials, Composed(Order(), environment: PayFlexEnvironment.Live))
            .Invoices.Single().Body.AccountingCustomerParty.Party;

        Assert.Null(buyer.PartyName);
        Assert.Equal(("TCKN", "12345678901"), (buyer.PartyIdentifications[0].SchemeID, buyer.PartyIdentifications[0].Value));
        Assert.Equal(("Ayşe", "Yılmaz"), (buyer.Person.FirstName, buyer.Person.FamilyName));
    }

    [Fact]
    public void ThePassword_TravelsOnlyInTheHeader()
    {
        var request = PayFlexContractMapper.ToSendRequest(Credentials, Composed(Order()));

        Assert.Equal(("kuyumcu", "secret", 4242L), (request.Header.Username, request.Header.Password, request.Header.InstitutionId));
        Assert.DoesNotContain("secret", Credentials.ToString());
    }
}
