using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.HandleOrderClosure;

/// <summary>
/// The owner answered for an order ikas cancelled or refunded after its invoice was sent — a credit note issued, or
/// nothing to do — and takes it off the "İptal / İade" list ("Hallettim"). The invoice itself is never touched.
/// </summary>
public sealed record HandleOrderClosureCommand(string OrderId) : ICommand<InvoiceStateDto>, ITenantScoped;

internal sealed class HandleOrderClosureCommandHandler(
    OrderInvoiceIssuer orders,
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<HandleOrderClosureCommand, InvoiceStateDto>
{
    public async Task<Result<InvoiceStateDto>> Handle(
        HandleOrderClosureCommand request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;
        var mode = await context.GetInvoicingModeAsync(tenantId, cancellationToken);

        var invoice = await orders.FindAsync(tenantId, request.OrderId, mode, cancellationToken);
        if (invoice is null)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotInvoiced);
        if (!invoice.InClosureTab)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NoClosureToHandle);

        invoice.MarkClosureHandled(timeProvider.GetUtcNow());
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The row moved between our read and our write — a second press from another tab, or the channel closing the
            // order afresh, which starts the closure over. Either way a read a moment later would not list this closure.
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NoClosureToHandle);
        }

        return InvoiceStateDto.From(invoice);
    }
}
