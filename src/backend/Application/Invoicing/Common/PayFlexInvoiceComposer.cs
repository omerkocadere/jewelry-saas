using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>An order's claimed invoice put into PayFlex's terms — and, outside live invoicing, made harmless.</summary>
/// <remarks>
/// <para><b>A test invoice reaches no real person.</b> It is never e-mailed or texted, and anyone a TCKN names — a
/// person, or a sole trader billed under one — is replaced by GİB's unidentified person ("TEST ALICI", 11111111111) with
/// only the city and district kept: the test environment is PayFlex's, not ours, and a TCKN has no business there. A
/// company's VKN is a legal person's, not personal data, and goes as it is: the e-Fatura path is tested against its real
/// registration.</para>
/// <para>Pure: what it builds depends on its arguments alone.</para>
/// </remarks>
public static class PayFlexInvoiceComposer
{
    public static PayFlexInvoice Compose(
        Invoice invoice,
        OrderInvoiceDraft draft,
        PayFlexAccount account,
        IkasInvoiceSource order,
        string? receiverAlias,
        DateTimeOffset now
    )
    {
        var live = account.Environment == PayFlexEnvironment.Live;
        var buyer = BuyerFor(draft.Buyer, account.Environment);

        return new PayFlexInvoice(
            invoice.TrackNumber,
            invoice.Kind,
            invoice.Kind == InvoiceKind.EInvoice ? account.EInvoicePrefix : account.EArchivePrefix,
            account.SenderAlias,
            invoice.Kind == InvoiceKind.EInvoice ? receiverAlias : null,
            now,
            invoice.OrderNumber,
            order.OrderedAt,
            invoice.Seller,
            buyer,
            invoice.Kind == InvoiceKind.EArchive ? OnlineSaleOf(order, invoice.Seller, invoice.Carrier, now) : null,
            invoice.Plan,
            SendByEmail: live && buyer.Email is not null
        );
    }

    /// <summary>
    /// The buyer as PayFlex hears of them in <paramref name="environment"/> — from the first question, whether they take
    /// e-Fatura, to the invoice itself: as they are for a live one, anyone a TCKN names replaced for a test one.
    /// </summary>
    public static InvoiceBuyer BuyerFor(InvoiceBuyer buyer, PayFlexEnvironment environment) =>
        environment == PayFlexEnvironment.Live || !buyer.IsPerson ? buyer : StandIn(buyer);

    /// <summary>GİB's unidentified person in place of a real one: only where they are stays.</summary>
    public static InvoiceBuyer StandIn(InvoiceBuyer person) =>
        new(
            InvoiceBuyer.UnidentifiedPerson,
            Title: null,
            "TEST",
            "ALICI",
            TaxOffice: null,
            "-",
            person.District,
            person.City,
            person.Country,
            Email: null,
            Phone: null
        );

    /// <summary>
    /// How the order was paid, in PayFlex's words. The first payment decides — ikas records one per order but for split
    /// payments, where the card one comes first. Anything this side does not know is DIGER, with ikas's own name for it.
    /// </summary>
    public static OnlineSale OnlineSaleOf(
        IkasInvoiceSource order,
        SellerIdentity seller,
        ShippingCarrier carrier,
        DateTimeOffset shippedAt
    )
    {
        var payment = order.Payments.FirstOrDefault();
        var type = payment?.Type switch
        {
            "CREDIT_CARD" or "DEBIT_CARD" => "KREDIKARTI/BANKAKARTI",
            "CASH_ON_DELIVERY" or "CREDIT_CARD_ON_DELIVERY" => "KAPIDAODEME",
            "MONEY_ORDER" or "BANK_REDIRECT" or "BANK_TRANSFER" => "EFT/HAVALE",
            "APP_PAYMENT" or "WALLET" => "ODEMEARACISI",
            _ => "DIGER",
        };

        return new OnlineSale(
            seller.WebAddress,
            type,
            order.OrderedAt,
            payment?.GatewayName,
            type == "DIGER" ? payment?.Type ?? "Diğer" : null,
            carrier,
            shippedAt
        );
    }
}
