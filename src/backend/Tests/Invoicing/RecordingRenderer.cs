using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Invoicing.Common;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>The demo's renderer, keeping what it was asked to draw.</summary>
internal sealed class RecordingRenderer : IDemoInvoiceRenderer
{
    public DemoInvoice? Drawn { get; private set; }

    public byte[] Render(DemoInvoice invoice)
    {
        Drawn = invoice;
        return "%PDF-1.7 demo"u8.ToArray();
    }
}
