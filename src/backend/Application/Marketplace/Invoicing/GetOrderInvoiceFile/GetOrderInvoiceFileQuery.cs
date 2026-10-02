using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.GetOrderInvoiceFile;

/// <summary>The PDF of the order's invoice from KuyumSmart.</summary>
/// <remarks>
/// Made on request and never stored — it carries the buyer's identity. A demo invoice is drawn here, from what was issued
/// and the buyer as ikas has them now; a PayFlex one is fetched from PayFlex.
/// </remarks>
public sealed record GetOrderInvoiceFileQuery(string OrderId) : IQuery<OrderInvoiceFile>, ITenantScoped;

internal sealed class GetOrderInvoiceFileQueryHandler(
    OrderInvoiceIssuer issuer,
    IkasCredentialsReader credentialsReader,
    IIkasClient ikas,
    IPayFlexClient payFlex,
    IDemoInvoiceRenderer renderer,
    ICurrentUser currentUser
) : IQueryHandler<GetOrderInvoiceFileQuery, OrderInvoiceFile>
{
    public async Task<Result<OrderInvoiceFile>> Handle(GetOrderInvoiceFileQuery request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        var settings = await issuer.SettingsAsync(tenantId, cancellationToken) ?? new InvoicingSettings();

        var invoice = await issuer.FindAsync(tenantId, request.OrderId, settings.Mode, cancellationToken);
        if (invoice is null)
            return Result.Failure<OrderInvoiceFile>(InvoicingErrors.NotInvoiced);

        var content = invoice.Mode == InvoicingMode.Simulation
            ? await DrawDemoAsync(tenantId, invoice, cancellationToken)
            : await FetchAsync(tenantId, settings, invoice, cancellationToken);

        return content.IsFailure
            ? Result.Failure<OrderInvoiceFile>(content.Error)
            : new OrderInvoiceFile(content.Value, $"{invoice.InvoiceNumber ?? invoice.OrderNumber}.pdf");
    }

    private async Task<Result<byte[]>> DrawDemoAsync(int tenantId, OrderInvoice invoice, CancellationToken cancellationToken)
    {
        if (invoice.Status != OrderInvoiceStatus.Issued)
            return Result.Failure<byte[]>(InvoicingErrors.FileUnavailable);

        var credentials = await credentialsReader.ReadAsync(tenantId, cancellationToken);
        if (credentials.IsFailure)
            return Result.Failure<byte[]>(credentials.Error);

        var order = await ikas.GetInvoiceSourceAsync(credentials.Value, invoice.ExternalOrderId, cancellationToken);
        if (order.IsFailure)
            return Result.Failure<byte[]>(order.Error);

        return renderer.Render(
            new DemoInvoice(
                invoice.InvoiceNumber!,
                invoice.IssuedAt!.Value,
                invoice.Kind,
                invoice.OrderNumber,
                order.Value.OrderedAt,
                invoice.Seller,
                invoice.Carrier,
                OrderInvoiceDraft.BuyerOf(order.Value),
                invoice.Lines,
                invoice.Items,
                invoice.Total,
                invoice.LaborSharePercent,
                invoice.SpecialBase,
                invoice.VatAmount
            )
        );
    }

    private async Task<Result<byte[]>> FetchAsync(
        int tenantId,
        InvoicingSettings settings,
        OrderInvoice invoice,
        CancellationToken cancellationToken
    )
    {
        if (invoice.Status is not (OrderInvoiceStatus.Sent or OrderInvoiceStatus.Issued))
            return Result.Failure<byte[]>(InvoicingErrors.FileUnavailable);

        if (issuer.EnsureAllowed(invoice.Mode) is { IsFailure: true } locked)
            return Result.Failure<byte[]>(locked.Error);

        var credentials = issuer.OpenPayFlex(tenantId, settings, invoice.Mode);
        return credentials.IsFailure
            ? Result.Failure<byte[]>(credentials.Error)
            : await payFlex.DownloadPdfAsync(credentials.Value, invoice.TrackNumber, cancellationToken);
    }
}
