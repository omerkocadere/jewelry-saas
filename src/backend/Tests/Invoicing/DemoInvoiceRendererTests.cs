using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Infrastructure.Services.Invoicing;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// The demo invoice is set in the typeface the app ships, not one the host happens to have, so it draws on a machine
/// with no fonts of its own — a Linux container, the CI runner. Every other test fakes its renderer, which is how a
/// missing system font could reach it unseen.
/// </summary>
public class DemoInvoiceRendererTests
{
    [Fact]
    public void ADemoInvoiceIsDrawnAsAPdf_WhateverFontsTheHostHas()
    {
        var plan = StandardPlan.From(
            20m,
            [
                new InvoicedItem
                {
                    Name = "14 Ayar Bileklik",
                    Quantity = 1m,
                    Total = 12_000m,
                },
            ]
        );
        var buyer = new InvoiceBuyer(
            "12345678901",
            null,
            "Ayşe",
            "Yılmaz",
            null,
            "Bağdat Cad. 10",
            "Kadıköy",
            "İstanbul",
            "Türkiye",
            null,
            null
        );
        var invoice = new DemoInvoice(
            "DEMO-1001",
            Now,
            InvoiceKind.EArchive,
            InvoiceSourceKind.ChannelOrder,
            "1001",
            Now.AddHours(-1),
            Seller,
            Carrier,
            buyer,
            plan
        );

        var pdf = new DemoInvoiceRenderer().Render(invoice);

        Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);
    }
}
