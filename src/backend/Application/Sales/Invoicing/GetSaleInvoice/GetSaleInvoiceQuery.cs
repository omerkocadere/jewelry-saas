using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Sales.Invoicing.GetSaleInvoice;

/// <summary>The fiş's invoice in the shop's current mode: where it stands, its number and its figures.</summary>
/// <remarks>What the invoice dialog shows once a fiş has one. Not found when it has none.</remarks>
public sealed record GetSaleInvoiceQuery(int Id) : IQuery<InvoiceStateDto>, ITenantScoped;

internal sealed class GetSaleInvoiceQueryHandler(
    InvoiceIssuer issuer,
    SaleInvoiceReader sales,
    ICurrentUser currentUser
) : IQueryHandler<GetSaleInvoiceQuery, InvoiceStateDto>
{
    public async Task<Result<InvoiceStateDto>> Handle(GetSaleInvoiceQuery request, CancellationToken cancellationToken)
    {
        var fis = await sales.FindAsync(request.Id, cancellationToken);
        if (fis.IsFailure)
            return Result.Failure<InvoiceStateDto>(fis.Error);

        var tenantId = currentUser.TenantId!.Value;
        var settings = await issuer.SettingsOrDefaultAsync(tenantId, cancellationToken);

        var invoice = await issuer.FindForSaleAsync(tenantId, fis.Value.Id, settings.Mode, cancellationToken);
        return invoice is null
            ? Result.Failure<InvoiceStateDto>(InvoicingErrors.NotInvoiced)
            : InvoiceStateDto.From(invoice);
    }
}
