using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.DeferOrderInvoice;

/// <summary>
/// The owner will not invoice an order left without an invoice now — "Şimdilik kesme" — and takes it off the list of such
/// orders. Nothing is settled: the order stays one that may be issued by hand, and the automatic run never tries it again.
/// </summary>
public sealed record DeferOrderInvoiceCommand(string OrderId) : ICommand<InvoiceStateDto>, ITenantScoped;

internal sealed class DeferOrderInvoiceCommandHandler(OrderInvoiceIssuer orders, IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<DeferOrderInvoiceCommand, InvoiceStateDto>
{
    public async Task<Result<InvoiceStateDto>> Handle(DeferOrderInvoiceCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        var mode = await context.GetInvoicingModeAsync(tenantId, cancellationToken);

        var invoice = await orders.FindAsync(tenantId, request.OrderId, mode, cancellationToken);
        if (invoice is null)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotInvoiced);
        if (!invoice.IsUnresolved)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotDeferrable);

        invoice.Defer();
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The row moved between our read and our write — a retry from another tab, or this same press from one. It is
            // no longer left without an invoice, which is what a read a moment later would have said.
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotDeferrable);
        }

        return InvoiceStateDto.From(invoice);
    }
}
