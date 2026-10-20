using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.MarkInvoicedElsewhere;

/// <summary>
/// The owner invoiced an order elsewhere — one refused by PayFlex, not invoiceable here, or held — and takes it off the
/// list of orders left without an invoice. The order is not invoiced from here while it stays so; a mark made by mistake is
/// taken back by <see cref="UndoInvoicedElsewhere.UndoOrderInvoicedElsewhereCommand"/>.
/// </summary>
public sealed record MarkOrderInvoicedElsewhereCommand(string OrderId) : ICommand<InvoiceStateDto>, ITenantScoped;

internal sealed class MarkOrderInvoicedElsewhereCommandHandler(OrderInvoiceIssuer orders, IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<MarkOrderInvoicedElsewhereCommand, InvoiceStateDto>
{
    public async Task<Result<InvoiceStateDto>> Handle(MarkOrderInvoicedElsewhereCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        var mode = await context.GetInvoicingModeAsync(tenantId, cancellationToken);

        var invoice = await orders.FindAsync(tenantId, request.OrderId, mode, cancellationToken);
        if (invoice is null)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotInvoiced);
        // Held is no different: the order still has no invoice, and the one cut elsewhere is what it gets.
        if (!invoice.Status.MayBeIssued())
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotUnresolved);

        invoice.MarkInvoicedElsewhere();
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The row moved between our read and our write — a retry from another tab, or this same press from one. It is
            // no longer left without an invoice, which is what a read a moment later would have said.
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotUnresolved);
        }

        return InvoiceStateDto.From(invoice);
    }
}
