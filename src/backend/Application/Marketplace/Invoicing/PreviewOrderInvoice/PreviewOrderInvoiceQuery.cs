using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.PreviewOrderInvoice;

/// <summary>The invoice an ikas order would get — figured from the order as ikas has it now, not issued.</summary>
/// <remarks>Refused with the reason an order gets no invoice: cancelled, already invoiced in ikas, settings unfinished.</remarks>
public sealed record PreviewOrderInvoiceQuery(string OrderId) : IQuery<OrderInvoicePreviewDto>, ITenantScoped;

internal sealed class PreviewOrderInvoiceQueryHandler(
    OrderInvoiceIssuer issuer,
    IkasCredentialsReader credentialsReader,
    IIkasClient ikas,
    ICurrentUser currentUser
) : IQueryHandler<PreviewOrderInvoiceQuery, OrderInvoicePreviewDto>
{
    public async Task<Result<OrderInvoicePreviewDto>> Handle(PreviewOrderInvoiceQuery request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        var settings = await issuer.SettingsAsync(tenantId, cancellationToken) ?? new InvoicingSettings();
        if (issuer.EnsureAllowed(settings.Mode) is { IsFailure: true } locked)
            return Result.Failure<OrderInvoicePreviewDto>(locked.Error);

        var credentials = await credentialsReader.ReadAsync(tenantId, cancellationToken);
        if (credentials.IsFailure)
            return Result.Failure<OrderInvoicePreviewDto>(credentials.Error);

        var order = await ikas.GetInvoiceSourceAsync(credentials.Value, request.OrderId, cancellationToken);
        if (order.IsFailure)
            return Result.Failure<OrderInvoicePreviewDto>(order.Error);

        var draft = OrderInvoiceDraft.Prepare(settings, order.Value);
        if (draft.IsFailure)
            return Result.Failure<OrderInvoicePreviewDto>(draft.Error);

        var (plan, buyer, isPaid) = draft.Value;
        return new OrderInvoicePreviewDto(
            settings.Mode,
            buyer.IsCompany,
            isPaid,
            InvoiceFiguresDto.Of(plan.Total, plan.LaborSharePercent, plan.SpecialBase, plan.Vat)
        );
    }
}
