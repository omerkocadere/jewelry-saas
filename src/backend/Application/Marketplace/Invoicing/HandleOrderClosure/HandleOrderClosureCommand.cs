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
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<HandleOrderClosureCommand, InvoiceStateDto>
{
    public async Task<Result<InvoiceStateDto>> Handle(
        HandleOrderClosureCommand request,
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
        if (!invoice.InClosureTab)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NoClosureToHandle);

        invoice.MarkClosureHandled(timeProvider.GetUtcNow());
        // A row that moved meanwhile may be the channel closing the order afresh, which starts the closure over.
        return await orders.SaveChangeAsync(invoice, InvoicingErrors.NoClosureToHandle, cancellationToken);
    }
}
