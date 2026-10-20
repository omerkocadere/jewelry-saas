using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;

namespace KuyumSmart.Application.Marketplace.Invoicing.PreviewOrderInvoiceFile;

/// <summary>The PDF of the invoice an ikas order would get — as it would go out, not issued and given no number.</summary>
/// <param name="LaborSharePercent">The workmanship share to figure it at — 0 leaves the workmanship line off; left empty, the shop's own.</param>
/// <remarks>
/// Figured, routed and composed as the issue would (<see cref="InvoiceIssuer.PreviewAsync"/>), from the order as ikas has
/// it now. PayFlex renders it with the number blank and marked "SURETİR"; the demo draws it watermarked. Refused for
/// what the figures' preview is refused for, and for what PayFlex would refuse the send for. Made on request and never
/// stored — it carries the buyer's identity.
/// </remarks>
public sealed record PreviewOrderInvoiceFileQuery(string OrderId, decimal? LaborSharePercent = null)
    : IQuery<InvoiceFile>,
        ITenantScoped;

internal sealed class PreviewOrderInvoiceFileQueryHandler(
    InvoicingSettingsService invoicingSettings,
    OrderInvoiceIssuer orders,
    InvoiceIssuer issuer,
    ICurrentUser currentUser
) : IQueryHandler<PreviewOrderInvoiceFileQuery, InvoiceFile>
{
    public async Task<Result<InvoiceFile>> Handle(
        PreviewOrderInvoiceFileQuery request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;
        var settings = await invoicingSettings.FindOrDefaultAsync(tenantId, cancellationToken);
        if (invoicingSettings.EnsureAllowed(settings.Mode) is { IsFailure: true } locked)
            return Result.Failure<InvoiceFile>(locked.Error);

        var order = await orders.ReadOrderAsync(tenantId, request.OrderId, cancellationToken);
        if (order.IsFailure)
            return Result.Failure<InvoiceFile>(order.Error);

        var content = await issuer.PreviewAsync(
            settings,
            OrderInvoiceDraft.SourceOf(tenantId, order.Value),
            Figure,
            cancellationToken
        );
        return content.IsFailure
            ? Result.Failure<InvoiceFile>(content.Error)
            : new InvoiceFile(content.Value, $"{order.Value.OrderNumber}-onizleme.pdf");

        Result<InvoiceDraft> Figure()
        {
            var prepared = OrderInvoiceDraft.Prepare(settings, order.Value, request.LaborSharePercent);
            return prepared.IsFailure ? Result.Failure<InvoiceDraft>(prepared.Error) : prepared.Value.Invoice;
        }
    }
}
