using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.DeferOrderInvoice;

/// <summary>
/// The owner will not invoice an order left without an invoice now — "Şimdilik kesme" — and takes it off the list of such
/// orders. Nothing is settled: the order stays one that may be issued by hand, and the automatic run never tries it again.
/// </summary>
public sealed record DeferOrderInvoiceCommand(string OrderId) : ICommand<InvoiceStateDto>, ITenantScoped;

internal sealed class DeferOrderInvoiceCommandHandler(OrderInvoiceIssuer orders, ICurrentUser currentUser)
    : ICommandHandler<DeferOrderInvoiceCommand, InvoiceStateDto>
{
    public async Task<Result<InvoiceStateDto>> Handle(
        DeferOrderInvoiceCommand request,
        CancellationToken cancellationToken
    )
    {
        var invoice = await orders.FindInTenantModeAsync(
            currentUser.TenantId!.Value,
            request.OrderId,
            cancellationToken
        );
        if (invoice is null)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotInvoiced);
        if (!invoice.IsUnresolved || invoice.NeedsNoInvoice)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotDeferrable);

        invoice.Defer();
        return await orders.SaveChangeAsync(invoice, InvoicingErrors.NotDeferrable, cancellationToken);
    }
}
