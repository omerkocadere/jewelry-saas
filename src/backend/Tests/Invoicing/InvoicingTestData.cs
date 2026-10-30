using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>A tenant ready to invoice, and an ikas order as it comes to be invoiced — the defaults each test starts from.</summary>
internal static class InvoicingTestData
{
    public static readonly DateTimeOffset Now = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);

    public static readonly SellerIdentity Seller = new()
    {
        Title = "Altın Kuyumculuk",
        TaxNumber = "1234567890",
        TaxOffice = "Kadıköy",
        AddressLine = "Moda Cad. 1",
        District = "Kadıköy",
        City = "İstanbul",
        Email = "dukkan@altin.example",
        WebAddress = "www.altin.example",
    };

    public static readonly ShippingCarrier Carrier = new()
    {
        Title = "Yurtiçi Kargo Servisi A.Ş.",
        TaxNumber = "9860008925",
    };

    /// <summary>The prefixes PayFlex's own test institution has: ARI for internet sales, KGA for the counter, KGF for e-Fatura.</summary>
    public static PayFlexAccount Account(PayFlexEnvironment environment = PayFlexEnvironment.Test) =>
        new(environment, 4242, "kuyumcu", "ARI", "KGA", "KGF", "defaultgb", "defaultea");

    /// <summary>20% workmanship, the seller set, in the demo.</summary>
    public static InvoicingSettings Settings(decimal laborSharePercent = 20m)
    {
        var settings = new InvoicingSettings();
        settings.UpdateRule(laborSharePercent, TaxSchemes.DefaultOnlineItemName, Seller, Carrier);
        return settings;
    }

    public static IkasAddressDto Address(
        string? company = null,
        string? taxNumber = null,
        string? identityNumber = "12345678901",
        string? firstName = "Ayşe",
        string? lastName = "Yılmaz"
    ) =>
        new(
            firstName,
            lastName,
            company,
            taxNumber,
            taxNumber is null ? null : "Beşiktaş",
            identityNumber,
            "05320000000",
            "Bağdat Cad. 10",
            "Daire 3",
            "34000",
            "Kadıköy",
            "İstanbul",
            null,
            "Türkiye"
        );

    /// <summary>A paid 10.000 TL order with one bracelet on it, billed to a person.</summary>
    public static IkasInvoiceSource Order(
        string id = "o-1",
        decimal total = 10_000m,
        string status = "CREATED",
        string? paymentStatus = "PAID",
        string? packageStatus = "DELIVERED",
        DateTimeOffset? cancelledAt = null,
        int invoiceCount = 0,
        string currency = "TRY",
        IkasAddressDto? billing = null,
        IReadOnlyList<IkasPaymentDto>? payments = null,
        DateTimeOffset? orderedAt = null,
        DateTimeOffset? paidAt = null
    ) =>
        new(
            id,
            "1001",
            orderedAt ?? Now.AddHours(-1),
            paidAt,
            cancelledAt,
            status,
            paymentStatus,
            packageStatus,
            total,
            currency,
            new IkasCustomerDto("Ayşe Yılmaz", "ayse@example.com", "05320000000"),
            billing ?? Address(),
            null,
            [new IkasInvoiceSourceLine("14 Ayar Bileklik", 1m, "DELIVERED")],
            payments ?? [new IkasPaymentDto("CREDIT_CARD", "iyzico", total)],
            invoiceCount
        );
}
