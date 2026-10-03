using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.GetOrderInvoiceFile;

/// <summary>The PDF of the order's invoice from KuyumSmart.</summary>
/// <remarks>
/// Made on request and never stored — it carries the buyer's identity. A demo invoice is drawn here, from what was issued
/// and the buyer as ikas has them now; a PayFlex one is fetched from PayFlex.
/// </remarks>
public sealed record GetOrderInvoiceFileQuery(string OrderId) : IQuery<InvoiceFile>, ITenantScoped;

internal sealed class GetOrderInvoiceFileQueryHandler(
    InvoiceIssuer issuer,
    IPayFlexClient payFlex,
    IDemoInvoiceRenderer renderer,
    ICurrentUser currentUser
) : IQueryHandler<GetOrderInvoiceFileQuery, InvoiceFile>
{
    public async Task<Result<InvoiceFile>> Handle(GetOrderInvoiceFileQuery request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        var settings = await issuer.SettingsOrDefaultAsync(tenantId, cancellationToken);

        var invoice = await issuer.FindAsync(tenantId, request.OrderId, settings.Mode, cancellationToken);
        if (invoice is null)
            return Result.Failure<InvoiceFile>(InvoicingErrors.NotInvoiced);

        var content = invoice.Mode == InvoicingMode.Simulation
            ? await DrawDemoAsync(tenantId, invoice, cancellationToken)
            : await FetchAsync(tenantId, settings, invoice, cancellationToken);

        return content.IsFailure
            ? Result.Failure<InvoiceFile>(content.Error)
            : new InvoiceFile(content.Value, $"{invoice.InvoiceNumber ?? invoice.SourceNumber}.pdf");
    }

    private async Task<Result<byte[]>> DrawDemoAsync(int tenantId, Invoice invoice, CancellationToken cancellationToken)
    {
        if (invoice.Status != InvoiceStatus.Issued)
            return Result.Failure<byte[]>(InvoicingErrors.FileUnavailable);

        var order = await issuer.ReadOrderAsync(tenantId, invoice.ExternalOrderId!, cancellationToken);
        if (order.IsFailure)
            return Result.Failure<byte[]>(order.Error);

        return renderer.Render(
            new DemoInvoice(
                invoice.InvoiceNumber!,
                invoice.IssuedAt!.Value,
                invoice.Kind,
                invoice.SourceNumber,
                order.Value.OrderedAt,
                invoice.Seller,
                invoice.Carrier,
                OrderInvoiceDraft.BuyerOf(order.Value),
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

        if (issuer.EnsureAllowed(invoice.Mode) is { IsFailure: true } locked)
            return Result.Failure<byte[]>(locked.Error);

        var credentials = issuer.OpenPayFlex(tenantId, settings, invoice);
        return credentials.IsFailure
            ? Result.Failure<byte[]>(credentials.Error)
            : await payFlex.DownloadPdfAsync(credentials.Value, invoice.TrackNumber, cancellationToken);
    }
}
