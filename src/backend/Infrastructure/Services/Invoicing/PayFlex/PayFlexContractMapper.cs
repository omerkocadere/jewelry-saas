using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Infrastructure.Services.Invoicing.PayFlex.Generated;
using InvoiceLine = KuyumSmart.Domain.Invoicing.InvoiceLine;
using TaxScheme = KuyumSmart.Domain.Invoicing.TaxScheme;
using WireInvoiceLine = KuyumSmart.Infrastructure.Services.Invoicing.PayFlex.Generated.InvoiceLine;

namespace KuyumSmart.Infrastructure.Services.Invoicing.PayFlex;

/// <summary>Our invoice in PayFlex's object model (<c>SendInvoices</c>, ClientInterface).</summary>
/// <remarks>
/// <para><b>A special-base invoice is two lines under its code</b> (<see cref="TaxSchemes"/>: 805 for gold, 808 for
/// silver): the metal at 0%, the workmanship at its rate on all of it — invoice type 6, <c>OZELMATRAH</c>. The code goes
/// in <c>TaxCategoryExemptionReasonCode</c>, the one coded slot the model has; PayFlex's own document names no other.
/// Only the workmanship line carries it: PayFlex prints the reason once for every line that does, and the metal has no
/// special base to give a reason for. The invoice's tax total has a subtotal per rate, each coded — a 0% one without a
/// reason is refused ("vergi muafiyeti girilmelidir", 1050). Taken by the test service in this shape, for 805 on an
/// internet sale at 20% (2026-10-02); 808, another rate and a counter sale are the same shape, not yet sent.</para>
/// <para><b>An online order's gold is the same two lines as an exemption</b> — type 4, <c>ISTISNA</c>: the metal at 0%
/// under 230, which is the 0% subtotal's reason, and the workmanship at its rate with none; both lines named for the
/// product (<see cref="TaxSchemes.LineNames"/>). Not yet sent to the test service.</para>
/// <para><b>A standard invoice is a sale</b> — type 1, <c>SATIS</c>: a line per piece, each taxed on all of it, with
/// nothing exempt and so no reason to give. Not yet sent to the test service.</para>
/// <para><b>Where it was sold decides what it refers to.</b> An online order's e-Arşiv invoice is an internet sale: it
/// names the site, the payment and the carrier, and refers to its order. A fiş's is a normal sale, and names its fiş in
/// a note.</para>
/// <para>PayFlex numbers the invoice from the prefix (<c>ID</c> left empty) and the ETTN is ours: this attempt's track
/// number, so a resend of the same attempt is refused by GİB as a duplicate rather than issued twice.</para>
/// <para>Times are the tenant's clock, as the invoice prints them.</para>
/// </remarks>
internal static class PayFlexContractMapper
{
    private const string Currency = "TRY";

    /// <summary>GİB's tax scheme for VAT.</summary>
    private const string VatSchemeCode = "0015";

    private const string VatSchemeName = "KDV";

    /// <summary>The invoice type: special base (<c>OZELMATRAH</c>).</summary>
    private const int SpecialBaseInvoiceType = 6;

    /// <summary>The invoice type: an exemption (<c>ISTISNA</c>).</summary>
    private const int ExemptionInvoiceType = 4;

    /// <summary>The invoice type: a sale taxed on all of it (<c>SATIS</c>).</summary>
    private const int SalesInvoiceType = 1;

    /// <summary>The sale type an e-Arşiv invoice declares: sold on the internet, with the site, payment and carrier it then has to name.</summary>
    private const int InternetSale = 2;

    /// <summary>The sale type of every other invoice: sold at the counter, or an e-Fatura between companies.</summary>
    private const int NormalSale = 1;

    /// <summary>
    /// The scenario: basic. For an e-Arşiv invoice PayFlex makes it <c>EARSIVFATURA</c> itself — sent as 1 with the e-Arşiv
    /// membership, it prints "Senaryo: EARSIVFATURA"; sent as 5, the value its own listings show, it is refused ("Lütfen
    /// geçerli bir ProfileID giriniz", test environment, 2026-10-01).
    /// </summary>
    private const int BasicScenario = 1;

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
            AcceptanceDateTime = invoice.IssuedAt.AtTenant().DateTime,
            Invoices = [new OutgoingInvoice { Header = InvoiceHeader(invoice), Body = Body(invoice) }],
        };

    /// <summary>
    /// The invoice a send would carry, header and body alike, asked to be rendered as <paramref name="viewContentType"/>
    /// instead — <c>PreviewInvoice</c> takes no number from the prefix (measured, PAYFLEX-EINVOICE-NOTES §9.0). Never
    /// with the buyer's mail list: a preview is no invoice, and that it mails nobody was never measured — the test
    /// service never mails.
    /// </summary>
    public static PreviewInvoiceRequest ToPreviewRequest(
        PayFlexCredentials credentials,
        PayFlexInvoice invoice,
        int viewContentType
    )
    {
        var unmailed = invoice with { SendByEmail = false };
        return new()
        {
            Header = Header(credentials),
            Invoice = new InvoiceToPreview { Header = InvoiceHeader(unmailed), Body = Body(unmailed) },
            ViewContentType = viewContentType,
        };
    }

    private static OutgoingInvoiceHeader InvoiceHeader(PayFlexInvoice invoice)
    {
        var eArchive = invoice.Kind == InvoiceKind.EArchive;
        return new OutgoingInvoiceHeader
        {
            TrackNumber = Track(invoice.TrackNumber),
            ReceiverIdentityNumber = invoice.Buyer.IdentityNumber,
            ReceiverAlias = eArchive ? null : invoice.ReceiverAlias,
            SenderAlias = invoice.SenderAlias,
            InvoiceNumberPrefix = invoice.Prefix,
            InvoiceMembershipType = eArchive ? 2 : 1,
            InvoiceTypeCode = TypeOf(invoice.Plan),
            // An internet sale is one that has its site, payment and carrier to name: an online order's e-Arşiv invoice,
            // and no other.
            InvoiceSaleType = invoice.OnlineSale is null ? NormalSale : InternetSale,
            OnlineSaleInfo = invoice.OnlineSale is { } sale
                ? new OnlineSaleInfo
                {
                    WebAddress = sale.WebAddress,
                    PaymentType = sale.PaymentType,
                    PaymentDate = sale.PaymentDate.AtTenant().DateTime,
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
            IssueDateTime = invoice.IssuedAt.AtTenant().DateTime,
            InvoiceTypeCode = TypeOf(invoice.Plan),
            DocumentCurrencyCode = Currency,
            Notes = NotesOf(invoice),
            // An order is referred to as one. A fiş is not an order: it is named in the note.
            OrderReference =
                invoice.Source == InvoiceSourceKind.ChannelOrder
                    ? new OrderReference
                    {
                        ID = invoice.NumberOnInvoice,
                        IssueDate = invoice.SoldAt.AtTenant().DateTime,
                    }
                    : null,
            AccountingSupplierParty = new SupplierParty { Party = Seller(invoice.Seller) },
            AccountingCustomerParty = new CustomerParty { Party = Buyer(invoice.Buyer) },
            InvoiceLine = [.. invoice.Plan.Lines.Select(line => Line(line, invoice.Plan.Scheme))],
            TaxTotal =
            [
                new TaxTotal
                {
                    TaxAmount = Money(invoice.Plan.Vat),
                    // One subtotal per rate, as GİB adds an invoice up — however many lines carry the rate.
                    TaxSubtotal =
                    [
                        .. invoice
                            .Plan.Lines.GroupBy(line => line.VatPercent)
                            .Select(rate =>
                                Subtotal(
                                    rate.Sum(line => line.TaxableAmount),
                                    rate.Sum(line => line.Vat),
                                    rate.Key,
                                    invoice.Plan.Scheme,
                                    coded: invoice.Plan.Scheme.CodesSubtotal(rate.Key)
                                )
                            ),
                    ],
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

    /// <summary>The invoice type its plan makes it: a special-base one for gold and silver, an exemption for an online order's gold, a sale for anything else.</summary>
    private static int TypeOf(InvoicePlan plan) =>
        plan.Scheme.InvoiceTypeOf() switch
        {
            InvoiceType.SpecialBase => SpecialBaseInvoiceType,
            InvoiceType.Exemption => ExemptionInvoiceType,
            _ => SalesInvoiceType,
        };

    /// <summary>
    /// The order's number or the fiş's — and, where the lines say only metal and workmanship, what was sold. A standard
    /// invoice's lines are the pieces themselves, and the note does not list them again.
    /// </summary>
    private static string[] NotesOf(PayFlexInvoice invoice)
    {
        var source = invoice.Source == InvoiceSourceKind.ChannelOrder ? "Sipariş No" : "Fiş No";
        var number = $"{source}: {invoice.NumberOnInvoice}";

        return invoice.Plan.Scheme.IsSpecialBase() && InvoicedItem.Describe(invoice.Plan.Items) is { } products
            ? [number, $"Ürünler: {products}"]
            : [number];
    }

    /// <summary>One line, a single piece at its whole amount.</summary>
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
                TaxSubtotal =
                [
                    Subtotal(
                        line.TaxableAmount,
                        line.Vat,
                        line.VatPercent,
                        scheme,
                        coded: scheme.CarriesReason(line.Kind)
                    ),
                ],
            },
        };

    /// <summary>
    /// VAT at one rate: what it is charged on, the rate and the VAT — under the scheme's code (a special base's or an
    /// exemption's) when <paramref name="coded"/>. A standard sale has no code, and is never coded whatever is asked.
    /// </summary>
    private static TaxSubtotal Subtotal(decimal taxable, decimal vat, decimal percent, TaxScheme scheme, bool coded) =>
        new()
        {
            TaxableAmount = Money(taxable),
            TaxAmount = Money(vat),
            Percent = percent,
            TaxCategorySchemeCode = VatSchemeCode,
            TaxCategorySchemeName = VatSchemeName,
            TaxCategoryExemptionReasonCode = coded ? scheme.ReasonCode() : null,
            TaxCategoryExemptionReason = coded ? scheme.ReasonText() : null,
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
            // A tenant that only sells over the counter has no site to name.
            WebsiteURI = seller.HasWebAddress ? seller.WebAddress : null,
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
            ShippingDate = shippedAt.AtTenant().DateTime,
        };
    }

    private static Amount Money(decimal value) => new() { Value = value, CurrencyCode = Currency };
}
