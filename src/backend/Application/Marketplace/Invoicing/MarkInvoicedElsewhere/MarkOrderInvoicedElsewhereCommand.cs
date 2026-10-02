using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.MarkInvoicedElsewhere;

/// <summary>
/// The owner invoiced an order elsewhere — one refused by PayFlex, or not invoiceable here — and takes it off the list
/// of orders left without an invoice. Final: the order is not invoiced from here again.
/// </summary>
public sealed record MarkOrderInvoicedElsewhereCommand(string OrderId) : ICommand<OrderInvoiceStateDto>, ITenantScoped;

internal sealed class MarkOrderInvoicedElsewhereCommandHandler(OrderInvoiceIssuer issuer, IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<MarkOrderInvoicedElsewhereCommand, OrderInvoiceStateDto>
{
    public async Task<Result<OrderInvoiceStateDto>> Handle(MarkOrderInvoicedElsewhereCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        var mode = await context.GetInvoicingModeAsync(tenantId, cancellationToken);

        var invoice = await issuer.FindAsync(tenantId, request.OrderId, mode, cancellationToken);
        if (invoice is null)
            return Result.Failure<OrderInvoiceStateDto>(InvoicingErrors.NotInvoiced);
        if (!invoice.IsUnresolved)
            return Result.Failure<OrderInvoiceStateDto>(InvoicingErrors.NotUnresolved);

        invoice.MarkInvoicedElsewhere();
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The row moved between our read and our write — a retry from another tab, or this same press from one. It is
            // no longer left without an invoice, which is what a read a moment later would have said.
            return Result.Failure<OrderInvoiceStateDto>(InvoicingErrors.NotUnresolved);
        }

        return OrderInvoiceStateDto.From(invoice);
    }
}
