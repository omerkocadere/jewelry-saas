using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.PreviewOrderInvoice;

/// <summary>The invoice an ikas order would get — figured from the order as ikas has it now, not issued.</summary>
/// <param name="LaborSharePercent">The workmanship share to figure it at — 0 leaves the workmanship line off; left empty, the tenant's own.</param>
/// <remarks>Refused with the reason an order gets no invoice: cancelled, already invoiced in ikas, settings unfinished.</remarks>
public sealed record PreviewOrderInvoiceQuery(string OrderId, decimal? LaborSharePercent = null)
    : IQuery<OrderInvoicePreviewDto>,
        ITenantScoped;

internal sealed class PreviewOrderInvoiceQueryHandler(
    InvoicingSettingsService invoicingSettings,
    OrderInvoiceIssuer orders,
    ICurrentUser currentUser
) : IQueryHandler<PreviewOrderInvoiceQuery, OrderInvoicePreviewDto>
{
    public async Task<Result<OrderInvoicePreviewDto>> Handle(
        PreviewOrderInvoiceQuery request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;
        var settings = await invoicingSettings.FindOrDefaultAsync(tenantId, cancellationToken);
        if (invoicingSettings.EnsureAllowed(settings.Mode) is { IsFailure: true } locked)
            return Result.Failure<OrderInvoicePreviewDto>(locked.Error);

        var order = await orders.ReadOrderAsync(tenantId, request.OrderId, cancellationToken);
        if (order.IsFailure)
            return Result.Failure<OrderInvoicePreviewDto>(order.Error);

        var prepared = OrderInvoiceDraft.Prepare(settings, order.Value, request.LaborSharePercent);
        if (prepared.IsFailure)
            return Result.Failure<OrderInvoicePreviewDto>(prepared.Error);

        var draft = prepared.Value;
        return new OrderInvoicePreviewDto(
            settings.Mode,
            PayFlexInvoiceComposer.MayTakeEInvoice(draft.Buyer, settings.Mode),
            draft.IsPaid,
            InvoiceFiguresDto.Of(draft.Plan)
        );
    }
}
