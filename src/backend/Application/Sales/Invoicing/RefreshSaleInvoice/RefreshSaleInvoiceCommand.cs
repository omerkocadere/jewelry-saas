using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Sales.Invoicing.Common;

namespace KuyumSmart.Application.Sales.Invoicing.RefreshSaleInvoice;

/// <summary>Asks PayFlex what became of the fiş's invoice, and records the answer.</summary>
/// <remarks>
/// The automatic run asks the same every few minutes; this is the issuer not waiting for it. Answers with the invoice
/// as it now stands and the badge the fiş's lists would read for it.
/// </remarks>
public sealed record RefreshSaleInvoiceCommand(int Id) : ICommand<SaleInvoiceDto>, ITenantScoped;

internal sealed class RefreshSaleInvoiceCommandHandler(
    InvoiceIssuer issuer,
    SaleInvoiceReader sales,
    SaleInvoiceBadges badges,
    ICurrentUser currentUser
) : ICommandHandler<RefreshSaleInvoiceCommand, SaleInvoiceDto>
{
    public async Task<Result<SaleInvoiceDto>> Handle(
        RefreshSaleInvoiceCommand request,
        CancellationToken cancellationToken
    )
    {
        var found = await sales.FindInvoiceAsync(request.Id, cancellationToken);
        if (found.IsFailure)
            return Result.Failure<SaleInvoiceDto>(found.Error);

        var refreshed = await issuer.RefreshAsync(
            currentUser.TenantId!.Value,
            found.Value.Settings,
            found.Value.Invoice.Id,
            cancellationToken
        );
        return refreshed.IsFailure
            ? Result.Failure<SaleInvoiceDto>(refreshed.Error)
            : await badges.WithBadgeAsync(refreshed.Value.Invoice, cancellationToken);
    }
}
