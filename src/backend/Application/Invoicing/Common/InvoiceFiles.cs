using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>What an invoice's row does not keep about its sale: who it was made to, and when.</summary>
public sealed record SaleParty(InvoiceBuyer Buyer, DateTimeOffset SoldAt);

/// <summary>An invoice's PDF, made on request and never stored — it carries the buyer's identity.</summary>
/// <remarks>
/// A PayFlex invoice is fetched from PayFlex, which renders its own. A demo invoice is drawn here, from what was issued
/// and the buyer as they are read just now — the row keeps no one's identity to draw them from.
/// </remarks>
public sealed class InvoiceFiles(
    InvoicingSettingsService invoicingSettings,
    IPayFlexClient payFlex,
    IDemoInvoiceRenderer renderer
)
{
    /// <param name="readParty">
    /// Reads the buyer and the day of the sale from where the sale was made. Asked only for a demo invoice: for any
    /// other, nothing about the buyer is read at all.
    /// </param>
    public async Task<Result<InvoiceFile>> ReadAsync(
        int tenantId,
        InvoicingSettings settings,
        Invoice invoice,
        Func<CancellationToken, Task<Result<SaleParty>>> readParty,
        CancellationToken cancellationToken
    )
    {
        var content =
            invoice.Mode == InvoicingMode.Simulation
                ? await DrawDemoAsync(invoice, readParty, cancellationToken)
                : await FetchAsync(tenantId, settings, invoice, cancellationToken);

        return content.IsFailure
            ? Result.Failure<InvoiceFile>(content.Error)
            : new InvoiceFile(content.Value, $"{invoice.InvoiceNumber ?? invoice.SourceNumber}.pdf");
    }

    private async Task<Result<byte[]>> DrawDemoAsync(
        Invoice invoice,
        Func<CancellationToken, Task<Result<SaleParty>>> readParty,
        CancellationToken cancellationToken
    )
    {
        if (invoice.Status != InvoiceStatus.Issued)
            return Result.Failure<byte[]>(InvoicingErrors.FileUnavailable);

        var party = await readParty(cancellationToken);
        if (party.IsFailure)
            return Result.Failure<byte[]>(party.Error);

        return renderer.Render(
            new DemoInvoice(
                invoice.InvoiceNumber!,
                invoice.IssuedAt!.Value,
                invoice.Kind,
                invoice.SourceKind,
                invoice.NumberOnInvoice,
                party.Value.SoldAt,
                invoice.Seller,
                invoice.Carrier,
                party.Value.Buyer,
                invoice.Plan
            )
        );
    }

    private async Task<Result<byte[]>> FetchAsync(
        int tenantId,
        InvoicingSettings settings,
        Invoice invoice,
        CancellationToken cancellationToken
    )
    {
        if (invoice.Status is not (InvoiceStatus.Sent or InvoiceStatus.Issued))
            return Result.Failure<byte[]>(InvoicingErrors.FileUnavailable);

        if (invoicingSettings.EnsureAllowed(invoice.Mode) is { IsFailure: true } locked)
            return Result.Failure<byte[]>(locked.Error);

        var credentials = invoicingSettings.OpenPayFlex(tenantId, settings, invoice);
        return credentials.IsFailure
            ? Result.Failure<byte[]>(credentials.Error)
            : await payFlex.DownloadPdfAsync(credentials.Value, invoice.TrackNumber, cancellationToken);
    }
}
