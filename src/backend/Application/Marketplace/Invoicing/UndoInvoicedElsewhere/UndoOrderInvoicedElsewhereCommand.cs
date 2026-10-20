using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.UndoInvoicedElsewhere;

/// <summary>
/// The owner marked an order as invoiced elsewhere by mistake: it goes back to what it was — on the list of orders left
/// without an invoice, refused or unissuable, or held — and can be invoiced from here again — by the owner, and a refused one whose
/// fault was the account's also by the automatic run (InvoiceAutoIssueRun's candidates), which is why the screen asks
/// first. Refused while ikas records an invoice on the order: it was invoiced, and back on the list it would read as
/// one that was not.
/// </summary>
public sealed record UndoOrderInvoicedElsewhereCommand(string OrderId) : ICommand<InvoiceStateDto>, ITenantScoped;

internal sealed class UndoOrderInvoicedElsewhereCommandHandler(
    OrderInvoiceIssuer orders,
    IApplicationDbContext context,
    ICurrentUser currentUser
) : ICommandHandler<UndoOrderInvoicedElsewhereCommand, InvoiceStateDto>
{
    public async Task<Result<InvoiceStateDto>> Handle(UndoOrderInvoicedElsewhereCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        var mode = await context.GetInvoicingModeAsync(tenantId, cancellationToken);

        var invoice = await orders.FindAsync(tenantId, request.OrderId, mode, cancellationToken);
        if (invoice is null)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotInvoiced);
        if (invoice.Status != InvoiceStatus.InvoicedElsewhere)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotInvoicedElsewhere);

        var order = await orders.ReadOrderAsync(tenantId, request.OrderId, cancellationToken);
        if (order.IsFailure)
            return Result.Failure<InvoiceStateDto>(order.Error);
        if (order.Value.InvoiceCount > 0)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.InvoicedInIkas);

        invoice.UndoInvoicedElsewhere();
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The same press from another tab got there first: the mark is already gone.
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotInvoicedElsewhere);
        }

        return InvoiceStateDto.From(invoice);
    }
}
