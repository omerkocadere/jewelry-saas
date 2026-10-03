using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Sales.Invoicing.RefreshSaleInvoice;

/// <summary>Asks PayFlex what became of the fiş's invoice, and records the answer.</summary>
/// <remarks>The automatic run asks the same every few minutes; this is the issuer not waiting for it.</remarks>
public sealed record RefreshSaleInvoiceCommand(int Id) : ICommand<InvoiceStateDto>, ITenantScoped;

internal sealed class RefreshSaleInvoiceCommandHandler(
    InvoiceIssuer issuer,
    SaleInvoiceReader sales,
    ICurrentUser currentUser
) : ICommandHandler<RefreshSaleInvoiceCommand, InvoiceStateDto>
{
    public async Task<Result<InvoiceStateDto>> Handle(
        RefreshSaleInvoiceCommand request,
        CancellationToken cancellationToken
    )
    {
        var fis = await sales.FindAsync(request.Id, cancellationToken);
        if (fis.IsFailure)
            return Result.Failure<InvoiceStateDto>(fis.Error);

        var tenantId = currentUser.TenantId!.Value;
        var settings = await issuer.SettingsOrDefaultAsync(tenantId, cancellationToken);

        var invoice = await issuer.FindForSaleAsync(tenantId, fis.Value.Id, settings.Mode, cancellationToken);
        if (invoice is null)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.NotInvoiced);

        var refreshed = await issuer.RefreshAsync(tenantId, settings, invoice.Id, cancellationToken);
        return refreshed.IsFailure
            ? Result.Failure<InvoiceStateDto>(refreshed.Error)
            : InvoiceStateDto.From(refreshed.Value.Invoice);
    }
}
