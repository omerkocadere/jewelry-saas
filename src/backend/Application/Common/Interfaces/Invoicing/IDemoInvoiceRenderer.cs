using KuyumSmart.Application.Marketplace.Invoicing.Common;

namespace KuyumSmart.Application.Common.Interfaces.Invoicing;

/// <summary>Draws a demo invoice as a PDF — watermarked on every page, so it can never pass for a real one.</summary>
/// <remarks>Drawn on request and never stored: it carries the buyer's identity, which is not ours to keep.</remarks>
public interface IDemoInvoiceRenderer
{
    byte[] Render(DemoInvoice invoice);
}
