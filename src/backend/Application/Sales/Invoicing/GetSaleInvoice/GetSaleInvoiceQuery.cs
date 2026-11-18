using KuyumSmart.Application.Sales.Invoicing.Common;

namespace KuyumSmart.Application.Sales.Invoicing.GetSaleInvoice;

/// <summary>The fiş's invoice in the tenant's current mode: where it stands, its number and its figures.</summary>
/// <remarks>
/// What the invoice dialog shows once a fiş has one — with the badge the fiş's lists would now read for it, so a
/// dialog that finds the invoice has moved tells the list behind it in the server's words. Not found when it has none.
/// </remarks>
public sealed record GetSaleInvoiceQuery(int Id) : IQuery<SaleInvoiceDto>, ITenantScoped;

internal sealed class GetSaleInvoiceQueryHandler(SaleInvoiceReader sales, SaleInvoiceBadges badges)
    : IQueryHandler<GetSaleInvoiceQuery, SaleInvoiceDto>
{
    public async Task<Result<SaleInvoiceDto>> Handle(GetSaleInvoiceQuery request, CancellationToken cancellationToken)
    {
        var found = await sales.FindInvoiceAsync(request.Id, cancellationToken);
        return found.IsFailure
            ? Result.Failure<SaleInvoiceDto>(found.Error)
            : await badges.WithBadgeAsync(found.Value.Invoice, cancellationToken);
    }
}
