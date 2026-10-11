using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.RefreshOrderInvoice;

/// <summary>Asks PayFlex what became of the order's invoice, and records the answer.</summary>
/// <remarks>The automatic run asks the same every few minutes; this is the owner not waiting for it.</remarks>
public sealed record RefreshOrderInvoiceCommand(string OrderId) : ICommand<InvoiceStateDto>, ITenantScoped;

internal sealed class RefreshOrderInvoiceCommandHandler(
    InvoiceIssuer issuer,
    InvoicingSettingsService invoicingSettings,
    OrderInvoiceIssuer orders,
    ICurrentUser currentUser
) : ICommandHandler<RefreshOrderInvoiceCommand, InvoiceStateDto>
{
    public async Task<Result<InvoiceStateDto>> Handle(
        RefreshOrderInvoiceCommand request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;
        var settings = await invoicingSettings.FindOrDefaultAsync(tenantId, cancellationToken);

        var invoice = await orders.FindAsync(tenantId, request.OrderId, settings.Mode, cancellationToken);
        if (invoice is null)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotInvoiced);

        // ikas not taking the invoice yet is not the owner's answer here: the drawer shows where the invoice stands, and
        // the automatic run records it on the order once ikas does.
        var refreshed = await issuer.RefreshAsync(tenantId, settings, invoice.Id, cancellationToken);
        return refreshed.IsFailure
            ? Result.Failure<InvoiceStateDto>(refreshed.Error)
            : InvoiceStateDto.From(refreshed.Value.Invoice);
    }
}
