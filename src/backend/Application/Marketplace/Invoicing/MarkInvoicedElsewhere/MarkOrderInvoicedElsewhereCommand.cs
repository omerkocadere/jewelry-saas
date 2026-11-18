using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.MarkInvoicedElsewhere;

/// <summary>
/// The owner invoiced an order elsewhere — one refused by PayFlex, not invoiceable here, or held — and takes it off the
/// list of orders left without an invoice. The order is not invoiced from here while it stays so; a mark made by mistake is
/// taken back by <see cref="UndoInvoicedElsewhere.UndoOrderInvoicedElsewhereCommand"/>. An order ikas closed in part that
/// nothing here tried yet is first recorded as such (<see cref="OrderInvoiceIssuer.RecordPartlyClosedAsync"/>): its
/// refusal tells the owner to press this, and an undo puts it on the list where it belongs.
/// </summary>
public sealed record MarkOrderInvoicedElsewhereCommand(string OrderId) : ICommand<InvoiceStateDto>, ITenantScoped;

internal sealed class MarkOrderInvoicedElsewhereCommandHandler(OrderInvoiceIssuer orders, ICurrentUser currentUser)
    : ICommandHandler<MarkOrderInvoicedElsewhereCommand, InvoiceStateDto>
{
    public async Task<Result<InvoiceStateDto>> Handle(
        MarkOrderInvoicedElsewhereCommand request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;
        var invoice = await orders.FindInTenantModeAsync(tenantId, request.OrderId, cancellationToken);
        if (invoice is null)
        {
            var recorded = await orders.RecordPartlyClosedAsync(tenantId, request.OrderId, cancellationToken);
            if (recorded.IsFailure)
                return Result.Failure<InvoiceStateDto>(recorded.Error);

            invoice = recorded.Value;
        }

        // Held is no different: the order still has no invoice, and the one cut elsewhere is what it gets. One the channel
        // closed whole needs none.
        if (!invoice.Status.MayBeIssued() || invoice.NeedsNoInvoice)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotUnresolved);

        invoice.MarkInvoicedElsewhere();
        return await orders.SaveChangeAsync(invoice, InvoicingErrors.NotUnresolved, cancellationToken);
    }
}
