using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Infrastructure.Services.Invoicing.PayFlex.Generated;
using InvoiceLine = KuyumSmart.Domain.Invoicing.InvoiceLine;
using TaxScheme = KuyumSmart.Domain.Invoicing.TaxScheme;
using WireInvoiceLine = KuyumSmart.Infrastructure.Services.Invoicing.PayFlex.Generated.InvoiceLine;

namespace KuyumSmart.Infrastructure.Services.Invoicing.PayFlex;

/// <summary>Our invoice in PayFlex's object model (<c>SendInvoices</c>, ClientInterface).</summary>
/// <remarks>
/// <para><b>Two lines under special base 805</b> (<see cref="TaxSchemes"/>): the gold at 0%, the workmanship at
/// 20% on all of it — invoice type 6, <c>OZELMATRAH</c>. The code goes in <c>TaxCategoryExemptionReasonCode</c>, the one
/// coded slot the model has; PayFlex's own document names no other. Only the workmanship line carries it: PayFlex prints
/// the reason once for every line that does, and the gold has no special base to give a reason for. The invoice's tax
/// total has a subtotal per line, both coded — a 0% one without a reason is refused ("vergi muafiyeti girilmelidir",
/// 1050). Taken by the test service in this shape (2026-10-02).</para>
/// <para>PayFlex numbers the invoice from the prefix (<c>ID</c> left empty) and the ETTN is ours: this attempt's track
/// number, so a resend of the same attempt is refused by GİB as a duplicate rather than issued twice.</para>
/// <para>Times are the shop's clock, as the invoice prints them.</para>
/// </remarks>
internal static class PayFlexContractMapper
{
    private const string Currency = "TRY";

    /// <summary>GİB's tax scheme for VAT.</summary>
    private const string VatSchemeCode = "0015";

    private const string VatSchemeName = "KDV";

    /// <summary>The invoice type: special base (<c>OZELMATRAH</c>).</summary>
    private const int SpecialBaseInvoiceType = 6;

    /// <summary>
    /// The scenario: basic. For an e-Arşiv invoice PayFlex makes it <c>EARSIVFATURA</c> itself — sent as 1 with the e-Arşiv
    /// membership, it prints "Senaryo: EARSIVFATURA"; sent as 5, the value its own listings show, it is refused ("Lütfen
    /// geçerli bir ProfileID giriniz", test environment, 2026-10-01).
    /// </summary>
    private const int BasicScenario = 1;

    /// <summary>
    /// The sender alias an e-Arşiv invoice goes out under — e-Arşiv has no GİB mailbox; the shop's sender unit is the
    /// e-Fatura one. Read from the test institution's own e-Arşiv invoices; PayFlex refuses another
    /// ("Gönderici Etiketi hatalı girilmiştir").
    /// </summary>
    private const string EArchiveSenderAlias = "earchive";

    /// <summary>UN/ECE unit code for "piece".</summary>
    private const string PieceUnit = "C62";

    public static RequestHeader Header(PayFlexCredentials credentials) =>
        new()
        {
            InstitutionId = credentials.InstitutionId,
            Username = credentials.Username,
            Password = credentials.Password,
        };

    /// <summary>The track number as PayFlex is sent it — 32 hex digits, no dashes.</summary>
    public static string Track(Guid trackNumber) => trackNumber.ToString("N");

    public static SendInvoicesRequest ToSendRequest(PayFlexCredentials credentials, PayFlexInvoice invoice) =>
        new()
        {
            Header = Header(credentials),
            AcceptanceDateTime = invoice.IssuedAt.AtShop().DateTime,
            Invoices = [new OutgoingInvoice { Header = InvoiceHeader(invoice), Body = Body(invoice) }],
        };

    private static OutgoingInvoiceHeader InvoiceHeader(PayFlexInvoice invoice)
    {
        var eArchive = invoice.Kind == InvoiceKind.EArchive;
        return new OutgoingInvoiceHeader
        {
            TrackNumber = Track(invoice.TrackNumber),
            ReceiverIdentityNumber = invoice.Buyer.IdentityNumber,
            ReceiverAlias = eArchive ? null : invoice.ReceiverAlias,
            SenderAlias = eArchive ? EArchiveSenderAlias : invoice.SenderAlias,
            InvoiceNumberPrefix = invoice.Prefix,
            InvoiceMembershipType = eArchive ? 2 : 1,
            InvoiceTypeCode = SpecialBaseInvoiceType,
            // An internet sale names the site and the payment; an e-Fatura between companies is a normal sale.
            InvoiceSaleType = eArchive ? 2 : 1,
            OnlineSaleInfo = invoice.OnlineSale is { } sale
                ? new OnlineSaleInfo
                {
                    WebAddress = sale.WebAddress,
                    PaymentType = sale.PaymentType,
                    PaymentDate = sale.PaymentDate.AtShop().DateTime,
                    PaymentAgent = sale.PaymentAgent,
                    OtherExplanations = sale.OtherExplanation,
                    ShippingInfo = Shipping(sale.Carrier, sale.ShippedAt),
                }
                : null,
            // Paper unless it is mailed to a real buyer — never outside live invoicing.
            InvoiceSendType = invoice.SendByEmail ? 1 : 2,
            InvoiceMailList = invoice.SendByEmail ? [invoice.Buyer.Email!] : null,
            IsDraft = false,
            IsOverrideWithRetry = false,
            IsWayBill = false,
        };
    }

    private static InvoiceBody Body(PayFlexInvoice invoice) =>
        new()
        {
            ProfileID = BasicScenario,
            CopyIndicator = false,
            UUID = invoice.TrackNumber,
            IssueDateTime = invoice.IssuedAt.AtShop().DateTime,
            InvoiceTypeCode = SpecialBaseInvoiceType,
            DocumentCurrencyCode = Currency,
            Notes = NotesOf(invoice),
            OrderReference = new OrderReference { ID = invoice.OrderNumber, IssueDate = invoice.OrderedAt.AtShop().DateTime },
            AccountingSupplierParty = new SupplierParty { Party = Seller(invoice.Seller) },
            AccountingCustomerParty = new CustomerParty { Party = Buyer(invoice.Buyer) },
            InvoiceLine = [.. invoice.Plan.Lines.Select(line => Line(line, invoice.Plan.Scheme))],
            TaxTotal =
            [
                new TaxTotal
                {
                    TaxAmount = Money(invoice.Plan.Vat),
                    TaxSubtotal = [.. invoice.Plan.Lines.Select(line => Subtotal(line, invoice.Plan.Scheme, coded: true))],
                },
            ],
            LegalMonetaryTotal = new MonetaryTotal
            {
                LineExtensionAmount = Money(invoice.Plan.TaxExclusive),
                TaxExclusiveAmount = Money(invoice.Plan.TaxExclusive),
                TaxInclusiveAmount = Money(invoice.Plan.Total),
                AllowanceTotalAmount = Money(0m),
                PayableAmount = Money(invoice.Plan.Total),
            },
        };

    /// <summary>The order's number, and what it sold: the lines say gold and workmanship, the note names the products.</summary>
    private static string[] NotesOf(PayFlexInvoice invoice) =>
        InvoicedItem.Describe(invoice.Plan.Items) is { } products
            ? [$"Sipariş No: {invoice.OrderNumber}", $"Ürünler: {products}"]
            : [$"Sipariş No: {invoice.OrderNumber}"];

    /// <summary>One of the two lines, a single piece at its whole amount.</summary>
    private static WireInvoiceLine Line(InvoiceLine line, TaxScheme scheme) =>
        new()
        {
            InvoicedQuantityUnitCode = PieceUnit,
            InvoicedQuantityValue = 1m,
            Price = Money(line.Amount),
            LineExtensionAmount = Money(line.Amount),
            Item = new Item { Name = line.Name },
            TaxTotal = new TaxTotal
            {
                TaxAmount = Money(line.Vat),
                TaxSubtotal = [Subtotal(line, scheme, coded: line.Kind == InvoiceLineKind.Labor)],
            },
        };

    /// <summary>A line's VAT: its special base, its rate and the VAT on it — under code 805 when <paramref name="coded"/>.</summary>
    private static TaxSubtotal Subtotal(InvoiceLine line, TaxScheme scheme, bool coded) =>
        new()
        {
            TaxableAmount = Money(line.TaxableAmount),
            TaxAmount = Money(line.Vat),
            Percent = line.VatPercent,
            TaxCategorySchemeCode = VatSchemeCode,
            TaxCategorySchemeName = VatSchemeName,
            TaxCategoryExemptionReasonCode = coded ? scheme.SpecialBaseCode() : null,
            TaxCategoryExemptionReason = coded ? scheme.SpecialBaseReason() : null,
        };

    private static Party Seller(SellerIdentity seller) =>
        new()
        {
            PartyName = seller.Title,
            PartyIdentifications = [Identification(seller.TaxNumber)],
            PartyTax = seller.TaxOffice,
            // A sole trader taxed under a TCKN is a person on the invoice too.
            Person = InvoiceParty.IsPerson(seller.TaxNumber) ? PersonOf(seller.Title) : null,
            PostalAddress = Address(seller.AddressLine, seller.District, seller.City, "Türkiye"),
            Contact = new Contact { Telephone = seller.Phone, ElectronicMail = seller.Email },
            WebsiteURI = seller.WebAddress,
        };

    private static Party Buyer(InvoiceBuyer buyer) =>
        new()
        {
            PartyName = buyer.Title,
            PartyIdentifications = [Identification(buyer.IdentityNumber)],
            PartyTax = buyer.TaxOffice,
            // A TCKN names a person, whatever title they bill under — a sole trader buying, as the seller above.
            Person = buyer.IsPerson ? new Person { FirstName = buyer.FirstName, FamilyName = buyer.FamilyName } : null,
            PostalAddress = Address(buyer.AddressLine, buyer.District, buyer.City, buyer.Country),
            Contact = new Contact { Telephone = buyer.Phone, ElectronicMail = buyer.Email },
        };

    /// <summary>A VKN is ten digits, a TCKN eleven: the first identification names which.</summary>
    private static PartyIdentification Identification(string number) =>
        new() { SchemeID = InvoiceParty.SchemeOf(number), Value = number };

    private static Person PersonOf(string fullName)
    {
        var (first, family) = InvoiceParty.SplitName(fullName);
        return new Person { FirstName = first, FamilyName = family };
    }

    private static Address Address(string line, string district, string city, string country) =>
        new()
        {
            StreetName = line,
            CitySubdivisionName = district,
            CityName = city,
            Country = new Country
            {
                Name = country,
                IdentificationCode = country is "Türkiye" or "Turkey" or "TR" ? "TR" : null,
            },
        };

    /// <summary>The carrier: a company (VKN) by its title, a person (TCKN) by first and family name.</summary>
    private static OnlineSaleShippingInfo Shipping(ShippingCarrier carrier, DateTimeOffset shippedAt)
    {
        var isPerson = InvoiceParty.IsPerson(carrier.TaxNumber);
        var person = isPerson ? PersonOf(carrier.Title) : null;
        return new OnlineSaleShippingInfo
        {
            AgentType = isPerson ? 1 : 2,
            AgentName = person?.FirstName ?? carrier.Title,
            AgentSurName = person?.FamilyName,
            AgentIdentification = carrier.TaxNumber,
            ShippingDate = shippedAt.AtShop().DateTime,
        };
    }

    private static Amount Money(decimal value) => new() { Value = value, CurrencyCode = Currency };
}
